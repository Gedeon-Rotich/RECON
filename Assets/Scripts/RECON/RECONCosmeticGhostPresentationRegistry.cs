using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RECON
{
    /// Imported models are presentation only and must contain no gameplay colliders, Ghosts or gameplay scripts.
    public sealed class RECONCosmeticGhostPresentationRegistry : MonoBehaviour
    {
        [Serializable] public sealed class Binding
        {
            public string itemId;
            public int weaponType; // 0 = any
            public GameObject visualPrefab;
        }
        [Serializable] public sealed class AttachmentBinding
        {
            public string itemId;
            public int weaponType; // 0 = any weapon category
            public GameObject visualPrefab;
        }
        [Serializable] public sealed class FirstPersonWeaponProfile
        {
            [Range(1,5)] public int weaponType=1;
            public AnimatorOverrideController weaponAnimatorOverride;
            public AnimatorOverrideController armsAnimatorOverride;
            public string weaponSocketPath;
            public bool overrideGripTransform;
            public bool overrideCameraOffsets;
            public Vector3 weaponGripLocalPosition;
            public Vector3 weaponGripLocalEuler;
            public Vector3 hipLocalPosition;
            public Vector3 aimLocalPosition;
            [Min(0f)] public float recoilMultiplier=1f;
            [Min(0f)] public float swayMultiplier=1f;
        }

        private sealed class Instance
        {
            public GameObject root, model, weapon, parachute, firstPersonWeapon, firstPersonArms;
            public Transform firstPersonWeaponSocket;
            public Animator firstPersonArmsAnimator;
            public RuntimeAnimatorController firstPersonArmsBaseController, firstPersonWeaponBaseController;
            public int appliedFirstPersonProfileType=int.MinValue;
            public Animator firstPersonAnimator;
            public bool fpAiming, fpReloading, fpSprinting;
            public float lastFirstPersonInspectionTime=-1000f;
            public int fpShotSequence, fpShotWeaponType, fpWeaponType;
            public bool hasFirstPersonAnimationState;
            public Vector3 firstPersonLocalPosition;
            public bool hasFirstPersonLocalPosition;
            public Vector3 firstPersonRecoilEuler;
            public Renderer[] bodyRenderers=Array.Empty<Renderer>();
            public bool[] bodyRendererDefaults=Array.Empty<bool>();
            public bool firstPersonActive;
            public string firstPersonWeaponSignature=string.Empty;
            public GameObject opticAttachment, barrelAttachment, magazineAttachment, gripAttachment;
            public int opticId=int.MinValue, barrelId=int.MinValue, magazineAttachmentId=int.MinValue, gripId=int.MinValue;
            public Animator animator;
            public int operatorId=int.MinValue, weaponSkinId=int.MinValue, weaponType=int.MinValue, parachuteId=int.MinValue;
            public bool parachuteVisible;
            public int lastCoverTransitionSequence;
            public bool hasCoverTransitionSequence;
            public int lastShotSequence;
            public int lastPresentedWeaponType;
            public bool hasPresentedWeaponType;
            public bool hasShotSequence;
            public Vector3 lastPosition;
            public bool hasLastPosition;
            public float smoothedSpeed, smoothedMoveX, smoothedMoveY;
            public float speedDampVelocity, moveXDampVelocity, moveYDampVelocity;
        }

        [Header("Operator")]
        [SerializeField] private GameObject defaultOperatorPrefab;
        [SerializeField] private Binding[] operatorSkins=Array.Empty<Binding>();
        [Header("Weapon")]
        [SerializeField] private string weaponSocketPath="Rig/RightHand/WeaponSocket";
        [SerializeField] private GameObject defaultWeaponPrefab;
        [SerializeField] private Binding[] weaponSkins=Array.Empty<Binding>();
        [Header("Weapon attachment bindings")]
        [SerializeField] private string opticSocketPath="AttachmentSockets/Optic";
        [SerializeField] private string barrelSocketPath="AttachmentSockets/Barrel";
        [SerializeField] private string magazineSocketPath="AttachmentSockets/Magazine";
        [SerializeField] private string gripSocketPath="AttachmentSockets/Grip";
        [SerializeField] private AttachmentBinding[] optics=Array.Empty<AttachmentBinding>();
        [SerializeField] private AttachmentBinding[] barrels=Array.Empty<AttachmentBinding>();
        [SerializeField] private AttachmentBinding[] magazineAttachments=Array.Empty<AttachmentBinding>();
        [SerializeField] private AttachmentBinding[] grips=Array.Empty<AttachmentBinding>();
        [Header("Parachute")]
        [SerializeField] private string parachuteSocketPath="Rig/ParachuteSocket";
        [SerializeField] private GameObject defaultParachutePrefab;
        [SerializeField] private Binding[] parachutes=Array.Empty<Binding>();
        [Header("Animator parameters (blank disables parameter)")]
        [SerializeField] private string speedParameter="Speed";
        [SerializeField] private string moveXParameter="MoveX";
        [SerializeField] private string moveYParameter="MoveY";
        [SerializeField] private string verticalSpeedParameter="VerticalSpeed";
        [SerializeField] private string groundedParameter="Grounded";
        [SerializeField] private string crouchedParameter="Crouched";
        [SerializeField] private string inCoverParameter="InCover";
        [SerializeField] private string coverTransitionParameter="CoverTransition";
        [SerializeField] private string aimingParameter="Aiming";
        [SerializeField] private string reloadingParameter="Reloading";
        [SerializeField] private string fireParameter="Fire";
        [SerializeField] private string recoilParameter="Recoil";
        [SerializeField] private string weaponSwitchParameter="WeaponSwitch";
        [SerializeField] private string shotWeaponTypeParameter="ShotWeaponType";
        [Header("First-person weapon Animator parameters (blank disables parameter)")]
        [SerializeField] private string firstPersonAimingParameter="Aiming";
        [SerializeField] private string firstPersonReloadingParameter="Reloading";
        [SerializeField] private string firstPersonFireTrigger="Fire";
        [SerializeField] private string firstPersonRecoilTrigger="Recoil";
        [SerializeField] private string firstPersonWeaponSwitchTrigger="WeaponSwitch";
        [SerializeField] private string firstPersonWeaponTypeParameter="WeaponType";
        [SerializeField] private string firstPersonShotWeaponTypeParameter="ShotWeaponType";
        [Header("First-person arms rig")]
        [SerializeField] private GameObject firstPersonArmsPrefab;
        [SerializeField] private Vector3 firstPersonArmsLocalPosition=Vector3.zero;
        [SerializeField] private Vector3 firstPersonArmsLocalEuler=Vector3.zero;
        [SerializeField] private string firstPersonArmsWeaponSocketPath="Rig/RightHand/WeaponSocket";
        [SerializeField] private Vector3 firstPersonWeaponGripLocalPosition=Vector3.zero;
        [SerializeField] private Vector3 firstPersonWeaponGripLocalEuler=Vector3.zero;
        [SerializeField] private FirstPersonWeaponProfile[] firstPersonWeaponProfiles=Array.Empty<FirstPersonWeaponProfile>();
        [SerializeField] private string firstPersonArmsAimingParameter="Aiming";
        [SerializeField] private string firstPersonArmsReloadingParameter="Reloading";
        [SerializeField] private string firstPersonArmsFireTrigger="Fire";
        [SerializeField] private string firstPersonArmsRecoilTrigger="Recoil";
        [SerializeField] private string firstPersonArmsWeaponSwitchTrigger="WeaponSwitch";
        [SerializeField] private string firstPersonAimBlendParameter="AimBlend";
        [SerializeField] private string firstPersonSprintParameter="Sprinting";
        [SerializeField] private string firstPersonReloadStartTrigger="ReloadStart";
        [SerializeField] private string firstPersonReloadEndTrigger="ReloadEnd";
        [SerializeField] private string firstPersonReloadInterruptedTrigger="ReloadInterrupted";
        [SerializeField] private string firstPersonSprintToFireTrigger="SprintToFire";
        [SerializeField] private string firstPersonSprintEndTrigger="SprintEnd";
        [SerializeField] private string firstPersonInspectTrigger="WeaponInspect";
        [SerializeField,Min(0f)] private float firstPersonInspectionCooldown=4f;
        [SerializeField,Min(0f)] private float firstPersonAimBlendDampTime=0.12f;
        [SerializeField,Min(0f)] private float firstPersonSprintSpeedThreshold=5.5f;
        [Header("First-person presentation smoothing")]
        [SerializeField,Min(0f)] private float firstPersonPositionSharpness=20f;
        [SerializeField,Min(0f)] private float firstPersonRotationSharpness=20f;
        [Header("First-person weapon handling")]
        [SerializeField,Min(0f)] private float firstPersonRecoilRecovery=18f;
        [SerializeField,Min(0f)] private float firstPersonRecoilPitch=2.4f;
        [SerializeField,Min(0f)] private float firstPersonRecoilYaw=0.65f;
        [SerializeField,Min(0f)] private float firstPersonSwayPosition=0.018f;
        [SerializeField,Min(0f)] private float firstPersonSwayRotation=1.6f;
        [SerializeField,Min(0f)] private float firstPersonMovementBob=0.012f;
        [SerializeField,Min(0f)] private float firstPersonBobFrequency=8f;
        [Header("Confirmed-shot visual effects")]
        [SerializeField] private GameObject muzzleFlashPrefab;
        [SerializeField] private GameObject shellCasingPrefab;
        [SerializeField] private string muzzleSocketPath="MuzzleSocket";
        [SerializeField] private string shellEjectSocketPath="ShellEjectSocket";
        [SerializeField,Min(0.05f)] private float muzzleFlashLifetime=0.8f;
        [SerializeField,Min(0.1f)] private float shellCasingLifetime=3f;
        [SerializeField,Min(0f)] private float shellEjectionImpulse=1.2f;
        [SerializeField,Min(0f)] private float shellUpwardImpulse=0.45f;
        [SerializeField,Min(0f)] private float shellSpinImpulse=0.3f;
        [SerializeField] private string weaponTypeParameter="WeaponType";
        [SerializeField] private string parachuteParameter="Parachute";

        private readonly Dictionary<Entity,Instance> instances=new Dictionary<Entity,Instance>();
        private int speedHash, moveXHash, moveYHash, verticalSpeedHash, groundedHash, crouchedHash,
            inCoverHash, coverTransitionHash, aimingHash, reloadingHash, fireHash, recoilHash,
            weaponSwitchHash, shotWeaponTypeHash, weaponTypeHash, parachuteHash;
        private int firstPersonAimingHash, firstPersonReloadingHash, firstPersonFireHash,
            firstPersonRecoilHash, firstPersonWeaponSwitchHash, firstPersonWeaponTypeHash,
            firstPersonShotWeaponTypeHash, firstPersonArmsAimingHash, firstPersonArmsReloadingHash,
            firstPersonArmsFireHash, firstPersonArmsRecoilHash, firstPersonArmsWeaponSwitchHash,
            firstPersonAimBlendHash, firstPersonSprintHash, firstPersonReloadStartHash,
            firstPersonReloadEndHash, firstPersonReloadInterruptedHash, firstPersonSprintToFireHash,
            firstPersonSprintEndHash, firstPersonInspectHash;

        private void Awake()
        {
            speedHash=Hash(speedParameter); moveXHash=Hash(moveXParameter); moveYHash=Hash(moveYParameter);
            verticalSpeedHash=Hash(verticalSpeedParameter);
            groundedHash=Hash(groundedParameter); crouchedHash=Hash(crouchedParameter);
            inCoverHash=Hash(inCoverParameter); coverTransitionHash=Hash(coverTransitionParameter);
            aimingHash=Hash(aimingParameter); reloadingHash=Hash(reloadingParameter);
            fireHash=Hash(fireParameter); recoilHash=Hash(recoilParameter);
            weaponSwitchHash=Hash(weaponSwitchParameter); shotWeaponTypeHash=Hash(shotWeaponTypeParameter);
            weaponTypeHash=Hash(weaponTypeParameter);
            parachuteHash=Hash(parachuteParameter);
            firstPersonAimingHash=Hash(firstPersonAimingParameter);
            firstPersonReloadingHash=Hash(firstPersonReloadingParameter);
            firstPersonFireHash=Hash(firstPersonFireTrigger);
            firstPersonRecoilHash=Hash(firstPersonRecoilTrigger);
            firstPersonWeaponSwitchHash=Hash(firstPersonWeaponSwitchTrigger);
            firstPersonWeaponTypeHash=Hash(firstPersonWeaponTypeParameter);
            firstPersonShotWeaponTypeHash=Hash(firstPersonShotWeaponTypeParameter);
            firstPersonArmsAimingHash=Hash(firstPersonArmsAimingParameter);
            firstPersonArmsReloadingHash=Hash(firstPersonArmsReloadingParameter);
            firstPersonArmsFireHash=Hash(firstPersonArmsFireTrigger);
            firstPersonArmsRecoilHash=Hash(firstPersonArmsRecoilTrigger);
            firstPersonArmsWeaponSwitchHash=Hash(firstPersonArmsWeaponSwitchTrigger);
            firstPersonAimBlendHash=Hash(firstPersonAimBlendParameter);
            firstPersonSprintHash=Hash(firstPersonSprintParameter);
            firstPersonReloadStartHash=Hash(firstPersonReloadStartTrigger);
            firstPersonReloadEndHash=Hash(firstPersonReloadEndTrigger);
            firstPersonReloadInterruptedHash=Hash(firstPersonReloadInterruptedTrigger);
            firstPersonSprintToFireHash=Hash(firstPersonSprintToFireTrigger);
            firstPersonSprintEndHash=Hash(firstPersonSprintEndTrigger);
            firstPersonInspectHash=Hash(firstPersonInspectTrigger);
        }

        public void Synchronize(Entity player,int operatorSkinId,int weaponSkinId,int weaponType,
            int opticId,int barrelId,int magazineAttachmentId,int gripId,int parachuteId,
            bool parachuteVisible,bool crouched,bool grounded,bool aiming,bool reloading,int shotSequence,int shotWeaponType,
            float verticalSpeed,bool inCover,int coverTransitionSequence,float3 position,quaternion rotation,float scale)
        {
            var operatorPrefab=Resolve(operatorSkins,operatorSkinId,0)??defaultOperatorPrefab;
            if(operatorPrefab==null){Remove(player);return;}
            if(!instances.TryGetValue(player,out var instance))
            {
                instance=new Instance{root=new GameObject("RECON_PlayerVisual_"+player.Index),
                    lastCoverTransitionSequence=coverTransitionSequence,hasCoverTransitionSequence=true,
                    lastShotSequence=shotSequence,hasShotSequence=true};
                instances.Add(player,instance);
            }
            if(instance.model==null||instance.operatorId!=operatorSkinId)
            {
                if(instance.model!=null)Destroy(instance.model);
                instance.model=Instantiate(operatorPrefab,instance.root.transform,false);
                instance.model.name=operatorPrefab.name;
                instance.animator=instance.model.GetComponentInChildren<Animator>(true);
                instance.bodyRenderers=instance.model.GetComponentsInChildren<Renderer>(true);
                instance.bodyRendererDefaults=new bool[instance.bodyRenderers.Length];
                for(int i=0;i<instance.bodyRenderers.Length;i++)
                    instance.bodyRendererDefaults[i]=instance.bodyRenderers[i]!=null&&instance.bodyRenderers[i].enabled;
                instance.firstPersonActive=false;
                instance.operatorId=operatorSkinId;
                ResetAttachments(instance);
            }

            Vector3 next=new Vector3(position.x,position.y,position.z);
            Quaternion nextRotation=new Quaternion(rotation.value.x,rotation.value.y,rotation.value.z,rotation.value.w);
            Vector3 localVelocity=Vector3.zero;
            float rawSpeed=0f;
            if(instance.hasLastPosition&&Time.deltaTime>0.0001f)
            {
                Vector3 delta=next-instance.lastPosition;
                delta.y=0f;
                rawSpeed=delta.magnitude/Time.deltaTime;
                localVelocity=Quaternion.Inverse(nextRotation)*(delta/Time.deltaTime);
                localVelocity.y=0f;
            }
            instance.lastPosition=next;instance.hasLastPosition=true;
            instance.root.transform.SetPositionAndRotation(next,nextRotation);
            float safeScale=math.isfinite(scale)&&scale>0.01f?scale:1f;
            instance.root.transform.localScale=Vector3.one*safeScale;
            const float animationDampTime=0.08f;
            instance.smoothedSpeed=Mathf.SmoothDamp(instance.smoothedSpeed,Mathf.Clamp(rawSpeed,0f,12f),
                ref instance.speedDampVelocity,animationDampTime);
            instance.smoothedMoveX=Mathf.SmoothDamp(instance.smoothedMoveX,Mathf.Clamp(localVelocity.x/7f,-1f,1f),
                ref instance.moveXDampVelocity,animationDampTime);
            instance.smoothedMoveY=Mathf.SmoothDamp(instance.smoothedMoveY,Mathf.Clamp(localVelocity.z/7f,-1f,1f),
                ref instance.moveYDampVelocity,animationDampTime);
            SyncAnimator(instance,instance.smoothedSpeed,instance.smoothedMoveX,instance.smoothedMoveY,
                verticalSpeed,grounded,crouched,aiming,reloading,shotSequence,shotWeaponType,weaponType,parachuteVisible,
                inCover,coverTransitionSequence);
            SyncWeapon(instance,weaponSkinId,weaponType);
            SyncWeaponAttachments(instance,opticId,barrelId,magazineAttachmentId,gripId,weaponType);
            SyncParachute(instance,parachuteId,parachuteVisible);
            SyncFirstPersonWeaponAnimation(instance,aiming,reloading,shotSequence,shotWeaponType,weaponType,instance.smoothedSpeed);
        }

        public GameObject ResolveWeaponPrefab(int skinId,int weaponType)
            => Resolve(weaponSkins,skinId,weaponType)??defaultWeaponPrefab;

        public Transform GetWeaponVisualRoot(Entity player)
            => instances.TryGetValue(player,out var instance)&&instance.weapon!=null
                ? instance.weapon.transform : null;

        /// <summary>Switches the locally owned visual to a camera-mounted weapon clone without changing gameplay state.</summary>
        public void SetFirstPersonPresentation(Entity player,bool enabled,Transform cameraTransform,
            Vector3 hipLocalPosition,Vector3 aimLocalPosition,bool aiming)
        {
            if(!instances.TryGetValue(player,out var instance)||instance.model==null)return;
            if(instance.firstPersonActive!=enabled)
            {
                instance.firstPersonActive=enabled;
                for(int i=0;i<instance.bodyRenderers.Length;i++)
                    if(instance.bodyRenderers[i]!=null)
                        instance.bodyRenderers[i].enabled=!enabled&&i<instance.bodyRendererDefaults.Length&&instance.bodyRendererDefaults[i];
                if(!enabled&&instance.weapon!=null)instance.weapon.SetActive(true);
                if(!enabled)
                {
                    if(instance.firstPersonWeapon!=null)Destroy(instance.firstPersonWeapon);
                    if(instance.firstPersonArms!=null)Destroy(instance.firstPersonArms);
                    instance.firstPersonWeapon=null;
                    instance.firstPersonArms=null;
                    instance.firstPersonArmsAnimator=null;
                    instance.firstPersonWeaponSocket=null;
                    instance.appliedFirstPersonProfileType=int.MinValue;
                    instance.firstPersonWeaponSignature=string.Empty;
                }
            }
            if(!enabled||cameraTransform==null)return;
            EnsureFirstPersonArms(instance,cameraTransform);
            var weaponProfile=ResolveFirstPersonWeaponProfile(instance.weaponType);
            ApplyFirstPersonWeaponProfile(instance,weaponProfile);
            if(instance.weapon==null)
            {
                if(instance.firstPersonWeapon!=null)Destroy(instance.firstPersonWeapon);
                instance.firstPersonWeapon=null;
                return;
            }
            string signature=instance.weaponSkinId+":"+instance.weaponType+":"+
                instance.opticId+":"+instance.barrelId+":"+instance.magazineAttachmentId+":"+instance.gripId;
            bool createdWeaponClone=false;
            if(instance.firstPersonWeapon==null||instance.firstPersonWeaponSignature!=signature)
            {
                if(instance.firstPersonWeapon!=null)Destroy(instance.firstPersonWeapon);
                if(!instance.weapon.activeSelf)instance.weapon.SetActive(true);
                instance.firstPersonWeapon=Instantiate(instance.weapon,cameraTransform,false);
                instance.firstPersonWeapon.SetActive(true);
                instance.firstPersonWeapon.name=instance.weapon.name+"_FirstPerson";
                instance.firstPersonAnimator=instance.firstPersonWeapon.GetComponentInChildren<Animator>(true);
                instance.firstPersonWeaponBaseController=instance.firstPersonAnimator!=null
                    ?instance.firstPersonAnimator.runtimeAnimatorController:null;
                instance.hasFirstPersonAnimationState=false;
                instance.hasFirstPersonLocalPosition=false;
                instance.firstPersonWeaponSignature=signature;
                createdWeaponClone=true;
            }
            instance.weapon.SetActive(false);
            if(instance.firstPersonWeaponSocket!=null)
            {
                if(instance.firstPersonWeapon.transform.parent!=instance.firstPersonWeaponSocket)
                    instance.firstPersonWeapon.transform.SetParent(instance.firstPersonWeaponSocket,false);
                bool customGrip=weaponProfile!=null&&weaponProfile.overrideGripTransform;
                Vector3 gripPosition=customGrip?weaponProfile.weaponGripLocalPosition:firstPersonWeaponGripLocalPosition;
                Vector3 gripEuler=customGrip?weaponProfile.weaponGripLocalEuler:firstPersonWeaponGripLocalEuler;
                ApplyFirstPersonWeaponHandling(instance,instance.firstPersonWeapon.transform,
                    gripPosition,Quaternion.Euler(gripEuler),weaponProfile);
            }
            else
            {
                if(instance.firstPersonWeapon.transform.parent!=cameraTransform)
                    instance.firstPersonWeapon.transform.SetParent(cameraTransform,false);
                bool customOffsets=weaponProfile!=null&&weaponProfile.overrideCameraOffsets;
                Vector3 profileHip=customOffsets?weaponProfile.hipLocalPosition:hipLocalPosition;
                Vector3 profileAim=customOffsets?weaponProfile.aimLocalPosition:aimLocalPosition;
                Vector3 desiredPosition=aiming?profileAim:profileHip;
                if(!instance.hasFirstPersonLocalPosition)
                {
                    instance.firstPersonLocalPosition=desiredPosition;
                    instance.hasFirstPersonLocalPosition=true;
                }
                else
                {
                    float positionFactor=firstPersonPositionSharpness<=0f?1f:
                        1f-Mathf.Exp(-firstPersonPositionSharpness*Time.deltaTime);
                    instance.firstPersonLocalPosition=Vector3.Lerp(instance.firstPersonLocalPosition,desiredPosition,positionFactor);
                }
                ApplyFirstPersonWeaponHandling(instance,instance.firstPersonWeapon.transform,
                    instance.firstPersonLocalPosition,Quaternion.identity,weaponProfile);
            }
            if(createdWeaponClone&&weaponProfile!=null&&weaponProfile.weaponAnimatorOverride!=null&&
                instance.firstPersonAnimator!=null)
            {
                instance.firstPersonAnimator.runtimeAnimatorController=weaponProfile.weaponAnimatorOverride;
                instance.hasFirstPersonAnimationState=false;
            }
            InitializeFirstPersonWeaponAnimator(instance);
            if(createdWeaponClone&&instance.firstPersonAnimator!=null&&
                instance.firstPersonAnimator.isActiveAndEnabled&&firstPersonWeaponSwitchHash!=0)
                instance.firstPersonAnimator.SetTrigger(firstPersonWeaponSwitchHash);
        }

        /// <summary>Requests a local first-person inspection animation without changing weapon or combat state.</summary>
        public bool TriggerWeaponInspection(Entity player)
        {
            if(!instances.TryGetValue(player,out var instance)||!instance.firstPersonActive||
                instance.firstPersonWeapon==null||!instance.hasFirstPersonAnimationState||
                instance.fpAiming||instance.fpReloading||instance.fpSprinting||
                Time.time-instance.lastFirstPersonInspectionTime<firstPersonInspectionCooldown||
                firstPersonInspectHash==0)
                return false;
            if(instance.firstPersonAnimator!=null&&instance.firstPersonAnimator.isActiveAndEnabled)
                instance.firstPersonAnimator.SetTrigger(firstPersonInspectHash);
            if(instance.firstPersonArmsAnimator!=null&&instance.firstPersonArmsAnimator.isActiveAndEnabled)
                instance.firstPersonArmsAnimator.SetTrigger(firstPersonInspectHash);
            instance.lastFirstPersonInspectionTime=Time.time;
            return true;
        }

        public void SetPlayerVisualVisible(Entity player,bool visible)
        {
            if(instances.TryGetValue(player,out var instance)&&instance.root!=null&&instance.root.activeSelf!=visible)
                instance.root.SetActive(visible);
        }

        public void TriggerAnimator(Entity player,string triggerName)
        {
            if(string.IsNullOrWhiteSpace(triggerName)||!instances.TryGetValue(player,out var instance)||instance.animator==null)return;
            instance.animator.SetTrigger(Animator.StringToHash(triggerName));
        }

        public void SetAnimatorBool(Entity player,string parameterName,bool value)
        {
            if(string.IsNullOrWhiteSpace(parameterName)||!instances.TryGetValue(player,out var instance)||instance.animator==null)return;
            instance.animator.SetBool(Animator.StringToHash(parameterName),value);
        }

        public void RemoveMissing(HashSet<Entity> livePlayers)
        {
            var stale=new List<Entity>();
            foreach(var pair in instances)if(!livePlayers.Contains(pair.Key))stale.Add(pair.Key);
            foreach(var entity in stale)Remove(entity);
        }
        public void ClearAll()
        {
            foreach(var pair in instances)if(pair.Value.root!=null)Destroy(pair.Value.root);
            instances.Clear();
        }
        private void SyncFirstPersonWeaponAnimation(Instance instance,bool aiming,bool reloading,
            int shotSequence,int shotWeaponType,int weaponType,float movementSpeed)
        {
            bool weaponChanged=instance.hasFirstPersonAnimationState&&instance.fpWeaponType!=weaponType;
            bool shotChanged=instance.hasFirstPersonAnimationState&&instance.fpShotSequence!=shotSequence;
            bool reloadStarted=instance.hasFirstPersonAnimationState&&!instance.fpReloading&&reloading;
            bool reloadEnded=instance.hasFirstPersonAnimationState&&instance.fpReloading&&!reloading;
            bool sprinting=movementSpeed>=firstPersonSprintSpeedThreshold;
            bool sprintEnded=instance.hasFirstPersonAnimationState&&instance.fpSprinting&&!sprinting;
            bool sprintToFire=shotChanged&&sprinting;
            bool reloadInterrupted=reloadEnded&&(shotChanged||weaponChanged);
            if(shotChanged)
            {
                PresentFirstPersonShot(instance);
                var profile=ResolveFirstPersonWeaponProfile(shotWeaponType);
                float recoilScale=profile!=null?profile.recoilMultiplier:1f;
                instance.firstPersonRecoilEuler+=new Vector3(
                    -firstPersonRecoilPitch*recoilScale,
                    UnityEngine.Random.Range(-firstPersonRecoilYaw,firstPersonRecoilYaw)*recoilScale,0f);
            }
            instance.fpAiming=aiming;instance.fpReloading=reloading;instance.fpSprinting=sprinting;
            instance.fpShotSequence=shotSequence;instance.fpShotWeaponType=shotWeaponType;
            instance.fpWeaponType=weaponType;
            var animator=instance.firstPersonAnimator;
            if(animator!=null&&animator.isActiveAndEnabled)
            {
                if(!instance.hasFirstPersonAnimationState)ApplyFirstPersonWeaponAnimatorState(instance);
                else
                {
                    if(firstPersonAimingHash!=0)animator.SetBool(firstPersonAimingHash,aiming);
                    if(firstPersonAimBlendHash!=0)animator.SetFloat(firstPersonAimBlendHash,aiming?1f:0f,
                        firstPersonAimBlendDampTime,Time.deltaTime);
                    if(firstPersonReloadingHash!=0)animator.SetBool(firstPersonReloadingHash,reloading);
                    if(firstPersonSprintHash!=0)animator.SetBool(firstPersonSprintHash,sprinting);
                    if(firstPersonWeaponTypeHash!=0)animator.SetInteger(firstPersonWeaponTypeHash,Mathf.Clamp(weaponType,0,5));
                    if(reloadStarted&&firstPersonReloadStartHash!=0)animator.SetTrigger(firstPersonReloadStartHash);
                    if(reloadEnded)
                    {
                        int trigger=reloadInterrupted?firstPersonReloadInterruptedHash:firstPersonReloadEndHash;
                        if(trigger!=0)animator.SetTrigger(trigger);
                    }
                    if(shotChanged)
                    {
                        if(firstPersonShotWeaponTypeHash!=0)animator.SetInteger(firstPersonShotWeaponTypeHash,Mathf.Clamp(shotWeaponType,0,5));
                        if(firstPersonFireHash!=0)animator.SetTrigger(firstPersonFireHash);
                        if(firstPersonRecoilHash!=0)animator.SetTrigger(firstPersonRecoilHash);
                        if(sprintToFire&&firstPersonSprintToFireHash!=0)animator.SetTrigger(firstPersonSprintToFireHash);
                    }
                    if(weaponChanged&&firstPersonWeaponSwitchHash!=0)animator.SetTrigger(firstPersonWeaponSwitchHash);
                    if(sprintEnded&&firstPersonSprintEndHash!=0)animator.SetTrigger(firstPersonSprintEndHash);
                }
            }
            SyncFirstPersonArmsAnimator(instance,aiming,reloading,shotChanged,weaponChanged,
                sprinting,reloadStarted,reloadEnded,reloadInterrupted,sprintToFire,sprintEnded);
        }

        private void EnsureFirstPersonArms(Instance instance,Transform cameraTransform)
        {
            if(firstPersonArmsPrefab==null||cameraTransform==null)return;
            if(instance.firstPersonArms==null)
            {
                instance.firstPersonArms=Instantiate(firstPersonArmsPrefab,cameraTransform,false);
                instance.firstPersonArms.name=firstPersonArmsPrefab.name+"_FirstPersonArms";
                instance.firstPersonArmsAnimator=instance.firstPersonArms.GetComponentInChildren<Animator>(true);
                if(instance.firstPersonArmsAnimator!=null)
                {
                    instance.firstPersonArmsAnimator.applyRootMotion=false;
                    instance.firstPersonArmsBaseController=instance.firstPersonArmsAnimator.runtimeAnimatorController;
                }
                instance.firstPersonWeaponSocket=FindSocket(instance.firstPersonArms.transform,firstPersonArmsWeaponSocketPath);
            }
            instance.firstPersonArms.transform.localPosition=firstPersonArmsLocalPosition;
            instance.firstPersonArms.transform.localRotation=Quaternion.Euler(firstPersonArmsLocalEuler);
        }

        private void ApplyFirstPersonWeaponHandling(Instance instance,Transform weaponTransform,
            Vector3 basePosition,Quaternion baseRotation,FirstPersonWeaponProfile profile)
        {
            float profileSway=profile!=null?profile.swayMultiplier:1f;
            float swayScale=profileSway*(instance.fpAiming?0.35f:1f);
            float speed01=Mathf.Clamp01(instance.smoothedSpeed/7f);
            float lateral=instance.smoothedMoveX;
            float forward=instance.smoothedMoveY;
            float bob=instance.fpSprinting?Mathf.Sin(Time.time*firstPersonBobFrequency)*firstPersonMovementBob*speed01:0f;
            Vector3 swayPosition=new Vector3(-lateral*firstPersonSwayPosition,
                bob-forward*firstPersonSwayPosition*0.35f,0f)*swayScale;
            Vector3 swayEuler=new Vector3(-forward*firstPersonSwayRotation*0.35f,
                -lateral*firstPersonSwayRotation,-lateral*firstPersonSwayRotation*0.55f)*swayScale;
            float recoilFactor=firstPersonRecoilRecovery<=0f?1f:
                1f-Mathf.Exp(-firstPersonRecoilRecovery*Time.deltaTime);
            instance.firstPersonRecoilEuler=Vector3.Lerp(instance.firstPersonRecoilEuler,Vector3.zero,recoilFactor);
            weaponTransform.localPosition=basePosition+swayPosition;
            weaponTransform.localRotation=baseRotation*Quaternion.Euler(instance.firstPersonRecoilEuler+swayEuler);
        }

        private FirstPersonWeaponProfile ResolveFirstPersonWeaponProfile(int weaponType)
        {
            if(firstPersonWeaponProfiles==null)return null;
            foreach(var profile in firstPersonWeaponProfiles)
                if(profile!=null&&profile.weaponType==weaponType)return profile;
            return null;
        }

        private void ApplyFirstPersonWeaponProfile(Instance instance,FirstPersonWeaponProfile profile)
        {
            int profileType=profile!=null?profile.weaponType:instance.weaponType;
            if(instance.appliedFirstPersonProfileType==profileType)return;
            instance.appliedFirstPersonProfileType=profileType;
            if(instance.firstPersonArmsAnimator!=null)
                instance.firstPersonArmsAnimator.runtimeAnimatorController=profile!=null&&profile.armsAnimatorOverride!=null
                    ?profile.armsAnimatorOverride:instance.firstPersonArmsBaseController;
            if(instance.firstPersonAnimator!=null)
            {
                instance.firstPersonAnimator.runtimeAnimatorController=profile!=null&&profile.weaponAnimatorOverride!=null
                    ?profile.weaponAnimatorOverride:instance.firstPersonWeaponBaseController;
                instance.hasFirstPersonAnimationState=false;
                ApplyFirstPersonWeaponAnimatorState(instance);
                instance.hasFirstPersonAnimationState=true;
            }
            string socketPath=profile!=null&&!string.IsNullOrWhiteSpace(profile.weaponSocketPath)
                ?profile.weaponSocketPath:firstPersonArmsWeaponSocketPath;
            instance.firstPersonWeaponSocket=instance.firstPersonArms!=null
                ?FindSocket(instance.firstPersonArms.transform,socketPath):null;
            if(instance.firstPersonWeapon!=null&&instance.firstPersonWeaponSocket!=null)
                instance.firstPersonWeapon.transform.SetParent(instance.firstPersonWeaponSocket,false);
        }

        private void PresentFirstPersonShot(Instance instance)
        {
            if(instance.firstPersonWeapon==null)return;
            Transform weaponRoot=instance.firstPersonWeapon.transform;
            PresentMuzzleFlash(weaponRoot);
            if(shellCasingPrefab==null)return;
            Transform ejectSocket=FindSocket(weaponRoot,shellEjectSocketPath);
            if(ejectSocket==null)return;
            GameObject casing=Instantiate(shellCasingPrefab,ejectSocket.position,ejectSocket.rotation);
            Rigidbody body=casing.GetComponentInChildren<Rigidbody>();
            if(body!=null)
            {
                Vector3 ejectDirection=(ejectSocket.right+ejectSocket.up*0.2f).normalized;
                body.AddForce(ejectDirection*shellEjectionImpulse+Vector3.up*shellUpwardImpulse,ForceMode.Impulse);
                if(shellSpinImpulse>0f)
                    body.AddTorque(UnityEngine.Random.insideUnitSphere*shellSpinImpulse,ForceMode.Impulse);
            }
            Destroy(casing,Mathf.Max(0.1f,shellCasingLifetime));
        }

        private void PresentMuzzleFlash(Transform weaponRoot)
        {
            if(muzzleFlashPrefab==null||weaponRoot==null)return;
            Transform muzzleSocket=FindSocket(weaponRoot,muzzleSocketPath);
            if(muzzleSocket==null)return;
            GameObject flash=Instantiate(muzzleFlashPrefab,muzzleSocket.position,muzzleSocket.rotation);
            var particles=flash.GetComponentsInChildren<ParticleSystem>(true);
            foreach(var particle in particles)particle.Play(true);
            Destroy(flash,Mathf.Max(0.05f,muzzleFlashLifetime));
        }

        private void SyncFirstPersonArmsAnimator(Instance instance,bool aiming,bool reloading,bool shotChanged,
            bool weaponChanged,bool sprinting,bool reloadStarted,bool reloadEnded,bool reloadInterrupted,bool sprintToFire,bool sprintEnded)
        {
            var animator=instance.firstPersonArmsAnimator;
            if(animator==null||!animator.isActiveAndEnabled)return;
            if(firstPersonArmsAimingHash!=0)animator.SetBool(firstPersonArmsAimingHash,aiming);
            if(firstPersonAimBlendHash!=0)animator.SetFloat(firstPersonAimBlendHash,aiming?1f:0f,
                firstPersonAimBlendDampTime,Time.deltaTime);
            if(firstPersonArmsReloadingHash!=0)animator.SetBool(firstPersonArmsReloadingHash,reloading);
            if(firstPersonSprintHash!=0)animator.SetBool(firstPersonSprintHash,sprinting);
            if(reloadStarted&&firstPersonReloadStartHash!=0)animator.SetTrigger(firstPersonReloadStartHash);
            if(reloadEnded)
            {
                int trigger=reloadInterrupted?firstPersonReloadInterruptedHash:firstPersonReloadEndHash;
                if(trigger!=0)animator.SetTrigger(trigger);
            }
            if(shotChanged)
            {
                if(firstPersonArmsFireHash!=0)animator.SetTrigger(firstPersonArmsFireHash);
                if(firstPersonArmsRecoilHash!=0)animator.SetTrigger(firstPersonArmsRecoilHash);
                if(sprintToFire&&firstPersonSprintToFireHash!=0)animator.SetTrigger(firstPersonSprintToFireHash);
            }
            if(weaponChanged&&firstPersonArmsWeaponSwitchHash!=0)animator.SetTrigger(firstPersonArmsWeaponSwitchHash);
            if(sprintEnded&&firstPersonSprintEndHash!=0)animator.SetTrigger(firstPersonSprintEndHash);
        }

        private void InitializeFirstPersonWeaponAnimator(Instance instance)
        {
            if(instance.firstPersonAnimator==null||!instance.firstPersonAnimator.isActiveAndEnabled)return;
            ApplyFirstPersonWeaponAnimatorState(instance);
            instance.hasFirstPersonAnimationState=true;
        }

        private void ApplyFirstPersonWeaponAnimatorState(Instance instance)
        {
            var animator=instance.firstPersonAnimator;
            if(animator==null)return;
            if(firstPersonAimingHash!=0)animator.SetBool(firstPersonAimingHash,instance.fpAiming);
            if(firstPersonAimBlendHash!=0)animator.SetFloat(firstPersonAimBlendHash,instance.fpAiming?1f:0f);
            if(firstPersonReloadingHash!=0)animator.SetBool(firstPersonReloadingHash,instance.fpReloading);
            if(firstPersonSprintHash!=0)animator.SetBool(firstPersonSprintHash,instance.fpSprinting);
            if(firstPersonWeaponTypeHash!=0)animator.SetInteger(firstPersonWeaponTypeHash,Mathf.Clamp(instance.fpWeaponType,0,5));
            if(firstPersonShotWeaponTypeHash!=0)animator.SetInteger(firstPersonShotWeaponTypeHash,Mathf.Clamp(instance.fpShotWeaponType,0,5));
        }

        private void SyncAnimator(Instance instance,float speed,float moveX,float moveY,float verticalSpeed,
            bool grounded,bool crouched,bool aiming,bool reloading,int shotSequence,int shotWeaponType,int weaponType,
            bool parachute,bool inCover,int coverTransitionSequence)
        {
            bool confirmedShot=instance.hasShotSequence&&instance.lastShotSequence!=shotSequence;
            if(confirmedShot)
            {
                instance.lastShotSequence=shotSequence;
                if(!instance.firstPersonActive)PresentMuzzleFlash(instance.weapon!=null?instance.weapon.transform:null);
            }
            else if(!instance.hasShotSequence)
            {
                instance.lastShotSequence=shotSequence;
                instance.hasShotSequence=true;
            }
            var animator=instance.animator;
            if(animator==null||!animator.isActiveAndEnabled)return;
            if(speedHash!=0)animator.SetFloat(speedHash,Mathf.Clamp(speed,0f,12f));
            if(moveXHash!=0)animator.SetFloat(moveXHash,Mathf.Clamp(moveX,-1f,1f));
            if(moveYHash!=0)animator.SetFloat(moveYHash,Mathf.Clamp(moveY,-1f,1f));
            if(verticalSpeedHash!=0)animator.SetFloat(verticalSpeedHash,Mathf.Clamp(verticalSpeed,-30f,20f));
            if(groundedHash!=0)animator.SetBool(groundedHash,grounded);
            if(crouchedHash!=0)animator.SetBool(crouchedHash,crouched);
            if(inCoverHash!=0)animator.SetBool(inCoverHash,inCover);
            if(instance.hasCoverTransitionSequence &&
                instance.lastCoverTransitionSequence!=coverTransitionSequence)
            {
                instance.lastCoverTransitionSequence=coverTransitionSequence;
                if(coverTransitionHash!=0)animator.SetTrigger(coverTransitionHash);
            }
            else if(!instance.hasCoverTransitionSequence)
            {
                instance.lastCoverTransitionSequence=coverTransitionSequence;
                instance.hasCoverTransitionSequence=true;
            }
            if(aimingHash!=0)animator.SetBool(aimingHash,aiming);
            if(reloadingHash!=0)animator.SetBool(reloadingHash,reloading);
            if(instance.hasPresentedWeaponType && instance.lastPresentedWeaponType!=weaponType && weaponSwitchHash!=0)
                animator.SetTrigger(weaponSwitchHash);
            instance.lastPresentedWeaponType=weaponType;
            instance.hasPresentedWeaponType=true;
            if(confirmedShot)
            {
                if(shotWeaponTypeHash!=0)animator.SetInteger(shotWeaponTypeHash,Mathf.Clamp(shotWeaponType,0,5));
                if(fireHash!=0)animator.SetTrigger(fireHash);
                if(recoilHash!=0)animator.SetTrigger(recoilHash);
            }
            if(weaponTypeHash!=0)animator.SetInteger(weaponTypeHash,Mathf.Clamp(weaponType,0,5));
            if(parachuteHash!=0)animator.SetBool(parachuteHash,parachute);
        }
        private void SyncWeapon(Instance instance,int skinId,int weaponType)
        {
            if(instance.weaponSkinId==skinId&&instance.weaponType==weaponType&&instance.weapon!=null)return;
            if(instance.weapon!=null)Destroy(instance.weapon);
            ClearWeaponAttachments(instance);
            instance.weapon=null;instance.weaponSkinId=skinId;instance.weaponType=weaponType;
            if(weaponType<=0||instance.model==null)return;
            var prefab=ResolveWeaponPrefab(skinId,weaponType);
            var socket=FindSocket(instance.model.transform,weaponSocketPath);
            if(prefab!=null&&socket!=null)instance.weapon=Instantiate(prefab,socket,false);
        }
        private static void ClearWeaponAttachments(Instance instance)
        {
            ClearAttachment(ref instance.opticAttachment,ref instance.opticId,int.MinValue);
            ClearAttachment(ref instance.barrelAttachment,ref instance.barrelId,int.MinValue);
            ClearAttachment(ref instance.magazineAttachment,ref instance.magazineAttachmentId,int.MinValue);
            ClearAttachment(ref instance.gripAttachment,ref instance.gripId,int.MinValue);
        }
        private void SyncWeaponAttachments(Instance instance,int opticId,int barrelId,int magazineId,int gripId,int weaponType)
        {
            if(instance.weapon==null)
            {
                ClearAttachment(ref instance.opticAttachment,ref instance.opticId,0);
                ClearAttachment(ref instance.barrelAttachment,ref instance.barrelId,0);
                ClearAttachment(ref instance.magazineAttachment,ref instance.magazineAttachmentId,0);
                ClearAttachment(ref instance.gripAttachment,ref instance.gripId,0);
                return;
            }
            SyncAttachment(instance.weapon.transform,ref instance.opticAttachment,ref instance.opticId,
                optics,opticId,weaponType,opticSocketPath);
            SyncAttachment(instance.weapon.transform,ref instance.barrelAttachment,ref instance.barrelId,
                barrels,barrelId,weaponType,barrelSocketPath);
            SyncAttachment(instance.weapon.transform,ref instance.magazineAttachment,ref instance.magazineAttachmentId,
                magazineAttachments,magazineId,weaponType,magazineSocketPath);
            SyncAttachment(instance.weapon.transform,ref instance.gripAttachment,ref instance.gripId,
                grips,gripId,weaponType,gripSocketPath);
        }
        private static void SyncAttachment(Transform weaponRoot,ref GameObject current,ref int currentId,
            AttachmentBinding[] bindings,int itemId,int weaponType,string socketPath)
        {
            if(currentId==itemId&&current!=null)return;
            if(current!=null)Destroy(current);
            current=null;currentId=itemId;
            if(itemId==0||weaponRoot==null)return;
            var prefab=ResolveAttachment(bindings,itemId,weaponType);
            var socket=FindSocket(weaponRoot,socketPath);
            if(prefab!=null&&socket!=null)current=Instantiate(prefab,socket,false);
        }
        private static void ClearAttachment(ref GameObject current,ref int currentId,int nextId)
        {
            if(current!=null)Destroy(current);
            current=null;currentId=nextId;
        }
        private static GameObject ResolveAttachment(AttachmentBinding[] bindings,int id,int weaponType)
        {
            if(id==0||bindings==null)return null;
            foreach(var binding in bindings)
                if(binding!=null&&binding.visualPrefab!=null&&RECON.Entities.RECONCosmeticId.Hash(binding.itemId)==id&&
                    (binding.weaponType==0||binding.weaponType==weaponType))return binding.visualPrefab;
            return null;
        }
        private void SyncParachute(Instance instance,int cosmeticId,bool visible)
        {
            if(instance.parachuteId==cosmeticId&&instance.parachuteVisible==visible&&(instance.parachute!=null||!visible))return;
            if(instance.parachute!=null)Destroy(instance.parachute);
            instance.parachute=null;instance.parachuteId=cosmeticId;instance.parachuteVisible=visible;
            if(!visible||instance.model==null)return;
            var prefab=Resolve(parachutes,cosmeticId,0)??defaultParachutePrefab;
            var socket=FindSocket(instance.model.transform,parachuteSocketPath);
            if(prefab!=null&&socket!=null)instance.parachute=Instantiate(prefab,socket,false);
        }
        private static Transform FindSocket(Transform root,string path)
        {if(root==null)return null;return string.IsNullOrWhiteSpace(path)?root:root.Find(path);}
        private static GameObject Resolve(Binding[] bindings,int id,int weaponType)
        {
            if(id==0||bindings==null)return null;
            foreach(var binding in bindings)
                if(binding!=null&&binding.visualPrefab!=null&&RECON.Entities.RECONCosmeticId.Hash(binding.itemId)==id&&
                    (binding.weaponType==0||binding.weaponType==weaponType))return binding.visualPrefab;
            return null;
        }
        private static int Hash(string value)=>string.IsNullOrWhiteSpace(value)?0:Animator.StringToHash(value);
        private static void ResetAttachments(Instance instance)
        {
            if(instance.weapon!=null)Destroy(instance.weapon);
            if(instance.firstPersonWeapon!=null)Destroy(instance.firstPersonWeapon);
            if(instance.firstPersonArms!=null)Destroy(instance.firstPersonArms);
            if(instance.parachute!=null)Destroy(instance.parachute);
            if(instance.opticAttachment!=null)Destroy(instance.opticAttachment);
            if(instance.barrelAttachment!=null)Destroy(instance.barrelAttachment);
            if(instance.magazineAttachment!=null)Destroy(instance.magazineAttachment);
            if(instance.gripAttachment!=null)Destroy(instance.gripAttachment);
            instance.weapon=null;instance.firstPersonWeapon=null;instance.firstPersonArms=null;
            instance.firstPersonArmsAnimator=null;instance.firstPersonWeaponSocket=null;
            instance.appliedFirstPersonProfileType=int.MinValue;instance.parachute=null;
            instance.firstPersonWeaponSignature=string.Empty;instance.firstPersonActive=false;
            instance.firstPersonAnimator=null;instance.hasFirstPersonAnimationState=false;
            instance.hasFirstPersonLocalPosition=false;
            instance.firstPersonAnimator=null;instance.hasFirstPersonAnimationState=false;
            instance.opticAttachment=null;instance.barrelAttachment=null;
            instance.magazineAttachment=null;instance.gripAttachment=null;
            instance.opticId=instance.barrelId=instance.magazineAttachmentId=instance.gripId=int.MinValue;
            instance.weaponSkinId=int.MinValue;instance.weaponType=int.MinValue;
            instance.parachuteId=int.MinValue;instance.parachuteVisible=false;
        }
        private void Remove(Entity player)
        {if(!instances.TryGetValue(player,out var instance))return;if(instance.firstPersonWeapon!=null)Destroy(instance.firstPersonWeapon);if(instance.firstPersonArms!=null)Destroy(instance.firstPersonArms);if(instance.root!=null)Destroy(instance.root);instances.Remove(player);}
        private void OnDestroy()=>ClearAll();
    }
}
