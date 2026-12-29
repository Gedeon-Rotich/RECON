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
        [SerializeField] private AudioClip tyreScrubLoopClip;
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
        [Header("Tyre Scrub")]
        [SerializeField, Min(0f)] private float minimumSkidSpeed = 5f;
        [SerializeField, Min(0.1f)] private float lateralSlipForFullVolume = 7f;
        [SerializeField, Range(0f, 1f)] private float maximumTyreScrubVolume = 0.65f;
        [Header("3D Audio")]
        [SerializeField, Min(0f)] private float minimumDistance = 4f;
        [SerializeField, Min(1f)] private float maximumDistance = 180f;
        [SerializeField, Range(0.1f, 20f)] private float responseSharpness = 7f;

        private AudioSource engineSource;
        private AudioSource tyreSource;
        private Vector3 previousPosition;
        private Vector3 estimatedVelocity;
        private float smoothedSpeed;
        private float smoothedAcceleration;

        private void Awake()
        {
            if (vehicleBody == null)
                vehicleBody = GetComponent<Rigidbody>();

            engineSource = CreateLoopSource("RECON Vehicle Engine", engineLoopClip);
            tyreSource = CreateLoopSource("RECON Vehicle Tyre Scrub", tyreScrubLoopClip);
        }

        private void OnEnable()
        {
            previousPosition = transform.position;
            estimatedVelocity = Vector3.zero;
            smoothedSpeed = 0f;
            smoothedAcceleration = 0f;
        }

        private void OnDisable()
        {
            if (engineSource != null) engineSource.Stop();
            if (tyreSource != null) tyreSource.Stop();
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

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f) return;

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
            UpdateTyreAudio(velocity);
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