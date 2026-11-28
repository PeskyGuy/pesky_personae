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
    public class Need_PersonaPower : Need
    {
        public const float BaseFallPerDay = 0.62f;
        public const float LowPowerThreshold = 0.15f;
        public const float DormancyThreshold = 0.001f;
        private const float NeedIntervalTicks = 150f;
        private const float TicksPerDay = 60000f;
        private const float LowPowerClearThreshold = 0.20f;
        private const int JobOverrideCooldownTicks = 600;

        private CompPersonaFrame cachedFrameComp;
        private bool powerHediffStateChecked;
        private bool hasActivePowerHediff;
        private bool wasBelowSeekThreshold;
        private bool wasLowPower;
        private int nextJobOverrideCheckTick;

        public Need_PersonaPower(Pawn pawn) : base(pawn)
        {
            threshPercents = new System.Collections.Generic.List<float> { LowPowerThreshold };
        }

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

        public bool IsLowPower => CurLevel <= LowPowerThreshold;

        public bool IsDormant => CurLevel <= DormancyThreshold;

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

            CompPersonaFrame comp = GetFrameComp();
            bool inStandby = comp != null && (comp.isInStandby || comp.manualStandby);
            float tierMultiplier = GetEffectiveDrainMultiplier();

            float basePerTick = BaseFallPerDay / TicksPerDay;
            float drain = PersonaTierMetrics.ComputePowerDrainPerTick(basePerTick, tierMultiplier, inStandby) * NeedIntervalTicks;
            CurLevel = Math.Max(0f, CurLevel - drain);

            if (comp != null && pawn != null && pawn.Spawned && !pawn.Dead && !pawn.Downed && pawn.Faction == Faction.OfPlayer)
            {
                comp.AccumulateFieldTelemetry(NeedIntervalTicks, inStandby, IsDormant);
            }

            if (CurLevel <= LowPowerThreshold && pawn != null && !pawn.Spawned && pawn.IsCaravanMember())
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

            bool belowSeek = power.CurLevel <= JobGiver_RechargePersonaPower.RechargeSeekThreshold;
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
            bool belowSeek = CurLevel <= JobGiver_RechargePersonaPower.RechargeSeekThreshold;
            bool isLow = CurLevel <= LowPowerThreshold;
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

            bool hasRechargeOption = belowSeek && JobGiver_RechargePersonaPower.HasAvailableRechargeOption(pawn, this);
            bool needSelfRepair = !hasRechargeOption && JobGiver_PersonaSelfRepair.ShouldInterruptCurrentJobForSelfRepair(pawn);
            if (ShouldTriggerJobOverride(pawn, this, hasRechargeOption, needSelfRepair))
            {
                nextJobOverrideCheckTick = now + JobOverrideCooldownTicks;
                pawn.jobs.CheckForJobOverride();
            }
            else if (belowSeek)
            {
                nextJobOverrideCheckTick = now + JobOverrideCooldownTicks;
            }
        }

        public float GetEffectiveDrainMultiplier()
        {
            float tierMult = PersonaUtility.TryGetTierExtension(pawn, out PersonaTierExtension ext)
                ? ext.powerDrainMultiplier
                : 1f;
            if (pawn != null && pawn.Spawned && StatDefOf.MechEnergyUsageFactor != null)
            {
                tierMult *= Math.Max(0.1f, pawn.GetStatValue(StatDefOf.MechEnergyUsageFactor));
            }
            return tierMult;
        }

        public void UpdatePowerHediffs(CompPersonaFrame comp = null)
        {
            if (pawn?.health?.hediffSet == null || pawn.Dead)
            {
                return;
            }

            float level = CurLevel;
            if (powerHediffStateChecked && !hasActivePowerHediff && level > LowPowerClearThreshold)
            {
                if (comp != null)
                {
                    comp.isPowerDormant = false;
                }
                return;
            }

            bool dormant = level <= DormancyThreshold;
            bool lowPower = level <= LowPowerThreshold;

            bool hasDormancy = SyncHediff(PersonaDefOf.PP_PowerDormancy, dormant, clearBelow: 0.05f);
            bool hasLow = SyncHediff(PersonaDefOf.PP_LowPower, lowPower && !dormant, clearBelow: LowPowerClearThreshold);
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
            string mode = (comp != null && comp.isInStandby) ? "Standby (0.25x)" : "Active (1.0x)";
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
