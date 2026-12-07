using System;
using PeskyPersonae.Core;
using PeskyPersonae.Health;
using PeskyPersonae.Production;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace PeskyPersonae.Needs
{
    public class PersonaPowerNeedExtension : DefModExtension
    {
        public float lowPowerThreshold = Need_PersonaPower.LowPowerThreshold;
        public float lowPowerClearThreshold = 0.20f;
        public float dormancyThreshold = Need_PersonaPower.DormancyThreshold;
        public float dormancyClearThreshold = 0.05f;
        public float standbyDrainMultiplier = 0.25f;
        public float rechargeSeekThreshold = JobGiver_RechargePersonaPower.RechargeSeekThreshold;
        public float powerCellFallbackThreshold = JobGiver_RechargePersonaPower.PowerCellFallbackThreshold;
        public float fullChargeContinueThreshold = JobGiver_RechargePersonaPower.FullChargeContinueThreshold;
        public float downedCarryChargeThreshold = FloatMenuOptionProvider_CarryPersonaToCharger.DownedCarryChargeThreshold;
        public int jobOverrideCooldownTicks = 600;
        public float minEnergyUsageFactor = 0.1f;
        public int maxAutoPackedCells = JobGiver_PackPowerCell.MaxAutoPackedCells;
        public float minPowerToPackCell = JobGiver_PackPowerCell.MinPowerToPackCell;
        public int packCheckCooldownTicks = JobGiver_PackPowerCell.PackCheckCooldownTicks;
        public float powerCellSearchDistance = 40f;
        public int chargeBatchTicks = 15;
    }

    public class Need_PersonaPower : Need
    {
        public const float BaseFallPerDay = 0.62f;
        public const float LowPowerThreshold = 0.15f;
        public const float DormancyThreshold = 0.001f;
        private const float NeedIntervalTicks = 150f;
        private const float TicksPerDay = 60000f;
        private const float DefaultLowPowerClearThreshold = 0.20f;
        private const int DefaultJobOverrideCooldownTicks = 600;

        private static readonly PersonaPowerNeedExtension FallbackConfig = new PersonaPowerNeedExtension();

        private CompPersonaFrame cachedFrameComp;
        private NeedDef cachedConfigDef;
        private PersonaPowerNeedExtension cachedConfig;
        private bool powerHediffStateChecked;
        private bool hasActivePowerHediff;
        private bool wasBelowSeekThreshold;
        private bool wasLowPower;
        private int nextJobOverrideCheckTick;

        public Need_PersonaPower(Pawn pawn) : base(pawn)
        {
            threshPercents = new System.Collections.Generic.List<float> { LowPowerThreshold };
        }

        public static PersonaPowerNeedExtension GetConfig(NeedDef needDef = null)
        {
            NeedDef resolved = needDef ?? PersonaDefOf.PP_Need_Power ?? DefDatabase<NeedDef>.GetNamedSilentFail("PP_Need_Power");
            return resolved?.GetModExtension<PersonaPowerNeedExtension>() ?? FallbackConfig;
        }

        public PersonaPowerNeedExtension Config
        {
            get
            {
                if (cachedConfig == null || cachedConfigDef != def)
                {
                    cachedConfigDef = def;
                    cachedConfig = GetConfig(def);
                }
                return cachedConfig;
            }
        }

        public float EffectiveFallPerDay => (def != null && def.fallPerDay > 0f) ? def.fallPerDay : BaseFallPerDay;

        public float EffectiveLowPowerThreshold => Config.lowPowerThreshold;

        public float EffectiveDormancyThreshold => Config.dormancyThreshold;

        public override float MaxLevel => 1f;

        public override int GUIChangeArrow
        {
            get
            {
                if (IsFrozen)
                {
                    return 0;
                }

                if (pawn?.CurJobDef == PersonaDefOf.PP_RechargeAtPad && PersonaDefOf.PP_RechargeAtPad != null)
                {
                    return 1;
                }

                return -1;
            }
        }

        public bool IsLowPower => CurLevel <= EffectiveLowPowerThreshold;

        public bool IsDormant => CurLevel <= EffectiveDormancyThreshold;

        public override void SetInitialLevel()
        {
            CurLevelPercentage = 1f;
        }

        public override void NeedInterval()
        {
            if (IsFrozen)
            {
                return;
            }

            PersonaPowerNeedExtension cfg = Config;
            if (threshPercents != null && threshPercents.Count == 1)
            {
                threshPercents[0] = cfg.lowPowerThreshold;
            }

            CompPersonaFrame comp = GetFrameComp();
            bool inStandby = comp != null && (comp.isInStandby || comp.manualStandby);
            float tierMultiplier = GetEffectiveDrainMultiplier();

            float basePerTick = EffectiveFallPerDay / TicksPerDay;
            float drain = PersonaTierMetrics.ComputePowerDrainPerTick(basePerTick, tierMultiplier, inStandby, cfg.standbyDrainMultiplier) * NeedIntervalTicks;
            CurLevel = Math.Max(0f, CurLevel - drain);

            if (comp != null && pawn != null && pawn.Spawned && !pawn.Dead && !pawn.Downed && pawn.Faction == Faction.OfPlayer)
            {
                comp.AccumulateFieldTelemetry(NeedIntervalTicks, inStandby, IsDormant);
            }

            if (CurLevel <= cfg.lowPowerThreshold && pawn != null && !pawn.Spawned && pawn.IsCaravanMember())
            {
                TryConsumeCarriedPowerCell();
            }

            UpdatePowerHediffs(comp);
            TryInterruptForUrgentPersonaNeeds();
        }

        public bool TryConsumeCarriedPowerCell()
        {
            ThingOwner inv = pawn?.inventory?.innerContainer;
            if (inv == null || PersonaDefOf.PP_PowerCell == null)
            {
                return false;
            }

            for (int i = 0; i < inv.Count; i++)
            {
                Thing item = inv[i];
                if (item == null || item.def != PersonaDefOf.PP_PowerCell)
                {
                    continue;
                }

                CompUseEffect_RechargePersonaPower effect = item.TryGetComp<CompUseEffect_RechargePersonaPower>();
                if (effect != null)
                {
                    effect.DoEffect(pawn);
                }
                else
                {
                    CurLevel = Math.Min(1f, CurLevel + PersonaProductionMath.PowerCellRestoreAmount);
                }

                if (item.stackCount > 1)
                {
                    item.stackCount--;
                }
                else
                {
                    item.Destroy(DestroyMode.Vanish);
                }

                return true;
            }

            return false;
        }

        public static bool CanInterruptCurrentJobForNeed(Pawn pawn)
        {
            if (pawn == null
                || !pawn.Spawned
                || pawn.Dead
                || pawn.Downed
                || pawn.Drafted
                || (pawn.mindState?.mentalStateHandler != null && pawn.InMentalState)
                || !pawn.IsColonistPlayerControlled
                || pawn.jobs == null)
            {
                return false;
            }

            Job curJob = pawn.CurJob;
            if (curJob == null || curJob.playerForced)
            {
                return false;
            }

            JobDef def = curJob.def;
            if (def == null || !def.playerInterruptible)
            {
                return false;
            }

            if (def == PersonaDefOf.PP_RechargeAtPad
                || def == PersonaDefOf.PP_UsePowerCell
                || def == PersonaDefOf.PP_RepairPersona
                || def == PersonaDefOf.PP_CarryToCharger
                || def == PersonaDefOf.PP_RefitAtAssemblyBay)
            {
                return false;
            }

            if (def == JobDefOf.BeatFire
                || def == JobDefOf.ExtinguishSelf
                || def == JobDefOf.Flee
                || def == JobDefOf.FleeAndCower
                || def == JobDefOf.AttackMelee
                || def == JobDefOf.AttackStatic
                || def == JobDefOf.TendPatient
                || def == JobDefOf.Rescue
                || def == JobDefOf.TakeWoundedPrisonerToBed)
            {
                return false;
            }

            return true;
        }

        public static bool ShouldTriggerJobOverride(Pawn pawn, Need_PersonaPower power, bool hasRechargeOption, bool needsSelfRepair)
        {
            if (pawn == null || power == null)
            {
                return false;
            }

            PersonaPowerNeedExtension cfg = power.Config;
            bool belowSeek = power.CurLevel <= cfg.rechargeSeekThreshold;
            if (belowSeek && hasRechargeOption)
            {
                return true;
            }

            if (power.IsLowPower
                && !power.IsDormant
                && PersonaDefOf.PP_Standby != null
                && pawn.CurJobDef != PersonaDefOf.PP_Standby)
            {
                return true;
            }

            return needsSelfRepair;
        }

        private void TryInterruptForUrgentPersonaNeeds()
        {
            PersonaPowerNeedExtension cfg = Config;
            bool belowSeek = CurLevel <= cfg.rechargeSeekThreshold;
            bool isLow = CurLevel <= cfg.lowPowerThreshold;
            bool crossedDown = (belowSeek && !wasBelowSeekThreshold) || (isLow && !wasLowPower);
            wasBelowSeekThreshold = belowSeek;
            wasLowPower = isLow;

            if (!CanInterruptCurrentJobForNeed(pawn))
            {
                return;
            }

            int now = Find.TickManager?.TicksGame ?? 0;
            if (!crossedDown && now < nextJobOverrideCheckTick)
            {
                return;
            }

            int cooldown = cfg.jobOverrideCooldownTicks > 0 ? cfg.jobOverrideCooldownTicks : DefaultJobOverrideCooldownTicks;
            bool hasRechargeOption = belowSeek && JobGiver_RechargePersonaPower.HasAvailableRechargeOption(pawn, this);
            bool needSelfRepair = !hasRechargeOption && JobGiver_PersonaSelfRepair.ShouldInterruptCurrentJobForSelfRepair(pawn);
            if (ShouldTriggerJobOverride(pawn, this, hasRechargeOption, needSelfRepair))
            {
                nextJobOverrideCheckTick = now + cooldown;
                pawn.jobs.CheckForJobOverride();
            }
            else if (belowSeek)
            {
                nextJobOverrideCheckTick = now + cooldown;
            }
        }

        public float GetEffectiveDrainMultiplier()
        {
            float tierMult = PersonaUtility.TryGetTierExtension(pawn, out PersonaTierExtension ext)
                ? ext.powerDrainMultiplier
                : 1f;
            if (pawn != null && pawn.Spawned && StatDefOf.MechEnergyUsageFactor != null)
            {
                tierMult *= Math.Max(Config.minEnergyUsageFactor, pawn.GetStatValue(StatDefOf.MechEnergyUsageFactor));
            }
            return tierMult;
        }

        public void UpdatePowerHediffs(CompPersonaFrame comp = null)
        {
            if (pawn?.health?.hediffSet == null || pawn.Dead)
            {
                return;
            }

            PersonaPowerNeedExtension cfg = Config;
            float lowClear = cfg.lowPowerClearThreshold > 0f ? cfg.lowPowerClearThreshold : DefaultLowPowerClearThreshold;
            float level = CurLevel;
            if (powerHediffStateChecked && !hasActivePowerHediff && level > lowClear)
            {
                if (comp != null)
                {
                    comp.isPowerDormant = false;
                }
                return;
            }

            bool dormant = level <= cfg.dormancyThreshold;
            bool lowPower = level <= cfg.lowPowerThreshold;

            bool hasDormancy = SyncHediff(PersonaDefOf.PP_PowerDormancy, dormant, clearBelow: cfg.dormancyClearThreshold);
            bool hasLow = SyncHediff(PersonaDefOf.PP_LowPower, lowPower && !dormant, clearBelow: lowClear);
            hasActivePowerHediff = hasDormancy || hasLow;
            powerHediffStateChecked = true;

            if (comp != null)
            {
                comp.isPowerDormant = dormant;
            }
        }

        public override string GetTipString()
        {
            float tierMult = GetEffectiveDrainMultiplier();
            CompPersonaFrame comp = GetFrameComp();
            string mode = (comp != null && comp.isInStandby)
                ? $"Standby ({Config.standbyDrainMultiplier:0.##}x)"
                : "Active (1.0x)";
            return $"{LabelCap}: {CurLevelPercentage.ToStringPercent()}\n{def.description}\n\nDrain multiplier: {tierMult:0.##}x ({mode})";
        }

        private CompPersonaFrame GetFrameComp()
        {
            if (cachedFrameComp == null && pawn != null)
            {
                cachedFrameComp = pawn.TryGetComp<CompPersonaFrame>();
            }
            return cachedFrameComp;
        }

        private bool SyncHediff(HediffDef hediffDef, bool shouldHave, float clearBelow)
        {
            if (hediffDef == null)
            {
                return false;
            }

            Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(hediffDef);
            if (shouldHave)
            {
                if (existing == null)
                {
                    pawn.health.AddHediff(hediffDef);
                }
                return true;
            }

            if (existing != null)
            {
                if (CurLevel >= clearBelow)
                {
                    pawn.health.RemoveHediff(existing);
                    return false;
                }
                return true;
            }

            return false;
        }
    }
}
