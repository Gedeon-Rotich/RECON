using UnityEngine;

namespace RECON
{
    public enum RECONWeatherAudioMode { Clear = 0, Windy = 1, Rain = 2, Storm = 3 }

    /// <summary>Scene-level client ambience. Assign authored loop and thunder clips in the Inspector.</summary>
    [DisallowMultipleComponent]
    public sealed class RECONAmbientAudioController : MonoBehaviour
    {
        [SerializeField] private RECONWeatherAudioMode weather = RECONWeatherAudioMode.Clear;
        [Header("Ambient loops")]
        [SerializeField] private AudioClip windLoop;
        [SerializeField] private AudioClip rainLoop;
        [SerializeField] private AudioClip birdsLoop;
        [SerializeField] private AudioClip thunderClip;
        [SerializeField, Range(0f, 1f)] private float windVolume = 0.25f;
        [SerializeField, Range(0f, 1f)] private float rainVolume = 0.55f;
        [SerializeField, Range(0f, 1f)] private float birdsVolume = 0.2f;
        [SerializeField, Min(0f)] private float fadeSpeed = 0.35f;
        [SerializeField, Min(5f)] private float minimumThunderInterval = 24f;
        [SerializeField, Min(5f)] private float maximumThunderInterval = 55f;

        private AudioSource windSource, rainSource, birdsSource;
        private float thunderTimer;

        private void Awake()
        {
            windSource = CreateLoop("RECON Wind Ambience", windLoop);
            rainSource = CreateLoop("RECON Rain Ambience", rainLoop);
            birdsSource = CreateLoop("RECON Wildlife Ambience", birdsLoop);
            thunderTimer = Random.Range(minimumThunderInterval, maximumThunderInterval);
        }

        private AudioSource CreateLoop(string sourceName, AudioClip clip)
        {
            var child = new GameObject(sourceName);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.clip = clip;
            source.volume = 0f;
            if (clip != null) source.Play();
            return source;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            bool windy = weather == RECONWeatherAudioMode.Windy || weather == RECONWeatherAudioMode.Storm;
            bool raining = weather == RECONWeatherAudioMode.Rain || weather == RECONWeatherAudioMode.Storm;
            bool clear = weather == RECONWeatherAudioMode.Clear;
            Fade(windSource, windy ? windVolume : clear ? windVolume * 0.35f : 0f, dt);
            Fade(rainSource, raining ? rainVolume : 0f, dt);
            Fade(birdsSource, clear ? birdsVolume : 0f, dt);

            if (weather == RECONWeatherAudioMode.Storm && thunderClip != null)
            {
                thunderTimer -= dt;
                if (thunderTimer <= 0f)
                {
                    Vector3 listener = Camera.main != null ? Camera.main.transform.position : transform.position;
                    Vector3 offset = Random.insideUnitSphere * 90f;
                    offset.y = Mathf.Abs(offset.y) * 0.25f + 18f;
                    AudioSource.PlayClipAtPoint(thunderClip, listener + offset, 0.8f);
                    thunderTimer = Random.Range(minimumThunderInterval, Mathf.Max(minimumThunderInterval, maximumThunderInterval));
                }
            }
        }

        private void Fade(AudioSource source, float target, float dt)
        {
            if (source == null) return;
            source.volume = Mathf.MoveTowards(source.volume, target, fadeSpeed * dt);
        }

        public void SetWeather(RECONWeatherAudioMode mode) => weather = mode;
    }

    /// <summary>Attach to a scene object to create a spatial wildlife, machinery or location ambience zone.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class RECONAmbientAudioZone : MonoBehaviour
    {
        [SerializeField] private AudioClip ambientLoop;
        [SerializeField, Min(1f)] private float audibleRadius = 38f;
        [SerializeField, Range(0f, 1f)] private float zoneVolume = 0.45f;
        [SerializeField, Min(0f)] private float fadeSpeed = 0.8f;
        [SerializeField] private bool startEnabled = true;
        private AudioSource source;
        private Transform listener;

        private void Awake()
        {
            source = GetComponent<AudioSource>();
            source.clip = ambientLoop;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = Mathf.Max(1f, audibleRadius);
            source.volume = 0f;
            if (startEnabled && ambientLoop != null) source.Play();
        }

        private void Update()
        {
            if (listener == null && Camera.main != null) listener = Camera.main.transform;
            float target = 0f;
            if (startEnabled && listener != null && ambientLoop != null)
            {
                float distance = Vector3.Distance(listener.position, transform.position);
                target = distance < audibleRadius ? zoneVolume * (1f - Mathf.Clamp01(distance / audibleRadius)) : 0f;
            }
            source.volume = Mathf.MoveTowards(source.volume, target, fadeSpeed * Time.deltaTime);
        }

        public void SetZoneEnabled(bool enabled)
        {
            startEnabled = enabled;
            if (enabled && ambientLoop != null && !source.isPlaying) source.Play();
        }
    }
}