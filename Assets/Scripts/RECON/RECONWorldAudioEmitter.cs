using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Client-scene 3D audio pool for replicated combat events.
    /// Configure weapon arrays using weapon IDs: 1 AR, 2 SMG, 3 shotgun, 4 sniper, 5 pistol.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONWorldAudioEmitter : MonoBehaviour
    {
        [Header("Weapon Audio (index by weapon ID: 1-5)")]
        [SerializeField] private AudioClip[] weaponFireClips = new AudioClip[6];
        [Tooltip("Optional far-field report variants, indexed by weapon ID 1-5.")]
        [SerializeField] private AudioClip[] weaponFireDistantClips = new AudioClip[6];
        [Tooltip("Optional indoor far-field report variants, indexed by weapon ID 1-5.")]
        [SerializeField] private AudioClip[] weaponFireDistantIndoorClips = new AudioClip[6];
        [SerializeField] private AudioClip[] weaponReloadClips = new AudioClip[6];
        [Tooltip("Optional indoor variants; leave an entry empty to use the normal clip.")]
        [SerializeField] private AudioClip[] weaponFireIndoorClips = new AudioClip[6];
        [SerializeField] private AudioClip[] weaponReloadIndoorClips = new AudioClip[6];
        [Tooltip("Optional completion cue played when the replicated reload state ends.")]
        [SerializeField] private AudioClip[] weaponReloadCompleteClips = new AudioClip[6];
        [SerializeField] private AudioClip[] weaponReloadCompleteIndoorClips = new AudioClip[6];
        [Header("Movement Audio")]
        [SerializeField] private AudioClip footstepWalkClip;
        [SerializeField] private AudioClip footstepSprintClip;
        [SerializeField] private AudioClip footstepCrouchClip;
        [SerializeField] private AudioClip jumpClip;
        [SerializeField] private AudioClip landingClip;
        [Tooltip("Optional per-layer footstep overrides. Array index is Unity layer (0-31).")]
        [SerializeField] private AudioClip[] footstepSurfaceOverrides = new AudioClip[32];
        [SerializeField, Min(0.1f)] private float movementAudioMaximumDistance = 32f;

        [Header("World Interaction Audio")]
        [SerializeField] private AudioClip doorOpenClip;
        [SerializeField] private AudioClip doorCloseClip;
        [SerializeField] private AudioClip lootPickupClip;

        [Header("Impact Audio")]
        [SerializeField] private AudioClip playerImpactClip;
        [SerializeField] private AudioClip worldImpactClip;
        [SerializeField] private AudioClip explosionClip;
        [Tooltip("Optional far-field explosion report. Falls back to Explosion Clip when unassigned.")]
        [SerializeField] private AudioClip explosionDistantClip;
        [SerializeField] private GameObject explosionVfxPrefab;
        [SerializeField, Min(0.1f)] private float explosionVfxLifetime = 4f;
        [SerializeField] private AudioClip smokeDeployClip;
        [Header("Supply Drop Presentation")]
        [SerializeField] private AudioClip supplyAircraftFlyoverClip;
        [SerializeField] private GameObject supplyBeaconVfxPrefab;
        [SerializeField, Min(5f)] private float supplyBeaconLifetime = 90f;
        [SerializeField, Min(50f)] private float supplyAircraftAudioDistance = 900f;
        [SerializeField] private AudioClip supplyCrateOpeningClip;
        [SerializeField] private AudioClip supplyCrateOpenedClip;
        [SerializeField] private AudioClip supplyCrateContestedClip;
        [SerializeField] private GameObject supplyCrateOpeningAnimationPrefab;
        [SerializeField] private GameObject supplyCrateRevealVfxPrefab;
        [SerializeField] private GameObject supplyCrateContestedVfxPrefab;
        [SerializeField, Min(0.5f)] private float supplyCrateOpeningEffectLifetime = 7f;
        [SerializeField, Min(0.5f)] private float supplyCrateRevealEffectLifetime = 5f;
        [SerializeField, Min(0.5f)] private float supplyCrateContestedEffectLifetime = 3f;
        [SerializeField] private AudioClip flashbangClip;
        [SerializeField] private GameObject flashbangVfxPrefab;
        [SerializeField] private GameObject smokeCloudVfxPrefab;
        [SerializeField] private AudioClip windowBreakClip;
        [SerializeField] private GameObject windowBreakVfxPrefab;
        [SerializeField] private AudioClip structureBreakClip;
        [SerializeField] private GameObject structureBreakVfxPrefab;
        [Header("Structural Collapse")]
        [SerializeField] private GameObject collapseDustVfxPrefab;
        [SerializeField] private GameObject collapseDebrisVfxPrefab;
        [SerializeField, Min(0.1f)] private float collapseVfxLifetime = 3f;
        [Header("Specialized Structural Breaks")]
        [SerializeField] private AudioClip glassShatterClip;
        [SerializeField] private GameObject glassShatterVfxPrefab;
        [SerializeField] private AudioClip doorHingeBreakClip;
        [SerializeField] private GameObject doorHingeBreakVfxPrefab;
        [SerializeField, Min(0.1f)] private float specializedBreakVfxLifetime = 2.5f;
        [SerializeField] private GameObject[] collapseFragmentPrefabs = new GameObject[0];
        [SerializeField, Range(0, 12)] private int collapseFragmentsPerEvent = 6;
        [SerializeField, Range(1, 96)] private int maximumActiveCollapseFragments = 48;
        [SerializeField, Min(0.1f)] private float fragmentLifetime = 2.5f;
        [SerializeField, Min(0f)] private float fragmentImpulse = 3.5f;
        [SerializeField, Min(0f)] private float fragmentUpwardBias = 1.2f;
        private int activeCollapseFragments;
        [Header("Material Damage Presentation (0 concrete, 1 wood, 2 glass, 3 metal)")]
        [SerializeField] private AudioClip[] materialDamageClips = new AudioClip[4];
        [SerializeField] private GameObject[] damageStageVfxPrefabs = new GameObject[3];
        [SerializeField, Min(0.1f)] private float damageStageVfxLifetime = 1.25f;

        [Header("3D Attenuation")]
        [SerializeField, Min(0f)] private float minimumDistance = 2f;
        [SerializeField, Min(1f)] private float maximumDistance = 55f;
        [Header("Far-field combat audio")]
        [SerializeField, Min(10f)] private float weaponFireFarFieldStart = 48f;
        [SerializeField, Min(60f)] private float weaponFireFarFieldMaximumDistance = 450f;
        [SerializeField, Range(0.05f, 1f)] private float weaponFireFarFieldVolume = 0.42f;
        [SerializeField, Min(20f)] private float explosionFarFieldStart = 65f;
        [SerializeField, Min(100f)] private float explosionFarFieldMaximumDistance = 650f;
        [SerializeField, Range(0.05f, 1f)] private float explosionFarFieldVolume = 0.5f;
        [SerializeField, Range(0f, 1f)] private float volume = 0.85f;
        [SerializeField, Range(4, 64)] private int sourcePoolSize = 32;
        [Header("Indoor / occlusion presentation")]
        [SerializeField] private LayerMask environmentAudioMask = ~0;
        [SerializeField, Min(1f)] private float indoorRoofProbeDistance = 14f;
        [SerializeField, Min(0.1f)] private float indoorRoofProbeStartHeight = 1.4f;
        [SerializeField, Range(200f, 8000f)] private float occludedLowPassCutoff = 1250f;
        [SerializeField, Range(0.1f, 1f)] private float partiallyOccludedVolume = 0.82f;
        [SerializeField, Range(0.1f, 1f)] private float heavilyOccludedVolume = 0.58f;
        [SerializeField, Range(1000f, 8000f)] private float partiallyOccludedLowPassCutoff = 3200f;
        [SerializeField, Min(0.05f)] private float listenerOcclusionSampleOffset = 0.22f;
        [SerializeField] private bool enableAudioOcclusion = true;
        [SerializeField] private AnimationCurve distanceVolumeCurve = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.25f, 0.78f),
            new Keyframe(0.65f, 0.22f), new Keyframe(1f, 0f));

        private AudioSource[] sources;
        private AudioLowPassFilter[] lowPassFilters;
        private AudioSource supplyAircraftAudioSource;
        private int nextSource;
        private static RECONWorldAudioEmitter instance;

        private void Awake()
        {
            if (instance != null && instance != this)
                Debug.LogWarning("Multiple RECONWorldAudioEmitter instances found; the newest instance will be used.", this);
            instance = this;
            BuildPool();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private void BuildPool()
        {
            int count = Mathf.Clamp(sourcePoolSize, 4, 64);
            sources = new AudioSource[count];
            lowPassFilters = new AudioLowPassFilter[count];
            for (int i = 0; i < count; i++)
            {
                var child = new GameObject("RECON 3D Audio " + i);
                child.transform.SetParent(transform, false);
                var source = child.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 1f;
                source.spread = 0f;
                source.panStereo = 0f;
                source.rolloffMode = AudioRolloffMode.Custom;
                source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, distanceVolumeCurve);
                source.minDistance = Mathf.Max(0f, minimumDistance);
                source.maxDistance = Mathf.Max(source.minDistance + 0.1f, maximumDistance);
                source.dopplerLevel = 0f;
                source.volume = volume;
                lowPassFilters[i] = child.AddComponent<AudioLowPassFilter>();
                lowPassFilters[i].enabled = false;
                sources[i] = source;
            }
        }

        public static void PlayWeaponFireAt(int weaponType, Vector3 worldPosition)
        {
            if (instance == null) return;
            bool indoors = instance.IsIndoors(worldPosition);
            Transform listener = Camera.main != null ? Camera.main.transform : null;
            float distance = listener != null ? Vector3.Distance(listener.position, worldPosition) : 0f;

            if (distance >= instance.weaponFireFarFieldStart)
            {
                AudioClip farClip = indoors
                    ? instance.GetWeaponClip(instance.weaponFireDistantIndoorClips, weaponType) ??
                      instance.GetWeaponClip(instance.weaponFireDistantClips, weaponType)
                    : instance.GetWeaponClip(instance.weaponFireDistantClips, weaponType);
                AudioClip fallback = indoors
                    ? instance.GetWeaponClip(instance.weaponFireIndoorClips, weaponType) ??
                      instance.GetWeaponClip(instance.weaponFireClips, weaponType)
                    : instance.GetWeaponClip(instance.weaponFireClips, weaponType);
                instance.PlayAt(farClip != null ? farClip : fallback, worldPosition,
                    instance.weaponFireFarFieldMaximumDistance, instance.weaponFireFarFieldStart,
                    instance.weaponFireFarFieldVolume);
                return;
            }

            AudioClip clip = indoors
                ? instance.GetWeaponClip(instance.weaponFireIndoorClips, weaponType) ??
                  instance.GetWeaponClip(instance.weaponFireClips, weaponType)
                : instance.GetWeaponClip(instance.weaponFireClips, weaponType);
            instance.PlayAt(clip, worldPosition);
        }

        public static void PlayReloadAt(int weaponType, Vector3 worldPosition)
        {
            if (instance == null) return;
            bool indoors = instance.IsIndoors(worldPosition);
            AudioClip clip = indoors
                ? instance.GetWeaponClip(instance.weaponReloadIndoorClips, weaponType) ?? instance.GetWeaponClip(instance.weaponReloadClips, weaponType)
                : instance.GetWeaponClip(instance.weaponReloadClips, weaponType);
            instance.PlayAt(clip, worldPosition);
        }

        public static void PlayReloadCompleteAt(int weaponType, Vector3 worldPosition)
        {
            if (instance == null) return;
            bool indoors = instance.IsIndoors(worldPosition);
            AudioClip clip = indoors
                ? instance.GetWeaponClip(instance.weaponReloadCompleteIndoorClips, weaponType) ??
                  instance.GetWeaponClip(instance.weaponReloadCompleteClips, weaponType)
                : instance.GetWeaponClip(instance.weaponReloadCompleteClips, weaponType);
            instance.PlayAt(clip, worldPosition);
        }

        private bool IsIndoors(Vector3 worldPosition)
        {
            Vector3 start = worldPosition + Vector3.up * Mathf.Max(0.1f, indoorRoofProbeStartHeight);
            Vector3 right = Vector3.right * 0.35f;
            int roofHits = 0;
            if (Physics.Raycast(start, Vector3.up, indoorRoofProbeDistance,
                environmentAudioMask, QueryTriggerInteraction.Ignore)) roofHits++;
            if (Physics.Raycast(start + right, Vector3.up, indoorRoofProbeDistance,
                environmentAudioMask, QueryTriggerInteraction.Ignore)) roofHits++;
            if (Physics.Raycast(start - right, Vector3.up, indoorRoofProbeDistance,
                environmentAudioMask, QueryTriggerInteraction.Ignore)) roofHits++;
            // Require two roof samples so a nearby wall edge or narrow overhang is less likely
            // to classify an otherwise outdoor firing position as indoors.
            return roofHits >= 2;
        }

        public static void PlayMovementStepAt(Vector3 worldPosition, bool sprinting, bool crouching)
        {
            if (instance == null) return;
            AudioClip clip = crouching ? instance.footstepCrouchClip :
                sprinting ? instance.footstepSprintClip : instance.footstepWalkClip;
            if (Physics.Raycast(worldPosition + Vector3.up * 0.35f, Vector3.down, out RaycastHit hit,
                1.2f, instance.environmentAudioMask, QueryTriggerInteraction.Ignore))
            {
                int layer = hit.collider.gameObject.layer;
                if (instance.footstepSurfaceOverrides != null &&
                    layer >= 0 && layer < instance.footstepSurfaceOverrides.Length &&
                    instance.footstepSurfaceOverrides[layer] != null)
                    clip = instance.footstepSurfaceOverrides[layer];
            }
            instance.PlayAt(clip, worldPosition, instance.movementAudioMaximumDistance);
        }

        public static void PlayJumpAt(Vector3 worldPosition)
        {
            if (instance != null) instance.PlayAt(instance.jumpClip, worldPosition, instance.movementAudioMaximumDistance);
        }

        public static void PlayLandingAt(Vector3 worldPosition)
        {
            if (instance != null) instance.PlayAt(instance.landingClip, worldPosition, instance.movementAudioMaximumDistance);
        }

        public static void PlayDoorStateAt(bool opened, Vector3 worldPosition)
        {
            if (instance == null) return;
            instance.PlayAt(opened ? instance.doorOpenClip : instance.doorCloseClip, worldPosition);
        }

        public static void PlayLootPickupAt(Vector3 worldPosition)
        {
            if (instance != null) instance.PlayAt(instance.lootPickupClip, worldPosition);
        }

        public static void PlayImpactAt(int impactKind, Vector3 worldPosition)
        {
            if (instance == null) return;
            AudioClip clip = impactKind == 1 ? instance.playerImpactClip :
                impactKind == 2 ? instance.worldImpactClip : null;
            instance.PlayAt(clip, worldPosition);
        }

        /// <summary>Presentation hook for future server-replicated explosive events.</summary>
        public static void PlayExplosionAt(Vector3 worldPosition)
        {
            if (instance == null) return;
            Transform listener = Camera.main != null ? Camera.main.transform : null;
            float distance = listener != null ? Vector3.Distance(listener.position, worldPosition) : 0f;
            if (distance >= instance.explosionFarFieldStart)
            {
                AudioClip farClip = instance.explosionDistantClip != null
                    ? instance.explosionDistantClip : instance.explosionClip;
                instance.PlayAt(farClip, worldPosition, instance.explosionFarFieldMaximumDistance,
                    instance.explosionFarFieldStart, instance.explosionFarFieldVolume);
            }
            else
            {
                instance.PlayAt(instance.explosionClip, worldPosition);
            }
            if (instance.explosionVfxPrefab != null)
            {
                GameObject effect = Instantiate(instance.explosionVfxPrefab, worldPosition, Quaternion.identity);
                Destroy(effect, Mathf.Max(0.1f, instance.explosionVfxLifetime));
            }
        }

        /// <summary>Plays flashbang presentation at a replicated detonation point.</summary>
        public static void PlayFlashbangAt(Vector3 worldPosition)
        {
            if (instance == null) return;
            instance.PlayAt(instance.flashbangClip, worldPosition);
            if (instance.flashbangVfxPrefab == null) return;
            GameObject effect = Instantiate(instance.flashbangVfxPrefab, worldPosition, Quaternion.identity);
            Destroy(effect, Mathf.Max(0.1f, instance.explosionVfxLifetime));
        }

        /// <summary>Spawns a local smoke cloud visual from the replicated server detonation event.</summary>
        public static void PlaySmokeAt(Vector3 worldPosition, float radius, float duration)
        {
            if (instance == null) return;
            instance.PlayAt(instance.smokeDeployClip, worldPosition);
            if (instance.smokeCloudVfxPrefab == null) return;
            GameObject effect = Instantiate(instance.smokeCloudVfxPrefab, worldPosition, Quaternion.identity);
            float diameter = Mathf.Max(1f, radius * 2f);
            effect.transform.localScale = Vector3.one * diameter;
            Destroy(effect, Mathf.Max(0.5f, duration));
        }

        /// <summary>Plays a distant 3D aircraft flyover cue for a newly observed supply aircraft.</summary>
        public static void PlaySupplyAircraftAt(Vector3 worldPosition)
        {
            if (instance == null || instance.supplyAircraftFlyoverClip == null) return;
            if (instance.supplyAircraftAudioSource != null)
                Destroy(instance.supplyAircraftAudioSource.gameObject);

            var audioObject = new GameObject("RECON Supply Aircraft Audio");
            audioObject.transform.position = worldPosition;
            var source = audioObject.AddComponent<AudioSource>();
            source.clip = instance.supplyAircraftFlyoverClip;
            source.spatialBlend = 1f;
            source.spread = 0f;
            source.panStereo = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 35f;
            source.maxDistance = Mathf.Max(100f, instance.supplyAircraftAudioDistance);
            source.dopplerLevel = 0f;
            source.volume = instance.volume;
            source.Play();
            instance.supplyAircraftAudioSource = source;
            Destroy(audioObject, source.clip.length + 0.25f);
        }

        /// <summary>Moves the active supply-aircraft audio source with its replicated Ghost.</summary>
        public static void UpdateSupplyAircraftAudioAt(Vector3 worldPosition)
        {
            if (instance == null || instance.supplyAircraftAudioSource == null) return;
            instance.supplyAircraftAudioSource.transform.position = worldPosition;
        }

        /// <summary>Plays a local opening cue and optional animated lid overlay when a server Ghost enters opening state.</summary>
        public static void PlaySupplyCrateOpeningAt(Vector3 worldPosition)
        {
            if (instance == null) return;
            instance.PlayAt(instance.supplyCrateOpeningClip, worldPosition);
            instance.SpawnSupplyEffect(instance.supplyCrateOpeningAnimationPrefab, worldPosition,
                instance.supplyCrateOpeningEffectLifetime, "RECON Supply Crate Lid Animation");
        }

        /// <summary>Plays the reward reveal cue and optional reveal burst after server-confirmed opening.</summary>
        public static void PlaySupplyCrateRevealAt(Vector3 worldPosition)
        {
            if (instance == null) return;
            instance.PlayAt(instance.supplyCrateOpenedClip, worldPosition);
            instance.SpawnSupplyEffect(instance.supplyCrateRevealVfxPrefab, worldPosition,
                instance.supplyCrateRevealEffectLifetime, "RECON Supply Crate Reveal");
        }

        /// <summary>Signals a contested opening locally; it never changes the authoritative contest state.</summary>
        public static void PlaySupplyCrateContestedAt(Vector3 worldPosition)
        {
            if (instance == null) return;
            instance.PlayAt(instance.supplyCrateContestedClip, worldPosition);
            instance.SpawnSupplyEffect(instance.supplyCrateContestedVfxPrefab, worldPosition,
                instance.supplyCrateContestedEffectLifetime, "RECON Supply Crate Contested");
        }

        private void SpawnSupplyEffect(GameObject prefab, Vector3 worldPosition, float lifetime, string objectName)
        {
            if (prefab == null) return;
            GameObject effect = Instantiate(prefab, worldPosition, Quaternion.identity);
            effect.name = objectName;
            Destroy(effect, Mathf.Max(0.5f, lifetime));
        }

        /// <summary>Creates a local persistent smoke beacon when a replicated supply crate lands.</summary>
        public static void PlaySupplyBeaconAt(Vector3 worldPosition)
        {
            if (instance == null || instance.supplyBeaconVfxPrefab == null) return;
            GameObject effect = Instantiate(instance.supplyBeaconVfxPrefab, worldPosition, Quaternion.identity);
            Destroy(effect, Mathf.Max(5f, instance.supplyBeaconLifetime));
        }

        /// <summary>Plays replicated break audio/VFX for a destroyed window or structure.</summary>
        public static void PlayDestructionAt(int kind, Vector3 worldPosition)
        {
            if (instance == null) return;
            bool isWindow = kind == 3;
            AudioClip clip = isWindow ? instance.windowBreakClip : instance.structureBreakClip;
            GameObject prefab = isWindow ? instance.windowBreakVfxPrefab : instance.structureBreakVfxPrefab;
            instance.PlayAt(clip, worldPosition);
            if (prefab == null) return;
            GameObject effect = Instantiate(prefab, worldPosition, Quaternion.identity);
            Destroy(effect, Mathf.Max(0.1f, instance.explosionVfxLifetime));
        }

        /// <summary>Plays a sharp glass-shatter cue and optional shard burst for a server-confirmed glass break.</summary>
        public static void PlayGlassShatterAt(Vector3 worldPosition)
        {
            if (instance == null) return;
            instance.PlayAt(instance.glassShatterClip, worldPosition);
            instance.SpawnTimedEffect(instance.glassShatterVfxPrefab, worldPosition,
                instance.specializedBreakVfxLifetime);
        }

        /// <summary>Plays a hinge-failure cue and optional falling-door visual for a server-confirmed door break.</summary>
        public static void PlayDoorHingeBreakAt(Vector3 worldPosition)
        {
            if (instance == null) return;
            instance.PlayAt(instance.doorHingeBreakClip, worldPosition);
            instance.SpawnTimedEffect(instance.doorHingeBreakVfxPrefab, worldPosition,
                instance.specializedBreakVfxLifetime);
        }

        /// <summary>Plays replicated break audio plus optional dust and lightweight debris visuals.</summary>
        public static void PlayStructuralCollapseAt(int kind, Vector3 worldPosition)
        {
            if (instance == null) return;
            PlayDestructionAt(kind, worldPosition);
            instance.SpawnTimedEffect(instance.collapseDustVfxPrefab, worldPosition, instance.collapseVfxLifetime);
            instance.SpawnTimedEffect(instance.collapseDebrisVfxPrefab, worldPosition, instance.collapseVfxLifetime);
            instance.SpawnCollapseFragments(worldPosition);
        }

        private void SpawnCollapseFragments(Vector3 position)
        {
            if (collapseFragmentPrefabs == null || collapseFragmentPrefabs.Length == 0 ||
                collapseFragmentsPerEvent <= 0) return;

            int spawned = 0;
            int requested = Mathf.Min(Mathf.Clamp(collapseFragmentsPerEvent, 0, 12),
                Mathf.Max(0, Mathf.Clamp(maximumActiveCollapseFragments, 1, 96) - activeCollapseFragments));
            for (int i = 0; i < requested; i++)
            {
                GameObject prefab = collapseFragmentPrefabs[Random.Range(0, collapseFragmentPrefabs.Length)];
                if (prefab == null) continue;

                Vector3 offset = Random.insideUnitSphere * 0.22f;
                GameObject fragment = Instantiate(prefab, position + offset,
                    Random.rotationUniform);
                fragment.name = "RECON Visual Debris";
                foreach (Collider fragmentCollider in fragment.GetComponentsInChildren<Collider>(true))
                    fragmentCollider.enabled = false;

                Rigidbody body = fragment.GetComponent<Rigidbody>();
                if (body == null) body = fragment.AddComponent<Rigidbody>();
                body.isKinematic = false;
                body.useGravity = true;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.interpolation = RigidbodyInterpolation.None;
                Vector3 direction = Random.onUnitSphere + Vector3.up * fragmentUpwardBias;
                if (direction.sqrMagnitude < 0.001f) direction = Vector3.up;
                body.AddForce(direction.normalized * fragmentImpulse, ForceMode.Impulse);
                body.AddTorque(Random.insideUnitSphere * fragmentImpulse, ForceMode.Impulse);

                activeCollapseFragments++;
                StartCoroutine(DestroyCollapseFragmentAfter(fragment, fragmentLifetime));
            }
        }

        private System.Collections.IEnumerator DestroyCollapseFragmentAfter(GameObject fragment, float lifetime)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, lifetime));
            if (fragment != null) Destroy(fragment);
            activeCollapseFragments = Mathf.Max(0, activeCollapseFragments - 1);
        }

        private void SpawnTimedEffect(GameObject prefab, Vector3 position, float lifetime)
        {
            if (prefab == null) return;
            GameObject effect = Instantiate(prefab, position, Quaternion.identity);
            Destroy(effect, Mathf.Max(0.1f, lifetime));
        }

        /// <summary>Plays a local material-specific impact and optional crack/deformation stage effect.</summary>
        public static void PlayPropDamageAt(int surfaceMaterial, int damageStage, Vector3 worldPosition)
        {
            if (instance == null) return;
            int material = Mathf.Clamp(surfaceMaterial, 0, 3);
            int stage = Mathf.Clamp(damageStage, 0, 3);
            AudioClip clip = instance.materialDamageClips != null &&
                material < instance.materialDamageClips.Length
                ? instance.materialDamageClips[material] : null;
            instance.PlayAt(clip, worldPosition);
            if (stage <= 0 || instance.damageStageVfxPrefabs == null ||
                stage > instance.damageStageVfxPrefabs.Length) return;
            GameObject prefab = instance.damageStageVfxPrefabs[stage - 1];
            if (prefab == null) return;
            GameObject effect = Instantiate(prefab, worldPosition, Quaternion.identity);
            Destroy(effect, Mathf.Max(0.1f, instance.damageStageVfxLifetime));
        }

        private static AudioClip GetWeaponClip(AudioClip[] clips, int weaponType)
        {
            if (clips == null || weaponType < 1 || weaponType >= clips.Length) return null;
            return clips[weaponType];
        }

        private void PlayAt(AudioClip clip, Vector3 worldPosition, float? maximumRange = null,
            float? minimumRange = null, float volumeScale = 1f)
        {
            if (clip == null || sources == null || sources.Length == 0) return;
            AudioSource selected = null;
            for (int i = 0; i < sources.Length; i++)
            {
                int index = (nextSource + i) % sources.Length;
                if (!sources[index].isPlaying)
                {
                    selected = sources[index];
                    nextSource = (index + 1) % sources.Length;
                    break;
                }
            }

            if (selected == null)
            {
                selected = sources[nextSource];
                nextSource = (nextSource + 1) % sources.Length;
                selected.Stop();
            }

            selected.transform.position = worldPosition;
            selected.minDistance = Mathf.Max(0f, minimumRange ?? minimumDistance);
            selected.maxDistance = Mathf.Max(selected.minDistance + 0.1f, maximumRange ?? maximumDistance);
            selected.volume = volume * Mathf.Clamp01(volumeScale);
            selected.spatialBlend = 1f;
            selected.rolloffMode = AudioRolloffMode.Custom;
            selected.SetCustomCurve(AudioSourceCurveType.CustomRolloff, distanceVolumeCurve);
            var listener = Camera.main;
            int blockedSamples = 0;
            if (enableAudioOcclusion && listener != null)
            {
                Vector3 listenerPosition = listener.transform.position;
                Vector3 right = listener.transform.right * Mathf.Max(0.05f, listenerOcclusionSampleOffset);
                Vector3 soundPosition = worldPosition + Vector3.up * 0.5f;
                if (Physics.Linecast(soundPosition, listenerPosition,
                    environmentAudioMask, QueryTriggerInteraction.Ignore)) blockedSamples++;
                if (Physics.Linecast(soundPosition, listenerPosition + right,
                    environmentAudioMask, QueryTriggerInteraction.Ignore)) blockedSamples++;
                if (Physics.Linecast(soundPosition, listenerPosition - right,
                    environmentAudioMask, QueryTriggerInteraction.Ignore)) blockedSamples++;
            }

            int selectedIndex = System.Array.IndexOf(sources, selected);
            if (selectedIndex >= 0 && lowPassFilters != null &&
                selectedIndex < lowPassFilters.Length && lowPassFilters[selectedIndex] != null)
            {
                AudioLowPassFilter filter = lowPassFilters[selectedIndex];
                filter.enabled = blockedSamples > 0;
                filter.cutoffFrequency = blockedSamples >= 2
                    ? Mathf.Clamp(occludedLowPassCutoff, 200f, 8000f)
                    : Mathf.Clamp(partiallyOccludedLowPassCutoff, 1000f, 8000f);
            }

            float obstructionGain = blockedSamples >= 2 ? heavilyOccludedVolume :
                blockedSamples == 1 ? partiallyOccludedVolume : 1f;
            selected.volume *= obstructionGain;
            selected.PlayOneShot(clip);
        }
    }
}