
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

        private Behaviour[] movementComponents;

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

            currentHealth = maxHealth;
            currentArmor = 0f;

            CacheMovementComponents();
        }

        private void CacheMovementComponents()
        {
            movementComponents = new Behaviour[]
            {
                GetComponent<PlayerMotor>()
            };
        }

        public void TakeDamage(float damage)
        {
            if (isEliminated || damage <= 0f)
                return;

            float remainingDamage = damage;

            float armorDamage = Mathf.Min(
                currentArmor,
                remainingDamage
            );

            currentArmor -= armorDamage;
            remainingDamage -= armorDamage;

            currentHealth = Mathf.Max(
                0f,
                currentHealth - remainingDamage
            );

            OnHealthChanged?.Invoke(
                currentHealth,
                currentArmor
            );

            if (currentHealth <= 0f)
                EliminatePlayer();
        }

        public void AddHealth(float amount)
        {
            if (isEliminated || amount <= 0f)
                return;

            currentHealth = Mathf.Min(
                maxHealth,
                currentHealth + amount
            );

            OnHealthChanged?.Invoke(
                currentHealth,
                currentArmor
            );
        }

        public void AddArmor(float amount)
        {
            if (isEliminated || amount <= 0f)
                return;

            currentArmor = Mathf.Min(
                maxArmor,
                currentArmor + amount
            );

            OnHealthChanged?.Invoke(
                currentHealth,
                currentArmor
            );
        }

        private void EliminatePlayer()
        {
            if (isEliminated)
                return;

            isEliminated = true;

            if (disableMovementOnElimination)
            {
                foreach (Behaviour component in movementComponents)
                {
                    if (component != null)
                        component.enabled = false;
                }
            }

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

            if (movementComponents != null)
            {
                foreach (Behaviour component in movementComponents)
                {
                    if (component != null)
                        component.enabled = true;
                }
            }

            OnHealthChanged?.Invoke(
                currentHealth,
                currentArmor
            );
        }
    }
}
