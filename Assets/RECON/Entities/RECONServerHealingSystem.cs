using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode;

namespace RECON.Entities
{
    /// <summary>
    /// Server-authoritative consumable healing. Items are consumed only on completion;
    /// taking damage, firing, or moving interrupts the channel without consuming one.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(RECONServerWeaponSystem))]
    [UpdateAfter(typeof(RECONServerSafeZoneSystem))]
    public partial struct RECONServerHealingSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NetworkStreamInGame>();
        }

        public void OnUpdate(ref SystemState state)
        {
            float now = (float)SystemAPI.Time.ElapsedTime;
            float delta = math.max(0f, SystemAPI.Time.DeltaTime);
            foreach (var (input, vitals, match) in
                     SystemAPI.Query<RefRO<RECONPlayerInput>, RefRW<RECONPlayerVitals>, RefRO<RECONMatchRuntime>>()
                         .WithAll<Simulate, RECONPlayerTag>())
            {
                var v = vitals.ValueRW;
                if (match.ValueRO.State != 2 || v.IsEliminated || v.Health <= 0)
                {
                    v.IsHealing = false;
                    v.HealProgress = 0f;
                    v.HealItemKind = 0;
                    v.HealEndTime = 0f;
                    vitals.ValueRW = v;
                    continue;
                }

                if (v.IsHealing)
                {
                    bool interrupted = v.DamageFeedbackSequence != v.HealStartDamageSequence ||
                        input.ValueRO.FireHeld || math.lengthsq(input.ValueRO.Move) > 0.04f;
                    if (interrupted)
                    {
                        v.IsHealing = false;
                        v.HealProgress = 0f;
                        v.HealItemKind = 0;
                        v.HealEndTime = 0f;
                    }
                    else if (now >= v.HealEndTime)
                    {
                        int requested = v.HealItemKind == 1 ? 40 : 100;
                        int before = v.Health;
                        v.Health = math.min(v.MaxHealth, v.Health + requested);
                        int healed = v.Health - before;
                        if (v.HealItemKind == 1) v.Bandages = math.max(0, v.Bandages - 1);
                        else if (v.HealItemKind == 2) v.Medkits = math.max(0, v.Medkits - 1);
                        v.LastHealAmount = healed;
                        v.HealSequence++;
                        v.IsHealing = false;
                        v.HealProgress = 0f;
                        v.HealItemKind = 0;
                        v.HealEndTime = 0f;
                    }
                    else
                    {
                        float duration = v.HealItemKind == 1 ? 2.5f : 5f;
                        v.HealProgress = math.saturate(1f - (v.HealEndTime - now) / duration);
                    }
                }
                else if (input.ValueRO.UseHeal.IsSet && v.Health < v.MaxHealth)
                {
                    // Use a bandage first for a small top-up; otherwise use a medkit.
                    int itemKind = v.Bandages > 0 ? 1 : v.Medkits > 0 ? 2 : 0;
                    if (itemKind != 0)
                    {
                        v.IsHealing = true;
                        v.HealItemKind = itemKind;
                        v.HealStartDamageSequence = v.DamageFeedbackSequence;
                        float duration = itemKind == 1 ? 2.5f : 5f;
                        v.HealEndTime = now + duration;
                        v.HealProgress = 0f;
                    }
                }
                vitals.ValueRW = v;
            }
        }
    }
}
