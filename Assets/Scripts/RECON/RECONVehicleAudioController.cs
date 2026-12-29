using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Lightweight client-side vehicle audio for a vehicle visual prefab.
    /// Estimates motion from the Rigidbody when assigned, otherwise from transform displacement.
    /// This component is presentation-only and does not implement vehicle driving or networking.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONVehicleAudioController : MonoBehaviour
    {
        [Header("Audio Clips")]
        [SerializeField] private AudioClip engineLoopClip;
        [SerializeField] private AudioClip reverseEngineLoopClip;
        [SerializeField] private AudioClip tyreScrubLoopClip;
        [SerializeField] private AudioClip gearShiftClip;
        [SerializeField] private AudioClip brakingClip;
        [SerializeField] private AudioClip hornLoopClip;
        [SerializeField] private AudioClip collisionImpactClip;
        [SerializeField] private AudioClip suspensionBumpClip;
        [Tooltip("Optional rolling/tread loops indexed by the ground collider's Unity layer (0-31).")]
        [SerializeField] private AudioClip[] rollingSurfaceLoops = new AudioClip[32];
        [SerializeField] private LayerMask roadSurfaceMask = ~0;
        [Header("Optional Motion Source")]
        [SerializeField] private Rigidbody vehicleBody;
        [Header("Engine Response")]
        [SerializeField, Min(1f)] private float maximumSpeed = 45f;
        [SerializeField, Min(0f)] private float idlePitch = 0.82f;
        [SerializeField, Min(0f)] private float speedPitchRange = 0.72f;
        [SerializeField, Min(0f)] private float accelerationPitchInfluence = 0.18f;
        [SerializeField, Min(0.1f)] private float accelerationForMaximumPitch = 8f;
        [SerializeField, Range(0f, 1f)] private float idleVolume = 0.32f;
        [SerializeField, Range(0f, 1f)] private float movingVolumeBoost = 0.48f;
        [Tooltip("Normalized speed thresholds for automatic gear changes, ascending from first gear.")]
        [SerializeField] private float[] gearSpeedThresholds = { 0.18f, 0.38f, 0.62f, 0.82f };
        [SerializeField, Min(0f)] private float reverseDetectionSpeed = 1.2f;
        [SerializeField, Min(0f)] private float brakingDecelerationThreshold = 3.5f;
        [SerializeField, Min(0.1f)] private float brakingCueCooldown = 1.1f;
        [SerializeField, Min(0.1f)] private float hornCooldown = 0.35f;
        [SerializeField, Min(0f)] private float minimumCollisionImpactSpeed = 3f;
        [SerializeField, Min(0f)] private float maximumCollisionImpactSpeed = 22f;
        [SerializeField, Min(0.1f)] private float collisionAudioCooldown = 0.18f;
        [SerializeField, Min(0f)] private float suspensionBumpMinimumSpeed = 2.5f;
        [SerializeField, Range(0f, 1f)] private float rollingSurfaceVolume = 0.32f;
        [Header("Tyre Scrub")]
        [SerializeField, Min(0f)] private float minimumSkidSpeed = 5f;
        [SerializeField, Min(0.1f)] private float lateralSlipForFullVolume = 7f;
        [SerializeField, Range(0f, 1f)] private float maximumTyreScrubVolume = 0.65f;
        [Header("3D Audio")]
        [SerializeField, Min(0f)] private float minimumDistance = 4f;
        [SerializeField, Min(1f)] private float maximumDistance = 180f;
        [SerializeField, Range(0.1f, 20f)] private float responseSharpness = 7f;

        private AudioSource engineSource;
        private AudioSource reverseEngineSource;
        private AudioSource tyreSource;
        private AudioSource gearShiftSource;
        private AudioSource brakingSource;
        private AudioSource hornSource;
        private AudioSource collisionSource;
        private AudioSource suspensionSource;
        private AudioSource rollingSurfaceSource;
        private Vector3 previousPosition;
        private Vector3 estimatedVelocity;
        private float smoothedSpeed;
        private float smoothedAcceleration;
        private int currentGear = 1;
        private int currentSurfaceLayer = -1;
        private float brakingCueTimer;
        private bool reversing;
        private bool hornHeld;
        private float hornCooldownTimer;
        private float collisionCooldownTimer;

        private void Awake()
        {
            if (vehicleBody == null)
                vehicleBody = GetComponent<Rigidbody>();

            engineSource = CreateLoopSource("RECON Vehicle Engine", engineLoopClip);
            reverseEngineSource = CreateLoopSource("RECON Vehicle Reverse Engine", reverseEngineLoopClip);
            tyreSource = CreateLoopSource("RECON Vehicle Tyre Scrub", tyreScrubLoopClip);
            rollingSurfaceSource = CreateLoopSource("RECON Vehicle Road Surface", null);
            gearShiftSource = CreateOneShotSource("RECON Vehicle Gear Shift");
            brakingSource = CreateOneShotSource("RECON Vehicle Braking");
            hornSource = CreateLoopSource("RECON Vehicle Horn", hornLoopClip);
            collisionSource = CreateOneShotSource("RECON Vehicle Collision");
            suspensionSource = CreateOneShotSource("RECON Vehicle Suspension");
        }

        private void OnEnable()
        {
            previousPosition = transform.position;
            estimatedVelocity = Vector3.zero;
            smoothedSpeed = 0f;
            smoothedAcceleration = 0f;
            currentGear = 1;
            currentSurfaceLayer = -1;
            brakingCueTimer = 0f;
            reversing = false;
            hornHeld = false;
            hornCooldownTimer = 0f;
            collisionCooldownTimer = 0f;
        }

        private void OnDisable()
        {
            if (engineSource != null) engineSource.Stop();
            if (reverseEngineSource != null) reverseEngineSource.Stop();
            if (tyreSource != null) tyreSource.Stop();
            if (rollingSurfaceSource != null) rollingSurfaceSource.Stop();
            if (gearShiftSource != null) gearShiftSource.Stop();
            if (brakingSource != null) brakingSource.Stop();
            if (hornSource != null) hornSource.Stop();
            if (collisionSource != null) collisionSource.Stop();
            if (suspensionSource != null) suspensionSource.Stop();
        }

        /// <summary>Call with true while the horn control is held, false on release.</summary>
        public void SetHornHeld(bool held)
        {
            if (hornSource == null || hornSource.clip == null) return;
            if (held && !hornHeld && hornCooldownTimer <= 0f)
            {
                hornSource.volume = 1f;
                hornSource.Play();
                hornCooldownTimer = hornCooldown;
            }
            else if (!held && hornHeld)
            {
                hornSource.Stop();
            }
            hornHeld = held;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision == null || collision.contactCount == 0) return;
            float impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed < minimumCollisionImpactSpeed || collisionCooldownTimer > 0f)
                return;

            ContactPoint contact = collision.GetContact(0);
            Vector3 impactPosition = contact.point;
            if (collisionSource != null && collisionImpactClip != null)
            {
                collisionSource.transform.position = impactPosition;
                float impact01 = Mathf.InverseLerp(minimumCollisionImpactSpeed,
                    Mathf.Max(minimumCollisionImpactSpeed + 0.1f, maximumCollisionImpactSpeed),
                    impactSpeed);
                collisionSource.PlayOneShot(collisionImpactClip, Mathf.Lerp(0.2f, 1f, impact01));
            }

            if (Mathf.Abs(Vector3.Dot(contact.normal, Vector3.up)) >= 0.45f &&
                impactSpeed >= suspensionBumpMinimumSpeed &&
                suspensionSource != null && suspensionBumpClip != null)
            {
                suspensionSource.transform.position = impactPosition;
                suspensionSource.PlayOneShot(suspensionBumpClip,
                    Mathf.Clamp01(impactSpeed / Mathf.Max(1f, maximumCollisionImpactSpeed)));
            }

            collisionCooldownTimer = collisionAudioCooldown;
        }

        private AudioSource CreateLoopSource(string objectName, AudioClip clip)
        {
            var child = new GameObject(objectName);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.clip = clip;
            source.spatialBlend = 1f;
            source.spread = 0f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = Mathf.Max(0f, minimumDistance);
            source.maxDistance = Mathf.Max(source.minDistance + 0.1f, maximumDistance);
            source.volume = 0f;
            source.priority = 128;
            if (clip != null)
                source.Play();
            return source;
        }

        private AudioSource CreateOneShotSource(string objectName)
        {
            var child = new GameObject(objectName);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.spread = 0f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = Mathf.Max(0f, minimumDistance);
            source.maxDistance = Mathf.Max(source.minDistance + 0.1f, maximumDistance);
            source.volume = 1f;
            source.priority = 128;
            return source;
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f) return;
            if (hornCooldownTimer > 0f) hornCooldownTimer -= deltaTime;
            if (collisionCooldownTimer > 0f) collisionCooldownTimer -= deltaTime;

            Vector3 velocity = vehicleBody != null
                ? vehicleBody.velocity
                : (transform.position - previousPosition) / deltaTime;
            previousPosition = transform.position;

            float speed = velocity.magnitude;
            float acceleration = (speed - smoothedSpeed) / deltaTime;
            float blend = 1f - Mathf.Exp(-responseSharpness * deltaTime);
            smoothedSpeed = Mathf.Lerp(smoothedSpeed, speed, blend);
            smoothedAcceleration = Mathf.Lerp(smoothedAcceleration, acceleration, blend);

            UpdateEngineAudio();
            UpdateReverseAudio(velocity);
            UpdateTyreAudio(velocity);
            UpdateGearAndBrakeAudio();
            UpdateRoadSurfaceAudio();
        }

        private void UpdateEngineAudio()
        {
            if (engineSource == null || engineSource.clip == null) return;

            float speed01 = Mathf.Clamp01(smoothedSpeed / Mathf.Max(1f, maximumSpeed));
            float acceleration01 = Mathf.Clamp(
                smoothedAcceleration / Mathf.Max(0.1f, accelerationForMaximumPitch), -1f, 1f);
            float targetPitch = idlePitch + speed01 * speedPitchRange +
                                acceleration01 * accelerationPitchInfluence;
            engineSource.pitch = Mathf.Lerp(engineSource.pitch,
                Mathf.Clamp(targetPitch, 0.1f, 3f),
                1f - Mathf.Exp(-responseSharpness * Time.deltaTime));

            float targetVolume = idleVolume + speed01 * movingVolumeBoost;
            engineSource.volume = Mathf.Lerp(engineSource.volume,
                Mathf.Clamp01(targetVolume),
                1f - Mathf.Exp(-responseSharpness * Time.deltaTime));
        }

        private void UpdateReverseAudio(Vector3 velocity)
        {
            if (reverseEngineSource == null || reverseEngineSource.clip == null) return;
            bool shouldReverse = smoothedSpeed >= reverseDetectionSpeed &&
                                 Vector3.Dot(velocity, transform.forward) < -0.35f;
            if (shouldReverse && !reversing)
            {
                reverseEngineSource.volume = 0f;
                reverseEngineSource.Play();
            }
            else if (!shouldReverse && reversing)
            {
                reverseEngineSource.Stop();
            }

            reversing = shouldReverse;
            float targetVolume = shouldReverse ? Mathf.Clamp01(idleVolume + movingVolumeBoost * 0.55f) : 0f;
            reverseEngineSource.volume = Mathf.Lerp(reverseEngineSource.volume, targetVolume,
                1f - Mathf.Exp(-responseSharpness * Time.deltaTime));
            if (shouldReverse)
                reverseEngineSource.pitch = Mathf.Lerp(0.9f, 1.2f,
                    Mathf.Clamp01(smoothedSpeed / Mathf.Max(1f, maximumSpeed)));
        }

        private void UpdateGearAndBrakeAudio()
        {
            if (brakingCueTimer > 0f)
                brakingCueTimer -= Time.deltaTime;

            float normalizedSpeed = Mathf.Clamp01(smoothedSpeed / Mathf.Max(1f, maximumSpeed));
            int targetGear = 1;
            if (gearSpeedThresholds != null)
            {
                for (int i = 0; i < gearSpeedThresholds.Length; i++)
                {
                    if (normalizedSpeed >= Mathf.Clamp01(gearSpeedThresholds[i]))
                        targetGear = i + 2;
                }
            }

            if (targetGear != currentGear)
            {
                if (gearShiftSource != null && gearShiftClip != null && smoothedSpeed > 2f)
                    gearShiftSource.PlayOneShot(gearShiftClip);
                currentGear = targetGear;
            }

            if (smoothedAcceleration <= -brakingDecelerationThreshold &&
                smoothedSpeed >= minimumSkidSpeed && brakingCueTimer <= 0f &&
                brakingSource != null && brakingClip != null)
            {
                brakingSource.PlayOneShot(brakingClip);
                brakingCueTimer = brakingCueCooldown;
            }
        }

        private void UpdateRoadSurfaceAudio()
        {
            if (rollingSurfaceSource == null) return;
            AudioClip surfaceClip = null;
            int surfaceLayer = -1;
            Vector3 rayOrigin = transform.position + Vector3.up * 0.35f;
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 2.5f,
                roadSurfaceMask, QueryTriggerInteraction.Ignore))
            {
                surfaceLayer = hit.collider.gameObject.layer;
                if (rollingSurfaceLoops != null && surfaceLayer >= 0 &&
                    surfaceLayer < rollingSurfaceLoops.Length)
                    surfaceClip = rollingSurfaceLoops[surfaceLayer];
            }

            if (surfaceLayer != currentSurfaceLayer ||
                rollingSurfaceSource.clip != surfaceClip)
            {
                currentSurfaceLayer = surfaceLayer;
                rollingSurfaceSource.Stop();
                rollingSurfaceSource.clip = surfaceClip;
                if (surfaceClip != null)
                    rollingSurfaceSource.Play();
            }

            float speedBlend = Mathf.Clamp01(smoothedSpeed / Mathf.Max(1f, maximumSpeed * 0.5f));
            float targetVolume = surfaceClip != null ? speedBlend * rollingSurfaceVolume : 0f;
            rollingSurfaceSource.volume = Mathf.Lerp(rollingSurfaceSource.volume, targetVolume,
                1f - Mathf.Exp(-responseSharpness * Time.deltaTime));
            rollingSurfaceSource.pitch = Mathf.Lerp(0.85f, 1.12f, speedBlend);
        }

        private void UpdateTyreAudio(Vector3 velocity)
        {
            if (tyreSource == null || tyreSource.clip == null) return;

            float lateralSpeed = Mathf.Abs(Vector3.Dot(velocity, transform.right));
            float skid01 = smoothedSpeed < minimumSkidSpeed
                ? 0f
                : Mathf.InverseLerp(minimumSkidSpeed * 0.2f,
                    Mathf.Max(minimumSkidSpeed * 0.2f + 0.1f, lateralSlipForFullVolume),
                    lateralSpeed);
            float targetVolume = skid01 * maximumTyreScrubVolume;
            tyreSource.volume = Mathf.Lerp(tyreSource.volume, targetVolume,
                1f - Mathf.Exp(-responseSharpness * Time.deltaTime));
            tyreSource.pitch = Mathf.Lerp(0.9f, 1.12f, skid01);
        }
    }
}