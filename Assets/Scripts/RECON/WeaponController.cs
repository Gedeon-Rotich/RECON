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
        [SerializeField] private float damage = 25f;
        [SerializeField] private float weaponRange = 200f;

        [Header("Fire Settings")]
        [SerializeField] private float fireRate = 8f;
        [SerializeField] private int magazineSize = 30;
        [SerializeField] private int reserveAmmo = 120;

        [Header("Reload")]
        [SerializeField] private float reloadTime = 2f;

        [Header("References")]
        [SerializeField] private Camera playerCamera;
        [SerializeField] private ParticleSystem muzzleFlash;
        [SerializeField] private AudioSource fireSound;
        [SerializeField] private AudioSource reloadSound;

        [Header("Aiming")]
        [SerializeField] private float normalFOV = 65f;
        [SerializeField] private float aimFOV = 45f;
        [SerializeField] private float aimSpeed = 12f;

        private int currentAmmo;
        private float nextFireTime;
        private bool isReloading;
        private bool isAiming;

        public int CurrentAmmo => currentAmmo;
        public int ReserveAmmo => reserveAmmo;
        public bool IsReloading => isReloading;

        public event Action<int, int> OnAmmoChanged;

        private void Awake()
        {
            // Keep Inspector values safe for runtime calculations.
            fireRate = Mathf.Max(0.01f, fireRate);
            magazineSize = Mathf.Max(1, magazineSize);
            reserveAmmo = Mathf.Max(0, reserveAmmo);
            reloadTime = Mathf.Max(0f, reloadTime);
            weaponRange = Mathf.Max(0f, weaponRange);
            damage = Mathf.Max(0f, damage);

            currentAmmo = magazineSize;

            if (playerCamera == null)
                playerCamera = Camera.main;

            OnAmmoChanged?.Invoke(currentAmmo, reserveAmmo);
        }

        private void Update()
        {
            // Desktop keyboard/mouse and mobile touch controls share the
            // same public gameplay methods.
            if (Input.GetKeyDown(KeyCode.R) || MobileInput.ReloadPressed)
                Reload();

            bool aiming =
                Input.GetMouseButton(1) || MobileInput.AimHeld;

            SetAiming(aiming);

            bool firing =
                Input.GetButton("Fire1") || MobileInput.FireHeld;

            if (firing)
                Fire();

            UpdateAiming();
        }

        private void Fire()
        {
            if (isReloading || currentAmmo <= 0)
                return;

            if (Time.time < nextFireTime)
                return;

            if (playerCamera == null)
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

            // Prototype-only local hit detection. In multiplayer this result
            // must be replaced by a server-validated weapon/fire request;
            // clients must never authoritatively apply player damage.
            if (Physics.Raycast(ray, out RaycastHit hit, weaponRange))
            {
                PlayerHealth target =
                    hit.collider.GetComponentInParent<PlayerHealth>();

                if (target != null &&
                    target.transform.root != transform.root)
                {
                    target.TakeDamage(damage);
                }
            }

            OnAmmoChanged?.Invoke(currentAmmo, reserveAmmo);

            if (currentAmmo == 0 && reserveAmmo > 0)
                Reload();
        }

        public void Reload()
        {
            if (isReloading ||
                currentAmmo >= magazineSize ||
                reserveAmmo <= 0)
                return;

            StartCoroutine(ReloadRoutine());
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

            OnAmmoChanged?.Invoke(currentAmmo, reserveAmmo);
        }

        private void OnDisable()
        {
            // A weapon can be disabled when the player switches slots.
            // Do not leave it permanently marked as reloading.
            StopAllCoroutines();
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

            playerCamera.fieldOfView = Mathf.Lerp(
                playerCamera.fieldOfView,
                targetFOV,
                Mathf.Max(0f, aimSpeed) * Time.deltaTime
            );
        }

        public void AddAmmo(int amount)
        {
            if (amount <= 0)
                return;

            reserveAmmo += amount;
            OnAmmoChanged?.Invoke(currentAmmo, reserveAmmo);
        }
    }
}