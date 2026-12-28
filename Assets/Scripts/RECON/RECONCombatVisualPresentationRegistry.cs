using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

namespace RECON
{
    /// Client-only rendering/audio hooks. All event inputs originate from replicated server state.
    public sealed class RECONCombatVisualPresentationRegistry : MonoBehaviour
    {
        [Serializable] public sealed class ViewmodelBinding
        {
            [Range(1,5)] public int weaponType=1;
            public GameObject prefab;
        }

        private sealed class PlayerView
        {
            public GameObject firstPersonWeapon;
            public Animator firstPersonAnimator;
            public int weaponType=int.MinValue;
            public int cosmeticId=int.MinValue;
            public bool firstPerson;
            public bool wasReloading;
        }

        [Header("Scene references")]
        [SerializeField] private RECONCosmeticGhostPresentationRegistry cosmeticRegistry;
        [SerializeField] private CameraPerspectiveController perspectiveController;
        [SerializeField] private Transform firstPersonWeaponSocket;
        [SerializeField] private ViewmodelBinding[] firstPersonWeaponBindings=Array.Empty<ViewmodelBinding>();

        [Header("Weapon attachment paths")]
        [SerializeField] private string thirdPersonMuzzleSocketPath="MuzzleSocket";
        [SerializeField] private string thirdPersonShellSocketPath="ShellSocket";
        [SerializeField] private string firstPersonMuzzleSocketPath="MuzzleSocket";
        [SerializeField] private string firstPersonShellSocketPath="ShellSocket";

        [Header("Visual effects (optional, presentation only)")]
        [SerializeField] private GameObject muzzleFlashPrefab;
        [SerializeField] private GameObject shellEjectionPrefab;
        [SerializeField] private GameObject fleshImpactPrefab;
        [SerializeField] private GameObject worldImpactPrefab;
        [SerializeField, Min(0.05f)] private float effectLifetime=1.5f;

        [Header("Animator triggers (blank disables)")]
        [SerializeField] private string fireTrigger="Fire";
        [SerializeField] private string reloadTrigger="Reload";
        [SerializeField] private string reloadBool="Reloading";
        [SerializeField] private string hitReactionTrigger="Hit";
        [SerializeField] private string armorBreakTrigger="ArmorBreak";

        [Header("Optional positional audio")]
        [SerializeField] private AudioClip shotClip;
        [SerializeField] private AudioClip impactClip;
        [SerializeField, Range(0f,1f)] private float shotVolume=0.65f;
        [SerializeField, Range(0f,1f)] private float impactVolume=0.8f;

        private readonly Dictionary<Entity,PlayerView> players=new Dictionary<Entity,PlayerView>();

        private void Awake()
        {
            if(cosmeticRegistry==null)cosmeticRegistry=FindFirstObjectByType<RECONCosmeticGhostPresentationRegistry>();
            if(perspectiveController==null&&Camera.main!=null)
                perspectiveController=Camera.main.GetComponent<CameraPerspectiveController>();
        }

        public void SynchronizePlayer(Entity entity,bool isLocal,int weaponType,int weaponSkinId)
        {
            if(cosmeticRegistry==null)cosmeticRegistry=FindFirstObjectByType<RECONCosmeticGhostPresentationRegistry>();
            if(!players.TryGetValue(entity,out var view))
            {
                view=new PlayerView();
                players.Add(entity,view);
            }

            bool firstPerson=isLocal&&perspectiveController!=null&&
                perspectiveController.CurrentView==CameraPerspectiveController.ViewMode.FirstPerson;
            if(cosmeticRegistry!=null)cosmeticRegistry.SetPlayerVisualVisible(entity,!firstPerson);

            if(!isLocal||firstPersonWeaponSocket==null||!firstPerson||weaponType<=0)
            {
                if(view.firstPersonWeapon!=null)view.firstPersonWeapon.SetActive(false);
                view.firstPerson=false;
                return;
            }

            if(view.firstPersonWeapon==null||view.weaponType!=weaponType||view.cosmeticId!=weaponSkinId)
            {
                if(view.firstPersonWeapon!=null)Destroy(view.firstPersonWeapon);
                GameObject prefab=ResolveViewmodel(weaponType) ??
                    (cosmeticRegistry!=null?cosmeticRegistry.ResolveWeaponPrefab(weaponSkinId,weaponType):null);
                view.firstPersonWeapon=prefab!=null?Instantiate(prefab,firstPersonWeaponSocket,false):null;
                view.firstPersonAnimator=view.firstPersonWeapon!=null
                    ?view.firstPersonWeapon.GetComponentInChildren<Animator>(true):null;
                view.weaponType=weaponType;
                view.cosmeticId=weaponSkinId;
            }
            if(view.firstPersonWeapon!=null)view.firstPersonWeapon.SetActive(true);
            view.firstPerson=true;
        }

        public void ProcessReload(Entity entity,bool isReloading)
        {
            if(!players.TryGetValue(entity,out var view))return;
            if(view.wasReloading!=isReloading)
            {
                if(isReloading)
                {
                    TriggerFirstPerson(view,reloadTrigger);
                    if(cosmeticRegistry!=null)cosmeticRegistry.TriggerAnimator(entity,reloadTrigger);
                }
                view.wasReloading=isReloading;
            }
            if(!string.IsNullOrWhiteSpace(reloadBool))
            {
                if(view.firstPersonAnimator!=null)view.firstPersonAnimator.SetBool(Animator.StringToHash(reloadBool),isReloading);
                if(cosmeticRegistry!=null)cosmeticRegistry.SetAnimatorBool(entity,reloadBool,isReloading);
            }
        }

        public void ProcessShot(Entity entity,bool isLocal)
        {
            if(!players.TryGetValue(entity,out var view))return;
            TriggerFirstPerson(view,fireTrigger);
            if(cosmeticRegistry!=null)cosmeticRegistry.TriggerAnimator(entity,fireTrigger);

            Transform weaponRoot=null;
            if(isLocal&&view.firstPerson&&view.firstPersonWeapon!=null)
                weaponRoot=view.firstPersonWeapon.transform;
            else if(cosmeticRegistry!=null)
                weaponRoot=cosmeticRegistry.GetWeaponVisualRoot(entity);

            SpawnAttached(muzzleFlashPrefab,weaponRoot,
                isLocal&&view.firstPerson?firstPersonMuzzleSocketPath:thirdPersonMuzzleSocketPath);
            SpawnAttached(shellEjectionPrefab,weaponRoot,
                isLocal&&view.firstPerson?firstPersonShellSocketPath:thirdPersonShellSocketPath);

            if(shotClip!=null)
            {
                Vector3 position=weaponRoot!=null?weaponRoot.position:transform.position;
                AudioSource.PlayClipAtPoint(shotClip,position,shotVolume);
            }
        }

        public void ProcessImpact(int impactKind,Unity.Mathematics.float3 position)
        {
            Vector3 point=new Vector3(position.x,position.y,position.z);
            GameObject prefab=impactKind==1?fleshImpactPrefab:worldImpactPrefab;
            SpawnAt(prefab,point,Quaternion.identity);
            if(impactClip!=null)AudioSource.PlayClipAtPoint(impactClip,point,impactVolume);
        }

        public void ProcessDamage(Entity entity,bool armorBroken)
        {
            if(cosmeticRegistry!=null)
            {
                cosmeticRegistry.TriggerAnimator(entity,hitReactionTrigger);
                if(armorBroken)cosmeticRegistry.TriggerAnimator(entity,armorBreakTrigger);
            }
            if(players.TryGetValue(entity,out var view)&&view.firstPersonAnimator!=null)
                TriggerFirstPerson(view,hitReactionTrigger);
        }

        public void RemoveMissing(HashSet<Entity> livePlayers)
        {
            var stale=new List<Entity>();
            foreach(var pair in players)if(!livePlayers.Contains(pair.Key))stale.Add(pair.Key);
            foreach(var entity in stale)Remove(entity);
        }

        public void ClearAll()
        {
            foreach(var pair in players)if(pair.Value.firstPersonWeapon!=null)Destroy(pair.Value.firstPersonWeapon);
            players.Clear();
        }

        private GameObject ResolveViewmodel(int weaponType)
        {
            if(firstPersonWeaponBindings==null)return null;
            foreach(var binding in firstPersonWeaponBindings)
                if(binding!=null&&binding.weaponType==weaponType&&binding.prefab!=null)return binding.prefab;
            return null;
        }

        private static void TriggerFirstPerson(PlayerView view,string trigger)
        {
            if(view.firstPersonAnimator!=null&&!string.IsNullOrWhiteSpace(trigger))
                view.firstPersonAnimator.SetTrigger(Animator.StringToHash(trigger));
        }

        private void SpawnAttached(GameObject prefab,Transform weaponRoot,string socketPath)
        {
            if(prefab==null||weaponRoot==null)return;
            Transform socket=string.IsNullOrWhiteSpace(socketPath)?weaponRoot:weaponRoot.Find(socketPath);
            if(socket==null)socket=weaponRoot;
            var instance=Instantiate(prefab,socket,false);
            Destroy(instance,effectLifetime);
        }

        private void SpawnAt(GameObject prefab,Vector3 position,Quaternion rotation)
        {
            if(prefab==null)return;
            var instance=Instantiate(prefab,position,rotation);
            Destroy(instance,effectLifetime);
        }

        private void Remove(Entity entity)
        {
            if(!players.TryGetValue(entity,out var view))return;
            if(view.firstPersonWeapon!=null)Destroy(view.firstPersonWeapon);
            players.Remove(entity);
        }

        private void OnDestroy()=>ClearAll();
    }
}
