using System;
using System.Collections.Generic;
using HarmonyLib;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Health
{
    public class PersonaUtilityBionicExtension : DefModExtension
    {
        public float telemetryGainMultiplier = 1f;
        public int archiviumNodeDiscount = 0;
        public float arcFriendlyPaddingRadius = 1.5f;
    }

    public static class PersonaUtilityBionics
    {
        private static readonly AccessTools.FieldRef<Hediff, float> HediffSeverityField =
            AccessTools.FieldRefAccess<Hediff, float>("severityInt");
        public const float TicksPerDay = 60000f;
        public const float TelemetryBlackboxMultiplier = 1.50f;
        public const int ArchiviumTransponderNodeDiscount = 1;

        public static float GetEffectiveTelemetryMultiplier(Pawn pawn)
        {
            List<Hediff> hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null || hediffs.Count == 0)
            {
                return 1f;
            }

            float mult = 1f;
            for (int i = 0; i < hediffs.Count; i++)
            {
                HediffDef def = hediffs[i]?.def;
                if (def == null)
                {
                    continue;
                }

                PersonaUtilityBionicExtension ext = def.GetModExtension<PersonaUtilityBionicExtension>();
                if (ext != null && ext.telemetryGainMultiplier > 0f && Math.Abs(ext.telemetryGainMultiplier - 1f) > 0.0001f)
                {
                    mult *= ext.telemetryGainMultiplier;
                }
                else if (def == PersonaDefOf.PP_Implant_TelemetryBlackbox || def.defName == "PP_Implant_TelemetryBlackbox")
                {
                    mult *= TelemetryBlackboxMultiplier;
                }
            }

            return mult;
        }

        public static int GetEffectiveArchiviumNodeDiscount(Pawn pawn)
        {
            List<Hediff> hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null || hediffs.Count == 0)
            {
                return 0;
            }

            int discount = 0;
            for (int i = 0; i < hediffs.Count; i++)
            {
                HediffDef def = hediffs[i]?.def;
                if (def == null)
                {
                    continue;
                }

                PersonaUtilityBionicExtension ext = def.GetModExtension<PersonaUtilityBionicExtension>();
                if (ext != null && ext.archiviumNodeDiscount != 0)
                {
                    discount += ext.archiviumNodeDiscount;
                }
                else if (def == PersonaDefOf.PP_Implant_ArchiviumTransponder || def.defName == "PP_Implant_ArchiviumTransponder")
                {
                    discount += ArchiviumTransponderNodeDiscount;
                }
            }

            return discount;
        }

        public static bool HasInstalledHediff(Pawn pawn, HediffDef targetDef, string fallbackDefName)
        {
            List<Hediff> hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null || hediffs.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff h = hediffs[i];
                HediffDef def = h?.def;
                if (def == null)
                {
                    continue;
                }

                if (targetDef != null && def == targetDef)
                {
                    return true;
                }

                if (!string.IsNullOrEmpty(fallbackDefName) && def.defName == fallbackDefName)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool HasTelemetryBlackbox(Pawn pawn)
        {
            return GetEffectiveTelemetryMultiplier(pawn) > 1.0001f
                || HasInstalledHediff(pawn, PersonaDefOf.PP_Implant_TelemetryBlackbox, "PP_Implant_TelemetryBlackbox");
        }

        public static bool HasArchiviumTransponder(Pawn pawn)
        {
            return GetEffectiveArchiviumNodeDiscount(pawn) > 0
                || HasInstalledHediff(pawn, PersonaDefOf.PP_Implant_ArchiviumTransponder, "PP_Implant_ArchiviumTransponder");
        }

        public static bool IsActivelyGeneratingKineticPower(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed)
            {
                return false;
            }

            if (pawn.pather != null && pawn.pather.Moving)
            {
                return true;
            }

            JobDef curJobDef = pawn.CurJobDef;
            return curJobDef != null
                && (curJobDef == JobDefOf.AttackMelee || curJobDef == JobDefOf.BeatFire);
        }

        public static float ComputeKineticChargeDelta(bool isActive, float curPowerLevel, float chargePerDay, int intervalTicks)
        {
            if (!isActive || chargePerDay <= 0f || intervalTicks <= 0 || curPowerLevel >= 1f)
            {
                return 0f;
            }

            float rawGain = chargePerDay * (intervalTicks / TicksPerDay);
            float headroom = Mathf.Max(0f, 1f - curPowerLevel);
            return Mathf.Min(rawGain, headroom);
        }

        public static float TryApplyAutorepairTick(
            Pawn pawn,
            Need_PersonaPower power,
            float healPerDay,
            float batteryPerHp,
            float minBatteryReserve,
            int intervalTicks)
        {
            if (pawn == null || pawn.Dead || !PersonaUtility.IsPersonaPawn(pawn))
            {
                return 0f;
            }

            if (pawn.Spawned && pawn.IsBurning())
            {
                return 0f;
            }

            if (power == null || healPerDay <= 0f || intervalTicks <= 0)
            {
                return 0f;
            }

            float availablePower = power.CurLevel - Mathf.Max(0f, minBatteryReserve);
            if (availablePower <= 0.0001f)
            {
                return 0f;
            }

            Hediff_Injury injury = PersonaRepairUtility.GetFirstRepairableInjury(pawn);
            if (injury == null || injury.Severity <= 0f)
            {
                return 0f;
            }

            float stepHp = healPerDay * (intervalTicks / TicksPerDay);
            float maxAffordableHp = batteryPerHp > 0f ? (availablePower / batteryPerHp) : stepHp;
            float healedHp = Mathf.Min(stepHp, Mathf.Min(injury.Severity, maxAffordableHp));
            if (healedHp <= 0.0001f)
            {
                return 0f;
            }

            if (Current.Game != null)
            {
                injury.Heal(healedHp);
            }
            else
            {
                float nextSeverity = Mathf.Max(0f, injury.Severity - healedHp);
                HediffSeverityField(injury) = nextSeverity;
                if (nextSeverity <= 0f)
                {
                    pawn.health?.hediffSet?.hediffs?.Remove(injury);
                }
            }

            if (batteryPerHp > 0f)
            {
                power.CurLevel = Mathf.Max(0f, power.CurLevel - (healedHp * batteryPerHp));
                if (Current.Game != null)
                {
                    power.UpdatePowerHediffs(pawn.TryGetComp<CompPersonaFrame>());
                }
            }

            return healedHp;
        }

        public static List<Thing> CollectProtectedThingsForArcDischarge(Pawn caster, Map map, float radius)
        {
            var ignored = new List<Thing>();
            if (caster != null)
            {
                ignored.Add(caster);
            }

            IReadOnlyList<Pawn> allPawns = map?.mapPawns?.AllPawnsSpawned;
            if (caster == null || allPawns == null || radius <= 0f)
            {
                return ignored;
            }

            float radiusSq = (radius + 1.5f) * (radius + 1.5f);
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn candidate = allPawns[i];
                if (candidate == null || candidate == caster || candidate.Dead)
                {
                    continue;
                }

                if (candidate.Position.DistanceToSquared(caster.Position) > radiusSq)
                {
                    continue;
                }

                if (caster.Faction != null && candidate.Faction == caster.Faction)
                {
                    ignored.Add(candidate);
                }
                else if (caster.Faction != null && candidate.Faction != null && !candidate.HostileTo(caster))
                {
                    ignored.Add(candidate);
                }
            }

            return ignored;
        }
    }

    public class HediffCompProperties_KineticDynamo : HediffCompProperties
    {
        public float chargePerDay = 0.14f;
        public int tickInterval = 250;

        public HediffCompProperties_KineticDynamo()
        {
            compClass = typeof(HediffComp_KineticDynamo);
        }
    }

    public class HediffComp_KineticDynamo : HediffComp
    {
        public HediffCompProperties_KineticDynamo Props => (HediffCompProperties_KineticDynamo)props;

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            Pawn pawn = Pawn;
            int interval = Math.Max(1, Props.tickInterval);
            if (pawn == null || !pawn.IsHashIntervalTick(interval))
            {
                return;
            }

            Need_PersonaPower power = pawn.needs?.TryGetNeed<Need_PersonaPower>();
            if (power == null)
            {
                return;
            }

            bool active = PersonaUtilityBionics.IsActivelyGeneratingKineticPower(pawn);
            float gain = PersonaUtilityBionics.ComputeKineticChargeDelta(active, power.CurLevel, Props.chargePerDay, interval);
            if (gain > 0f)
            {
                power.CurLevel = Mathf.Min(1f, power.CurLevel + gain);
                power.UpdatePowerHediffs(pawn.TryGetComp<CompPersonaFrame>());
            }
        }

        public override string CompTipStringExtra
        {
            get
            {
                int pctPerDay = Mathf.RoundToInt(Props.chargePerDay * 100f);
                return "PP_KineticDynamoTip".Translate(pctPerDay);
            }
        }
    }

    public class HediffCompProperties_AutorepairWelders : HediffCompProperties
    {
        public float healPerDay = 32f;
        public float batteryPerHp = 0.002f;
        public float minBatteryReserve = 0.20f;
        public int tickInterval = 250;

        public HediffCompProperties_AutorepairWelders()
        {
            compClass = typeof(HediffComp_AutorepairWelders);
        }
    }

    public class HediffComp_AutorepairWelders : HediffComp
    {
        public HediffCompProperties_AutorepairWelders Props => (HediffCompProperties_AutorepairWelders)props;

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            Pawn pawn = Pawn;
            int interval = Math.Max(1, Props.tickInterval);
            if (pawn == null || !pawn.IsHashIntervalTick(interval))
            {
                return;
            }

            Need_PersonaPower power = pawn.needs?.TryGetNeed<Need_PersonaPower>();
            PersonaUtilityBionics.TryApplyAutorepairTick(
                pawn,
                power,
                Props.healPerDay,
                Props.batteryPerHp,
                Props.minBatteryReserve,
                interval);
        }

        public override string CompTipStringExtra
        {
            get
            {
                return "PP_AutorepairWeldersTip".Translate(
                    Mathf.RoundToInt(Props.healPerDay),
                    Mathf.RoundToInt(Props.minBatteryReserve * 100f));
            }
        }
    }

    public class CompProperties_AbilityArcDischarge : CompProperties_AbilityEffect
    {
        public float radius = 4.9f;
        public int empDamage = 28;

        public CompProperties_AbilityArcDischarge()
        {
            compClass = typeof(CompAbilityEffect_ArcDischarge);
        }

        public override IEnumerable<string> ExtraStatSummary()
        {
            yield return "PP_AbilityArcDischargeRadiusStat".Translate(radius.ToString("0.#"));
            yield return "PP_AbilityArcDischargeDamageStat".Translate(empDamage);
        }
    }

    public class CompAbilityEffect_ArcDischarge : CompAbilityEffect
    {
        public new CompProperties_AbilityArcDischarge Props => (CompProperties_AbilityArcDischarge)props;

        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            Pawn caster = parent?.pawn;
            if (caster != null && caster.Spawned)
            {
                GenDraw.DrawRadiusRing(caster.Position, Props.radius);
            }
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn caster = parent?.pawn;
            Map map = caster?.Map;
            if (caster == null || !caster.Spawned || map == null)
            {
                return;
            }

            List<Thing> ignored = PersonaUtilityBionics.CollectProtectedThingsForArcDischarge(caster, map, Props.radius);
            GenExplosion.DoExplosion(
                center: caster.Position,
                map: map,
                radius: Props.radius,
                damType: DamageDefOf.EMP,
                instigator: caster,
                damAmount: Props.empDamage,
                ignoredThings: ignored);

            caster.TryGetComp<CompPersonaFrame>()?.RecordCombatActivity();
        }
    }
}
