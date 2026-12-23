using System;
using UnityEngine;

namespace RECON
{
    /// <summary>
    /// Local prototype health and armour component.
    /// In multiplayer, damage, healing, elimination and respawn must be server-authoritative.
    /// </summary>
    public class PlayerHealth : MonoBehaviour
    {
        [Header("Health Settings")]
        [Min(1f)]
        [SerializeField] private float maxHealth = 200f;
        [Min(0f)]
        [SerializeField] private float maxArmor = 100f;

        [Header("Elimination Settings")]
        [SerializeField] private bool disableMovementOnElimination = true;

        private float currentHealth;
        private float currentArmor;
        private bool isEliminated;
        private float totalDamageReceived;
        private GameObject lastDamageSource;
        private float totalDamageDealt;
        private int killCount;
        private float matchStartTime;
        private bool matchStatsStarted;
        private PlayerMotor playerMotor;

        public float CurrentHealth => currentHealth;
        public float CurrentArmor => currentArmor;
        public float MaxHealth => maxHealth;
        public float MaxArmor => maxArmor;
        public bool IsEliminated => isEliminated;
        public float TotalDamageReceived => totalDamageReceived;
        public GameObject LastDamageSource => lastDamageSource;
        public float TotalDamageDealt => totalDamageDealt;
        public int KillCount => killCount;
        public float SurvivalTime => matchStatsStarted ? Mathf.Max(0f, Time.time - matchStartTime) : 0f;

        public event Action<float, float> OnHealthChanged;
        public event Action<float, GameObject> OnDamageReceived;
        public event Action OnPlayerEliminated;
        public event Action<GameObject, GameObject> OnPlayerEliminatedWithKiller;
        public static event Action<GameObject, GameObject> OnAnyPlayerEliminated;

        private void Awake()
        {
            maxHealth = IsFinite(maxHealth) ? Mathf.Max(1f, maxHealth) : 200f;
            maxArmor = IsFinite(maxArmor) ? Mathf.Max(0f, maxArmor) : 100f;

            playerMotor = GetComponent<PlayerMotor>();
            currentHealth = maxHealth;
            currentArmor = 0f;
            totalDamageReceived = 0f;
            lastDamageSource = null;
            totalDamageDealt = 0f;
            killCount = 0;
            matchStartTime = 0f;
            matchStatsStarted = false;
            isEliminated = false;
        }

        private void Start()
        {
            // Notify UI subscribers after their Awake/OnEnable subscriptions have run.
            NotifyHealthChanged();
        }

        public void TakeDamage(float damage)
        {
            TakeDamage(damage, null);
        }

        /// <summary>
        /// Applies local prototype damage and records the attacker if this hit eliminates the player.
        /// The attacker must be validated by the authoritative server in multiplayer.
        /// </summary>
        public void TakeDamage(float damage, GameObject attacker)
        {
            if (isEliminated || !IsFinite(damage) || damage <= 0f)
                return;

            float remainingDamage = damage;
            float previousHealth = currentHealth;
            float previousArmor = currentArmor;

            if (currentArmor > 0f)
            {
                float absorbedDamage = Mathf.Min(currentArmor, remainingDamage);
                currentArmor -= absorbedDamage;
                remainingDamage -= absorbedDamage;
            }

            currentHealth = Mathf.Max(0f, currentHealth - remainingDamage);

            float actualDamage = (previousArmor - currentArmor) +
                (previousHealth - currentHealth);
            if (actualDamage > 0f)
            {
                PlayerHealth attackerHealth = attacker != null
                    ? attacker.GetComponentInParent<PlayerHealth>() : null;
                if (attackerHealth != null && attackerHealth != this)
                    attackerHealth.RecordDamageDealt(actualDamage);

                totalDamageReceived += actualDamage;
                lastDamageSource = attacker;
                OnDamageReceived?.Invoke(actualDamage, attacker);
            }

            NotifyHealthChanged();

            if (currentHealth <= 0f)
                EliminatePlayer(attacker);
        }

        public void AddHealth(float amount)
        {
            if (isEliminated || !IsFinite(amount) || amount <= 0f)
                return;

            float updatedHealth = Mathf.Min(maxHealth, currentHealth + amount);
            if (Mathf.Approximately(updatedHealth, currentHealth))
                return;

            currentHealth = updatedHealth;
            NotifyHealthChanged();
        }

        public void AddArmor(float amount)
        {
            if (isEliminated || !IsFinite(amount) || amount <= 0f)
                return;

            float updatedArmor = Mathf.Min(maxArmor, currentArmor + amount);
            if (Mathf.Approximately(updatedArmor, currentArmor))
                return;

            currentArmor = updatedArmor;
            NotifyHealthChanged();
        }

        private void EliminatePlayer(GameObject killer)
        {
            if (isEliminated)
                return;

            isEliminated = true;

            PlayerHealth killerHealth = killer != null
                ? killer.GetComponentInParent<PlayerHealth>() : null;
            if (killerHealth != null && killerHealth != this)
                killerHealth.killCount++;

            if (disableMovementOnElimination && playerMotor != null)
                playerMotor.enabled = false;

            OnPlayerEliminated?.Invoke();
            OnPlayerEliminatedWithKiller?.Invoke(gameObject, killer);
            OnAnyPlayerEliminated?.Invoke(gameObject, killer);
            Debug.Log(gameObject.name + " has been eliminated!", this);
        }

        public void StartMatchStats(float startTime)
        {
            totalDamageReceived = 0f;
            totalDamageDealt = 0f;
            killCount = 0;
            lastDamageSource = null;
            matchStartTime = Mathf.Max(0f, startTime);
            matchStatsStarted = true;
        }

        private void RecordDamageDealt(float amount)
        {
            if (IsFinite(amount) && amount > 0f)
                totalDamageDealt += amount;
        }

        public void Respawn()
        {
            currentHealth = maxHealth;
            currentArmor = 0f;
            totalDamageReceived = 0f;
            lastDamageSource = null;
            isEliminated = false;

            if (playerMotor != null)
                playerMotor.enabled = true;

            NotifyHealthChanged();
            Debug.Log(gameObject.name + " has respawned!", this);
        }

        private void NotifyHealthChanged()
        {
            OnHealthChanged?.Invoke(currentHealth, currentArmor);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private void OnDestroy()
        {
            OnHealthChanged = null;
            OnDamageReceived = null;
            OnPlayerEliminated = null;
            OnPlayerEliminatedWithKiller = null;
        }
    }
}
