using Unity.Collections;
using Unity.Entities;
using Unity.Netcode;
using Unity.Transforms;
using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Client presentation camera for the locally owned ECS player Ghost.
    /// It reads the predicted Ghost transform but never writes gameplay state.
    /// Attach this to the Main Camera in the regular (non-SubScene) client scene.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class RECONEntityThirdPersonCamera : MonoBehaviour
    {
        [Header("Orbit")]
        [SerializeField, Min(0.01f)] private float lookSensitivity = 1f;
        [SerializeField] private float minimumPitch = -35f;
        [SerializeField] private float maximumPitch = 70f;
        [SerializeField, Min(0f)] private float cameraHeight = 1.45f;
        [SerializeField, Min(0f)] private float crouchCameraDrop = 0.42f;
        [SerializeField, Min(0f)] private float crouchCameraSharpness = 12f;
        [SerializeField, Range(0f, 15f)] private float maximumLeanAngle = 8f;
        [SerializeField, Min(0f)] private float leanCameraOffset = 0.22f;
        [SerializeField, Min(0f)] private float leanSharpness = 12f;

        [Header("View Mode")]
        [SerializeField] private bool startInFirstPerson;
        [SerializeField] private Vector3 firstPersonHipWeaponOffset = new Vector3(0.22f,-0.22f,0.48f);
        [SerializeField] private Vector3 firstPersonAimWeaponOffset = new Vector3(0.12f,-0.16f,0.42f);

        [Header("Third Person")]
        [SerializeField, Min(0.2f)] private float followDistance = 3.6f;
        [SerializeField] private Vector2 shoulderOffset = new Vector2(0.38f, 0.08f);
        [SerializeField, Range(40f, 100f)] private float thirdPersonFov = 70f;

        [Header("Aim")]
        [SerializeField, Min(0.2f)] private float aimDistance = 2.0f;
        [SerializeField] private Vector2 aimShoulderOffset = new Vector2(0.58f, 0.02f);
        [SerializeField, Range(30f, 90f)] private float aimFov = 52f;
        [SerializeField, Range(25f, 70f)] private float redDotFov = 45f;
        [SerializeField, Range(10f, 50f)] private float magnifiedOpticFov = 28f;
        [SerializeField, Min(0f)] private float recoilPresentationSharpness = 14f;

        [Header("Movement Camera Motion")]
        [SerializeField,Min(0f)] private float firstPersonHeadBobAmplitude=0.035f;
        [SerializeField,Min(0f)] private float thirdPersonHeadBobAmplitude=0.012f;
        [SerializeField,Min(0f)] private float headBobFrequency=9f;
        [SerializeField,Min(0f)] private float headBobSharpness=12f;
        [SerializeField,Min(0f)] private float jumpCameraInfluence=0.012f;
        [SerializeField,Min(0f)] private float landingImpactScale=0.018f;
        [SerializeField,Min(0f)] private float landingRecovery=14f;
        [SerializeField,Range(0f,4f)] private float cameraMotionRoll=0.45f;

        [Header("Collision and Smoothing")]
        [SerializeField, Min(0.01f)] private float collisionRadius = 0.2f;
        [SerializeField, Min(0f)] private float positionSharpness = 18f;
        [SerializeField, Min(0f)] private float rotationSharpness = 22f;
        [SerializeField] private LayerMask collisionMask = Physics.DefaultRaycastLayers;

        private Camera targetCamera;
        private World cachedWorld;
        private EntityManager entityManager;
        private EntityQuery localPlayerQuery;
        private bool queryCreated;
        private Entity localPlayerEntity;
        private float pitch = 12f;
        public static float LocalPitchDegrees { get; private set; } = 12f;
        private float currentFov;
        private float replicatedRecoilPitch;
        private float replicatedRecoilYaw;
        private int selectedOptic;
        private float visualRecoilPitch;
        private float visualRecoilYaw;
        private float currentLean;
        private float currentCameraHeight;
        private float headBobPhase;
        private float currentHeadBob;
        private float landingOffset;
        private bool wasGrounded;
        private bool hasGroundedState;
        private float previousVerticalVelocity;
        private Vector3 previousPlayerPosition;
        private bool hasPreviousPlayerPosition;
        private bool firstPerson;
        private RECONCosmeticGhostPresentationRegistry presentationRegistry;

        private void OnEnable()
        {
            RECONClientHudEvents.SnapshotUpdated += OnHudSnapshotUpdated;
        }

        private void OnHudSnapshotUpdated(RECONClientHudSnapshot snapshot)
        {
            replicatedRecoilPitch = snapshot.RecoilPitch;
            replicatedRecoilYaw = snapshot.RecoilYaw;
            selectedOptic = snapshot.SelectedOptic;
        }

        private void Awake()
        {
            targetCamera = GetComponent<Camera>();
            currentFov = thirdPersonFov;
            currentCameraHeight = cameraHeight;
            targetCamera.fieldOfView = currentFov;
            firstPerson=startInFirstPerson;
        }

        private void LateUpdate()
        {
            if (!TryGetLocalPlayer(out LocalTransform playerTransform, out bool isCrouching, out sbyte validatedLean,
                out bool grounded,out float verticalVelocity,out Entity localPlayer))
                return;

            // The ECS movement system owns body yaw. The camera owns only pitch.
            UnityEngine.Quaternion playerRotation = new UnityEngine.Quaternion(
                playerTransform.Rotation.value.x,
                playerTransform.Rotation.value.y,
                playerTransform.Rotation.value.z,
                playerTransform.Rotation.value.w);
            float yaw = playerRotation.eulerAngles.y;
            Vector2 mobileLook = MobileInput.Look;
            float mouseY = Input.GetAxisRaw("Mouse Y") * lookSensitivity;
            pitch = Mathf.Clamp(
                pitch - (mobileLook.y * lookSensitivity) - mouseY,
                minimumPitch,
                maximumPitch);
            LocalPitchDegrees = pitch;

            bool aiming = MobileInput.AimHeld || Input.GetMouseButton(1);
            float desiredDistance = aiming ? aimDistance : followDistance;
            Vector2 offset = aiming ? aimShoulderOffset : shoulderOffset;
            float opticFov = selectedOptic == 2 ? magnifiedOpticFov :
                selectedOptic == 1 ? redDotFov : aimFov;
            float desiredFov = aiming ? opticFov : thirdPersonFov;

            float recoilFactor = GetSharpnessFactor(recoilPresentationSharpness);
            visualRecoilPitch = Mathf.Lerp(visualRecoilPitch, replicatedRecoilPitch, recoilFactor);
            visualRecoilYaw = Mathf.Lerp(visualRecoilYaw, replicatedRecoilYaw, recoilFactor);
            float targetLean = aiming ? validatedLean : 0f;
            Vector3 playerPosition = new Vector3(
                playerTransform.Position.x,playerTransform.Position.y,playerTransform.Position.z);
            Vector3 playerDelta=hasPreviousPlayerPosition?playerPosition-previousPlayerPosition:Vector3.zero;
            playerDelta.y=0f;
            previousPlayerPosition=playerPosition;
            hasPreviousPlayerPosition=true;
            float planarSpeed=Time.deltaTime>0.0001f?playerDelta.magnitude/Time.deltaTime:0f;
            float movement01=Mathf.Clamp01(planarSpeed/5.5f);
            if(grounded&&movement01>0.08f&&!aiming)
                headBobPhase+=Time.deltaTime*headBobFrequency*Mathf.Lerp(0.65f,1.35f,movement01);
            float bobAmplitude=firstPerson?firstPersonHeadBobAmplitude:thirdPersonHeadBobAmplitude;
            float desiredBob=grounded&&!aiming?Mathf.Sin(headBobPhase)*bobAmplitude*movement01:0f;
            currentHeadBob=Mathf.Lerp(currentHeadBob,desiredBob,GetSharpnessFactor(headBobSharpness));
            if(hasGroundedState&&!wasGrounded&&grounded)
            {
                float impact=Mathf.Clamp(-previousVerticalVelocity,0f,18f);
                landingOffset=Mathf.Max(landingOffset,impact*landingImpactScale);
            }
            float landingFactor=landingRecovery<=0f?1f:1f-Mathf.Exp(-landingRecovery*Time.deltaTime);
            landingOffset=Mathf.Lerp(landingOffset,0f,landingFactor);
            wasGrounded=grounded;
            hasGroundedState=true;
            previousVerticalVelocity=verticalVelocity;
            
            float leanFactor = GetSharpnessFactor(leanSharpness);
            currentLean = Mathf.Lerp(currentLean, targetLean, leanFactor);
            currentCameraHeight = Mathf.Lerp(currentCameraHeight,
                cameraHeight - (isCrouching ? crouchCameraDrop : 0f),
                GetSharpnessFactor(crouchCameraSharpness));
            float leanAngle = -currentLean * maximumLeanAngle;
            float motionScale=firstPerson?1f:0.35f;
            float bobRoll=-Mathf.Sin(headBobPhase*0.5f)*cameraMotionRoll*movement01*motionScale;
            Quaternion orbitRotation = Quaternion.Euler(
                pitch - visualRecoilPitch - verticalVelocity*jumpCameraInfluence*motionScale,
                yaw + visualRecoilYaw, leanAngle+bobRoll);
            Vector3 pivot = playerPosition + Vector3.up * (currentCameraHeight+
                currentHeadBob*motionScale-landingOffset*motionScale);
            pivot += Quaternion.Euler(0f, yaw, 0f) * Vector3.right *
                (currentLean * leanCameraOffset);
            Vector3 localOffset = new Vector3(offset.x, offset.y, -desiredDistance);
            Vector3 desiredPosition = firstPerson ? pivot : pivot + orbitRotation * localOffset;

            Vector3 toCamera = desiredPosition - pivot;
            float unobstructedDistance = toCamera.magnitude;
            if (!firstPerson && unobstructedDistance > 0.001f &&
                Physics.SphereCast(
                    pivot,
                    collisionRadius,
                    toCamera / unobstructedDistance,
                    out RaycastHit hit,
                    unobstructedDistance,
                    collisionMask,
                    QueryTriggerInteraction.Ignore))
            {
                desiredPosition = pivot +
                    (toCamera / unobstructedDistance) *
                    Mathf.Max(0.12f, hit.distance - collisionRadius);
            }

            float positionFactor = GetSharpnessFactor(positionSharpness);
            float rotationFactor = GetSharpnessFactor(rotationSharpness);

            // Pull inward immediately when an obstruction is detected; smooth only the
            // return to the preferred orbit distance so the camera cannot visibly lag through a wall.
            if (!firstPerson && unobstructedDistance > 0.001f &&
                Physics.SphereCast(pivot, collisionRadius, toCamera / unobstructedDistance,
                    out RaycastHit safetyHit, unobstructedDistance, collisionMask,
                    QueryTriggerInteraction.Ignore))
            {
                float safeDistance = Mathf.Max(0.12f, safetyHit.distance - collisionRadius);
                Vector3 currentFromPivot = transform.position - pivot;
                float currentDistance = currentFromPivot.magnitude;
                if (currentDistance > safeDistance)
                    transform.position = pivot + (toCamera / unobstructedDistance) * safeDistance;
                else
                    transform.position = Vector3.Lerp(transform.position, desiredPosition, positionFactor);
            }
            else
            {
                transform.position = Vector3.Lerp(transform.position, desiredPosition, positionFactor);
            }
            transform.rotation = Quaternion.Slerp(
                transform.rotation, orbitRotation, rotationFactor);

            currentFov = Mathf.Lerp(currentFov, desiredFov, rotationFactor);
            targetCamera.fieldOfView = currentFov;
            if(presentationRegistry==null)
                presentationRegistry=FindFirstObjectByType<RECONCosmeticGhostPresentationRegistry>();
            if(presentationRegistry!=null)
                presentationRegistry.SetFirstPersonPresentation(localPlayer,firstPerson,transform,
                    firstPersonHipWeaponOffset,firstPersonAimWeaponOffset,aiming);
        }

        private float GetSharpnessFactor(float sharpness)
        {
            return sharpness <= 0f
                ? 1f
                : 1f - Mathf.Exp(-sharpness * Time.deltaTime);
        }

        public void TogglePerspective()=>SetFirstPerson(!firstPerson);
        public void SetFirstPerson(bool enabled)
        {
            firstPerson=enabled;
            if(!firstPerson&&presentationRegistry!=null&&localPlayerEntity!=Entity.Null)
                presentationRegistry.SetFirstPersonPresentation(localPlayerEntity,false,transform,
                    firstPersonHipWeaponOffset,firstPersonAimWeaponOffset,false);
        }
        public bool IsFirstPerson=>firstPerson;

        /// <summary>Triggers the local first-person weapon inspection animation; wire to an optional HUD action.</summary>
        public bool InspectWeapon()
        {
            if(!firstPerson||localPlayerEntity==Entity.Null)return false;
            if(presentationRegistry==null)
                presentationRegistry=FindFirstObjectByType<RECONCosmeticGhostPresentationRegistry>();
            return presentationRegistry!=null&&presentationRegistry.TriggerWeaponInspection(localPlayerEntity);
        }

        private bool TryGetLocalPlayer(out LocalTransform playerTransform, out bool isCrouching,
            out sbyte validatedLean,out bool grounded,out float verticalVelocity,out Entity resolvedEntity)
        {
            playerTransform = default;
            resolvedEntity=Entity.Null;
            isCrouching = false;
            validatedLean = 0;
            grounded = true;
            verticalVelocity = 0f;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
                return false;

            if (cachedWorld != world)
            {
                if (queryCreated && cachedWorld != null && cachedWorld.IsCreated)
                    localPlayerQuery.Dispose();

                cachedWorld = world;
                entityManager = world.EntityManager;
                localPlayerQuery = entityManager.CreateEntityQuery(
                    ComponentType.ReadOnly<RECON.Entities.RECONPlayerTag>(),
                    ComponentType.ReadOnly<GhostOwnerIsLocal>(),
                    ComponentType.ReadOnly<LocalTransform>());
                queryCreated = true;
                localPlayerEntity = Entity.Null;
            }

            if (localPlayerEntity == Entity.Null ||
                !entityManager.Exists(localPlayerEntity) ||
                !entityManager.HasComponent<GhostOwnerIsLocal>(localPlayerEntity))
            {
                localPlayerEntity = Entity.Null;
                using NativeArray<Entity> players =
                    localPlayerQuery.ToEntityArray(Allocator.Temp);

                if (players.Length == 0)
                    return false;

                // One locally owned player is expected in a normal client world.
                localPlayerEntity = players[0];
            }

            if (!entityManager.HasComponent<LocalTransform>(localPlayerEntity))
                return false;

            resolvedEntity=localPlayerEntity;
            playerTransform = entityManager.GetComponentData<LocalTransform>(localPlayerEntity);
            if (entityManager.HasComponent<RECON.Entities.RECONPlayerMovementState>(localPlayerEntity))
            {
                var movementState = entityManager.GetComponentData<RECON.Entities.RECONPlayerMovementState>(localPlayerEntity);
                isCrouching = movementState.IsCrouching;
                validatedLean = movementState.LeanDirection;
                grounded = movementState.IsGrounded;
                verticalVelocity = movementState.VerticalVelocity;
            }
            return true;
        }

        private void OnDisable()
        {
            RECONClientHudEvents.SnapshotUpdated -= OnHudSnapshotUpdated;
            if (queryCreated && cachedWorld != null && cachedWorld.IsCreated)
                localPlayerQuery.Dispose();

            if(presentationRegistry!=null&&localPlayerEntity!=Entity.Null)
                presentationRegistry.SetFirstPersonPresentation(localPlayerEntity,false,transform,
                    firstPersonHipWeaponOffset,firstPersonAimWeaponOffset,false);
            queryCreated = false;
            cachedWorld = null;
            localPlayerEntity = Entity.Null;
            hasPreviousPlayerPosition=false;
            hasGroundedState=false;
            currentHeadBob=0f;
            landingOffset=0f;
        }

        /// <summary>Useful for future weapon raycasts and crosshair alignment.</summary>
        public Ray GetAimRay()
        {
            return targetCamera != null
                ? targetCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
                : new Ray(transform.position, transform.forward);
        }
    }
}
