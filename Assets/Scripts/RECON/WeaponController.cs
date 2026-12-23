using UnityEngine;
using System;
using System.Collections;

namespace RECON
{
    public class WeaponController : MonoBehaviour
    {
        [Header("Weapon Identity")]
        [SerializeField] private string weaponName = "RECON AR-01";

        [Header("Damage")]
        [Min(0f)] [SerializeField] private float damage = 25f;
        [Min(0f)] [SerializeField] private float weaponRange = 200f;

        [Header("Fire Settings")]
        [Min(0.01f)] [SerializeField] private float fireRate = 8f;
        [Min(1)] [SerializeField] private int magazineSize = 30;
        [Min(0)] [SerializeField] private int reserveAmmo = 120;

        [Header("Reload")]
        [Min(0f)] [SerializeField] private float reloadTime = 2f;

        [Header("References")]
        [SerializeField] private Camera playerCamera;
        [SerializeField] private ParticleSystem muzzleFlash;
        [SerializeField] private AudioSource fireSound;
        [SerializeField] private AudioSource reloadSound;

        [Header("Aiming")]
        [Range(1f, 179f)] [SerializeField] private float normalFOV = 65f;
        [Range(1f, 179f)] [SerializeField] private float aimFOV = 45f;
        [Min(0f)] [SerializeField] private float aimSpeed = 12f;

        private int currentAmmo;
        private float nextFireTime;
        private bool isReloading;
        private bool isAiming;
        private Coroutine reloadCoroutine;

        public int CurrentAmmo => currentAmmo;
        public int ReserveAmmo => reserveAmmo;
        public bool IsReloading => isReloading;
        public string WeaponName => weaponName;

        public event Action<int, int> OnAmmoChanged;

        private void Awake()
        {
            ValidateSettings();
            currentAmmo = magazineSize;

            if (playerCamera == null)
                playerCamera = Camera.main;

            OnAmmoChanged?.Invoke(currentAmmo, reserveAmmo);
        }

        private void OnValidate()
        {
            ValidateSettings();
        }

        private void ValidateSettings()
        {
            fireRate = Mathf.Max(0.01f, fireRate);
            magazineSize = Mathf.Max(1, magazineSize);
            reserveAmmo = Mathf.Max(0, reserveAmmo);
            reloadTime = Mathf.Max(0f, reloadTime);
            weaponRange = Mathf.Max(0f, weaponRange);
            damage = Mathf.Max(0f, damage);
            aimSpeed = Mathf.Max(0f, aimSpeed);
            normalFOV = Mathf.Clamp(normalFOV, 1f, 179f);
            aimFOV = Mathf.Clamp(aimFOV, 1f, 179f);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.R) || MobileInput.ReloadPressed)
                Reload();

            SetAiming(Input.GetMouseButton(1) || MobileInput.AimHeld);

            if (Input.GetButton("Fire1") || MobileInput.FireHeld)
                Fire();

            UpdateAiming();
        }

        private void Fire()
        {
            if (isReloading || currentAmmo <= 0 ||
                Time.time < nextFireTime || playerCamera == null)
                return;

            nextFireTime = Time.time + 1f / fireRate;
            currentAmmo--;

            if (muzzleFlash != null)
                muzzleFlash.Play();

            if (fireSound != null)
                fireSound.Play();

            Ray ray = new Ray(
                playerCamera.transform.position,
                playerCamera.transform.forward
            );

            // Prototype-only local hit detection. Multiplayer damage must be
            // validated and applied by the authoritative server.
            if (Physics.Raycast(
                ray,
                out RaycastHit hit,
                weaponRange,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore))
            {
                PlayerHealth target =
                    hit.collider.GetComponentInParent<PlayerHealth>();

                if (target != null && target.transform.root != transform.root)
                    target.TakeDamage(damage, transform.root.gameObject);
            }

            OnAmmoChanged?.Invoke(currentAmmo, reserveAmmo);

            if (currentAmmo == 0 && reserveAmmo > 0)
                Reload();
        }

        public void Reload()
        {
            if (!isActiveAndEnabled || isReloading ||
                currentAmmo >= magazineSize || reserveAmmo <= 0)
                return;

            reloadCoroutine = StartCoroutine(ReloadRoutine());
        }

        private IEnumerator ReloadRoutine()
        {
            isReloading = true;
            MobileInput.SetFireHeld(false);

            if (reloadSound != null)
                reloadSound.Play();

            yield return new WaitForSeconds(reloadTime);

            int needed = magazineSize - currentAmmo;
            int available = Mathf.Min(needed, reserveAmmo);

            currentAmmo += available;
            reserveAmmo -= available;
            isReloading = false;
            reloadCoroutine = null;

            OnAmmoChanged?.Invoke(currentAmmo, reserveAmmo);
        }

        private void OnDisable()
        {
            if (reloadCoroutine != null)
            {
                StopCoroutine(reloadCoroutine);
                reloadCoroutine = null;
            }

            if (reloadSound != null)
                reloadSound.Stop();

            isReloading = false;
            isAiming = false;
        }

        public void SetAiming(bool aiming)
        {
            isAiming = aiming;
        }

        private void UpdateAiming()
        {
            if (playerCamera == null)
                return;

            float targetFOV = isAiming ? aimFOV : normalFOV;
            float blend = 1f - Mathf.Exp(-aimSpeed * Time.deltaTime);

            playerCamera.fieldOfView = Mathf.Lerp(
                playerCamera.fieldOfView,
                targetFOV,
                blend
            );
        }

        public void AddAmmo(int amount)
        {
            if (amount <= 0)
                return;

            // Prevent integer overflow from malformed or excessive pickups.
            reserveAmmo = (int)Math.Min(
                int.MaxValue,
                (long)reserveAmmo + amount
            );

            OnAmmoChanged?.Invoke(currentAmmo, reserveAmmo);
        }
    }
}