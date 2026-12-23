
using UnityEngine;
using System;

namespace RECON
{
    public class PlayerHealth : MonoBehaviour
    {
        [Header("Health Settings")]
        [SerializeField] private float maxHealth = 200f;
        [SerializeField] private float maxArmor = 100f;

        [Header("Elimination Settings")]
        [SerializeField] private bool disableMovementOnElimination = true;

        private float currentHealth;
        private float currentArmor;
        private bool isEliminated;

        private PlayerMotor playerMotor;

        public float CurrentHealth => currentHealth;
        public float CurrentArmor => currentArmor;
        public float MaxHealth => maxHealth;
        public float MaxArmor => maxArmor;
        public bool IsEliminated => isEliminated;

        public event Action<float, float> OnHealthChanged;
        public event Action OnPlayerEliminated;

        private void Awake()
        {
            maxHealth = Mathf.Max(1f, maxHealth);
            maxArmor = Mathf.Max(0f, maxArmor);

            playerMotor = GetComponent<PlayerMotor>();

            currentHealth = maxHealth;
            currentArmor = 0f;
            isEliminated = false;

            OnHealthChanged?.Invoke(currentHealth, currentArmor);
        }

        public void TakeDamage(float damage)
        {
            if (isEliminated || damage <= 0f)
                return;

            float remainingDamage = damage;

            // Armor absorbs damage before health.
            if (currentArmor > 0f)
            {
                float absorbedDamage = Mathf.Min(currentArmor, remainingDamage);

                currentArmor -= absorbedDamage;
                remainingDamage -= absorbedDamage;
            }

            // Apply remaining damage to health.
            currentHealth = Mathf.Max(0f, currentHealth - remainingDamage);

            OnHealthChanged?.Invoke(currentHealth, currentArmor);

            if (currentHealth <= 0f)
            {
                EliminatePlayer();
            }
        }

        public void AddHealth(float amount)
        {
            if (isEliminated || amount <= 0f)
                return;

            currentHealth = Mathf.Min(maxHealth, currentHealth + amount);

            OnHealthChanged?.Invoke(currentHealth, currentArmor);
        }

        public void AddArmor(float amount)
        {
            if (isEliminated || amount <= 0f)
                return;

            currentArmor = Mathf.Min(maxArmor, currentArmor + amount);

            OnHealthChanged?.Invoke(currentHealth, currentArmor);
        }

        private void EliminatePlayer()
        {
            if (isEliminated)
                return;

            isEliminated = true;

            if (disableMovementOnElimination && playerMotor != null)
            {
                playerMotor.enabled = false;
            }

            OnPlayerEliminated?.Invoke();

            Debug.Log($"{gameObject.name} has been eliminated!");
        }

        public void Respawn()
        {
            currentHealth = maxHealth;
            currentArmor = 0f;
            isEliminated = false;

            if (playerMotor != null)
            {
                playerMotor.enabled = true;
            }

            OnHealthChanged?.Invoke(currentHealth, currentArmor);

            Debug.Log($"{gameObject.name} has respawned!");
        }
    }
}
