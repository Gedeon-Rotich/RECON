using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Client-scene audio pool for spatial weapon events emitted by replicated player Ghosts.
    /// No AudioSource or AudioClip state is synchronized over the network.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RECONWorldAudioEmitter : MonoBehaviour
    {
        [Header("Weapon Audio")]
        [SerializeField] private AudioClip weaponFireClip;
        [SerializeField] private AudioClip reloadClip;

        [Header("3D Attenuation")]
        [SerializeField, Min(0f)] private float minimumDistance = 2f;
        [SerializeField, Min(1f)] private float maximumDistance = 55f;
        [SerializeField, Range(0f, 1f)] private float volume = 0.85f;
        [SerializeField, Range(4, 48)] private int sourcePoolSize = 24;

        private AudioSource[] sources;
        private int nextSource;
        private static RECONWorldAudioEmitter instance;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogWarning("Multiple RECONWorldAudioEmitter instances found; the newest instance will be used.", this);
            }
            instance = this;
            BuildPool();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private void BuildPool()
        {
            int count = Mathf.Clamp(sourcePoolSize, 4, 48);
            sources = new AudioSource[count];
            for (int i = 0; i < count; i++)
            {
                var child = new GameObject("RECON 3D Audio " + i);
                child.transform.SetParent(transform, false);
                var source = child.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 1f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = Mathf.Max(0f, minimumDistance);
                source.maxDistance = Mathf.Max(source.minDistance + 0.1f, maximumDistance);
                source.dopplerLevel = 0f;
                source.volume = volume;
                sources[i] = source;
            }
        }

        public static void PlayWeaponFireAt(Vector3 worldPosition)
        {
            if (instance != null) instance.PlayAt(instance.weaponFireClip, worldPosition);
        }

        public static void PlayReloadAt(Vector3 worldPosition)
        {
            if (instance != null) instance.PlayAt(instance.reloadClip, worldPosition);
        }

        private void PlayAt(AudioClip clip, Vector3 worldPosition)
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
            selected.volume = volume;
            selected.PlayOneShot(clip);
        }
    }
}