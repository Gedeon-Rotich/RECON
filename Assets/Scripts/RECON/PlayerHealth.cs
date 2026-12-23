
using UnityEngine;
using System;

namespace RECON
{
    public class PlayerHealth : MonoBehaviour
    {
        [Header("Health Settings")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float maxArmor = 100f;

        private float currentHealth;
        private float currentArmor;
        private bool isEliminated;

        public float CurrentHealth => currentHealth;
        public float CurrentArmor => currentArmor;
        public bool IsEliminated => isEliminated;

        public event Action<float, float> OnHealthChanged;
        public event Action OnPlayerEliminated;

        private void Awake()
        {
            currentHealth = maxHealth;
            currentArmor = 0f;
        }

        public void TakeDamage(float damage)
        {
            if (isEliminated || damage <= 0f)
                return;

            float remainingDamage = damage;

            // Armor absorbs damage first.
            float armorDamage = Mathf.Min(
                currentArmor, remainingDamage
            );

            currentArmor -= armorDamage;
            remainingDamage -= armorDamage;

            // Remaining damage affects health.
            currentHealth = Mathf.Max(
                0f, currentHealth - remainingDamage
            );

            OnHealthChanged?.Invoke(
                currentHealth, currentArmor
            );

            if (currentHealth <= 0f)
                EliminatePlayer();
        }

        public void AddHealth(float amount)
        {
            if (isEliminated || amount <= 0f)
                return;

            currentHealth = Mathf.Min(
                maxHealth, currentHealth + amount
            );

            OnHealthChanged?.Invoke(
                currentHealth, currentArmor
            );
        }

        public void AddArmor(float amount)
        {
            if (isEliminated || amount <= 0f)
                return;

            currentArmor = Mathf.Min(
                maxArmor, currentArmor + amount
            );

            OnHealthChanged?.Invoke(
                currentHealth, currentArmor
            );
        }

        private void EliminatePlayer()
        {
            if (isEliminated) return;

            isEliminated = true;

            OnPlayerEliminated?.Invoke();

            Debug.Log(
                gameObject.name + " has been eliminated!"
            );
        }

        public void Respawn()
        {
            currentHealth = maxHealth;
            currentArmor = 0f;
            isEliminated = false;

            OnHealthChanged?.Invoke(
                currentHealth, currentArmor
            );
        }
    }
}
