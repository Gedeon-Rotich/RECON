using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Client-side spatial audio emitter for a player character. Attach to the
    /// character visual root and assign clips in the prefab/Inspector.
    /// Animation Events or presentation bridges call the public Play methods.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class RECONAudioPresentation : MonoBehaviour
    {
        [Header("Clips")]
        [SerializeField] private AudioClip[] footstepClips;
        [SerializeField] private AudioClip weaponFireClip;
        [SerializeField] private AudioClip reloadClip;
        [SerializeField] private AudioClip healStartClip;
        [SerializeField] private AudioClip healCompleteClip;
        [SerializeField] private AudioClip healCancelClip;

        [Header("3D Audio")]
        [SerializeField, Range(0f, 1f)] private float spatialBlend = 1f;
        [SerializeField, Min(0f)] private float minimumDistance = 1.5f;
        [SerializeField, Min(0.1f)] private float maximumDistance = 32f;
        [SerializeField, Range(0f, 1f)] private float volume = 1f;
        [SerializeField] private bool randomizeFootstepPitch = true;
        [SerializeField, Range(0.5f, 1.5f)] private float minimumFootstepPitch = 0.92f;
        [SerializeField, Range(0.5f, 1.5f)] private float maximumFootstepPitch = 1.08f;

        private AudioSource source;

        private void Awake()
        {
            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = spatialBlend;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minimumDistance;
            source.maxDistance = Mathf.Max(minimumDistance + 0.1f, maximumDistance);
            source.volume = volume;
        }

        public void PlayFootstep()
        {
            if (footstepClips == null || footstepClips.Length == 0) return;
            int index = Random.Range(0, footstepClips.Length);
            AudioClip clip = footstepClips[index];
            if (clip == null) return;
            source.pitch = randomizeFootstepPitch ? Random.Range(minimumFootstepPitch, maximumFootstepPitch) : 1f;
            source.PlayOneShot(clip);
            source.pitch = 1f;
        }

        public void PlayWeaponFire() => Play(weaponFireClip);
        public void PlayReload() => Play(reloadClip);
        public void PlayHealStart() => Play(healStartClip);
        public void PlayHealComplete() => Play(healCompleteClip);
        public void PlayHealCancel() => Play(healCancelClip);

        private void Play(AudioClip clip)
        {
            if (clip == null) return;
            source.pitch = 1f;
            source.PlayOneShot(clip);
        }
    }
}