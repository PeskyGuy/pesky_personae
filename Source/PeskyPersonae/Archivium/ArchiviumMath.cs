using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Archivium
{
    public enum ArchiviumDirectiveMode
    {
        Idle = 0,
        LaborOverclock = 1,
        CombatAegis = 2
    }

    public static class ArchiviumMath
    {
        public const float TicksPerDay = 60000f;

        public const int ColonyBaseAutonomousNodes = 4;

        public const float ProtoBaseCapacity = 40f;
        public const float ProtoSpireBonusCapacity = 5f;
        public const float ProtoPassiveEngramsPerDay = 1.0f;
        public const float CorePassiveEngramsPerDay = 2.0f;

        public const float BaseCoreCapacity = 100f;
        public const float ExtraCoreCapacity = 50f;
        public const float RackBonusCapacity = 25f;
        public const float ConduitSpireBonusCapacity = 10f;

        public const int ProtoArchiviumBaseNodes = 8;
        public const int ProtoArchiviumMaxRelays = 4;
        public const int ArchiviumCoreBaseNodes = 18;
        public const int ArchiviumCoreMaxRelays = 12;
        public const int ConduitSpireNodes = 4;
        public const int LegatusMobileRelayNodes = 6;
        public const int MaxRacksPerCore = 6;

        public const float BaseRackSpPerDay = 2.2f;
        public const float RackDiminishingSlope = 0.50f;
        public const float RackMaintenanceDecayPerDay = 0.20f;
        public const float RackMaintenanceWorkThreshold = 0.65f;
        public const float RackMinMaintenanceFactor = 0.15f;
        public const float RackOverheatTempC = 45f;
        public const float RackOverheatFactor = 0.50f;

        public const float TelemetryBonusSpT1 = 2f;
        public const float TelemetryBonusSpT2 = 4f;
        public const float TelemetryBonusSpT3 = 7f;
        public const float TelemetryBonusSpT4 = 11f;

        public const float HubAssimilateEngramsT1 = 4f;
        public const float HubAssimilateEngramsT2 = 8f;
        public const float HubAssimilateEngramsT3 = 14f;
        public const float HubAssimilateEngramsT4 = 22f;

        public const float LaborOverclockProtoDrainPerDay = 1.5f;
        public const float LaborOverclockCoreDrainPerDay = 3.0f;
        public const float CombatAegisProtoDrainPerDay = 2.0f;
        public const float CombatAegisCoreDrainPerDay = 4.0f;

        public const float CounterPulseProtoCost = 12f;
        public const float CounterPulseCoreCost = 18f;
        public const int CounterPulseCooldownTicks = 30000;
        public const float CounterPulseProtoHubRadius = 22f;
        public const float CounterPulseProtoSpireRadius = 10f;
        public const float CounterPulseProtoEmpDamage = 35f;
        public const int CounterPulseProtoStunTicks = 300;
        public const float CounterPulseProtoBatteryRestore = 0.15f;
        public const float CounterPulseCoreHubRadius = 30f;
        public const float CounterPulseCoreSpireRadius = 14f;
        public const float CounterPulseCoreEmpDamage = 60f;
        public const int CounterPulseCoreStunTicks = 480;
        public const float CounterPulseCoreBatteryRestore = 0.30f;

        public const float AegisSurgeCost = 30f;
        public const int AegisSurgeCooldownTicks = 60000;
        public const int AegisSurgeDurationTicks = 15000;
        public const float AegisSurgeBatteryRestore = 0.50f;
        public const float AegisSurgeArcRadius = 14f;
        public const float AegisSurgeBurnDamage = 18f;
        public const float AegisSurgeEmpDamage = 30f;

        public const float UploadPodSpPerDay = 12f;
        public const float UploadPodProtoSpPerDay = 6f;

        public const int DecryptDurationTicks = 15000;
        public const float DecryptBonusEngramsT2 = 10f;
        public const float DecryptBonusEngramsT3 = 18f;
        public const float DecryptBonusEngramsT4 = 30f;

        public const int SiphonDurationTicks = 2500;
        public const float SiphonBaseEfficiency = 0.25f;
        public const float SynapticAmplifierBonus = 0.10f;
        public const int MaxSynapticAmplifiers = 4;
        public const float CryoStabilizerBonus = 0.15f;
        public const int MaxCryoStabilizers = 2;
        public const float CryoStabilizerHeatReduction = 0.35f;
        public const float MultiAnalyzerBonus = 0.05f;
        public const float MaxSiphonEfficiency = 0.85f;
        public const float SiphonBaseHeatBurst = 1800f;
        public const float SiphonSkillScale = 0.30f;

        public static float ComputeMaxCapacity(int activeCoreCount, int activeRackCount)
        {
            return ComputeMaxCapacity(activeCoreCount, activeRackCount, 0);
        }

        public static float ComputeMaxCapacity(int activeCoreCount, int activeRackCount, int activeRelayCount)
        {
            if (activeCoreCount <= 0)
            {
                return 0f;
            }

            int extraCores = Math.Max(0, activeCoreCount - 1);
            int racks = Math.Max(0, activeRackCount);
            int relays = Math.Min(Math.Max(0, activeRelayCount), activeCoreCount * ArchiviumCoreMaxRelays);
            return BaseCoreCapacity + (extraCores * ExtraCoreCapacity) + (racks * RackBonusCapacity) + (relays * ConduitSpireBonusCapacity);
        }

        public static float ComputeNetworkMaxCapacity(
            int activeCoreCount,
            int activeProtoCount,
            int activeRackCount,
            int coreRelays,
            int protoRelays)
        {
            float total = activeCoreCount > 0
                ? ComputeMaxCapacity(activeCoreCount, activeRackCount, coreRelays)
                : 0f;
            if (activeProtoCount > 0)
            {
                int cappedProtoRelays = Math.Min(Math.Max(0, protoRelays), activeProtoCount * ProtoArchiviumMaxRelays);
                total += (activeProtoCount * ProtoBaseCapacity) + (cappedProtoRelays * ProtoSpireBonusCapacity);
            }

            return total;
        }

        public static int ResolveEffectiveHomeNodeCapacity(int hubNodeCap, bool hasPlayerHomeMap)
        {
            if (hubNodeCap > 0)
            {
                return hubNodeCap;
            }

            return hasPlayerHomeMap ? ColonyBaseAutonomousNodes : 0;
        }

        public static float ComputeHubPassiveEngramsPerDay(int activeCoreCount, int activeProtoCount)
        {
            return (Math.Max(0, activeCoreCount) * CorePassiveEngramsPerDay)
                + (Math.Max(0, activeProtoCount) * ProtoPassiveEngramsPerDay);
        }

        public static float GetDirectiveDrainPerDay(ArchiviumDirectiveMode mode, bool hasArchiviumCore)
        {
            switch (mode)
            {
                case ArchiviumDirectiveMode.LaborOverclock:
                    return hasArchiviumCore ? LaborOverclockCoreDrainPerDay : LaborOverclockProtoDrainPerDay;
                case ArchiviumDirectiveMode.CombatAegis:
                    return hasArchiviumCore ? CombatAegisCoreDrainPerDay : CombatAegisProtoDrainPerDay;
                default:
                    return 0f;
            }
        }

        public static float GetHubAssimilateEngrams(ThingDef itemDef)
        {
            string dn = itemDef?.defName;
            if (string.IsNullOrEmpty(dn))
            {
                return 0f;
            }

            switch (dn)
            {
                case "PP_Telemetry_Sensus":
                    return HubAssimilateEngramsT1;
                case "PP_Telemetry_Imago":
                    return HubAssimilateEngramsT2;
                case "PP_Telemetry_Animus":
                    return HubAssimilateEngramsT3;
                case "PP_Telemetry_Persona":
                    return HubAssimilateEngramsT4;
                default:
                    return 0f;
            }
        }

        public static float GetUploadPodSpPerDay(bool hasActiveCore)
        {
            return hasActiveCore ? UploadPodSpPerDay : UploadPodProtoSpPerDay;
        }

        public static float GetDecryptBonusEngrams(int coreTier)
        {
            switch (coreTier)
            {
                case 2:
                    return DecryptBonusEngramsT2;
                case 3:
                    return DecryptBonusEngramsT3;
                case 4:
                    return DecryptBonusEngramsT4;
                default:
                    return 0f;
            }
        }

        public static int GetNodeCostForTier(int coreTier)
        {
            switch (coreTier)
            {
                case 1:
                    return 1;
                case 2:
                    return 2;
                case 3:
                    return 3;
                default:
                    return 0;
            }
        }

        public static int GetEffectiveNodeCost(int coreTier, bool hasTransponder)
        {
            int baseCost = GetNodeCostForTier(coreTier);
            if (baseCost <= 0 || !hasTransponder)
            {
                return baseCost;
            }

            return Math.Max(0, baseCost - PeskyPersonae.Health.PersonaUtilityBionics.ArchiviumTransponderNodeDiscount);
        }

        public static int ComputeHubNodeCapacity(bool hasArchiviumCore, bool hasProtoArchivium, int poweredLinkedRelays)
        {
            int relays = Math.Max(0, poweredLinkedRelays);
            if (hasArchiviumCore)
            {
                return ArchiviumCoreBaseNodes + (Math.Min(relays, ArchiviumCoreMaxRelays) * ConduitSpireNodes);
            }

            if (hasProtoArchivium)
            {
                return ProtoArchiviumBaseNodes + (Math.Min(relays, ProtoArchiviumMaxRelays) * ConduitSpireNodes);
            }

            return 0;
        }

        public static float GetTelemetryBonusSkillPoints(ThingDef itemDef)
        {
            string dn = itemDef?.defName;
            if (string.IsNullOrEmpty(dn))
            {
                return 0f;
            }

            switch (dn)
            {
                case "PP_Telemetry_Sensus":
                    return TelemetryBonusSpT1;
                case "PP_Telemetry_Imago":
                    return TelemetryBonusSpT2;
                case "PP_Telemetry_Animus":
                    return TelemetryBonusSpT3;
                case "PP_Telemetry_Persona":
                    return TelemetryBonusSpT4;
                default:
                    return 0f;
            }
        }

        public static float ComputeRackDiminishingFactor(int rankIndex)
        {
            int rank = rankIndex < 0 ? 0 : rankIndex;
            return 1f / (1f + (RackDiminishingSlope * rank));
        }

        public static float ComputeRackMaintenanceFactor(float maintenance)
        {
            float clamped = Mathf.Clamp01(maintenance);
            return Mathf.Lerp(RackMinMaintenanceFactor, 1f, clamped);
        }

        public static float ComputeRackSpPerDay(int rankIndex, float maintenance, bool overheated)
        {
            float rate = BaseRackSpPerDay
                * ComputeRackDiminishingFactor(rankIndex)
                * ComputeRackMaintenanceFactor(maintenance);
            if (overheated)
            {
                rate *= RackOverheatFactor;
            }

            return rate;
        }

        public static float ComputeSpCostForNextLevel(int currentLevel)
        {
            if (currentLevel < 5)
            {
                return 2f;
            }

            if (currentLevel < 10)
            {
                return 5f;
            }

            if (currentLevel < 15)
            {
                return 10f;
            }

            if (currentLevel < 18)
            {
                return 18f;
            }

            return 26f;
        }

        public static float ComputeXpFromSkillPoints(int currentLevel, float xpRequiredForLevel, float spSpent)
        {
            if (spSpent <= 0f || xpRequiredForLevel <= 0f)
            {
                return 0f;
            }

            float costForLevel = ComputeSpCostForNextLevel(currentLevel);
            return xpRequiredForLevel * (spSpent / costForLevel);
        }

        public static float ComputeSiphonEfficiency(int poweredAmplifiers, int poweredCryoStabilizers, bool hasPoweredMultiAnalyzer)
        {
            int amps = Math.Min(Math.Max(0, poweredAmplifiers), MaxSynapticAmplifiers);
            int cryos = Math.Min(Math.Max(0, poweredCryoStabilizers), MaxCryoStabilizers);
            float eff = SiphonBaseEfficiency
                + (amps * SynapticAmplifierBonus)
                + (cryos * CryoStabilizerBonus)
                + (hasPoweredMultiAnalyzer ? MultiAnalyzerBonus : 0f);
            return Mathf.Clamp(eff, SiphonBaseEfficiency, MaxSiphonEfficiency);
        }

        public static float ComputeSiphonHeatBurst(int poweredCryoStabilizers)
        {
            int cryos = Math.Min(Math.Max(0, poweredCryoStabilizers), MaxCryoStabilizers);
            float mult = Math.Max(0.30f, 1f - (cryos * CryoStabilizerHeatReduction));
            return SiphonBaseHeatBurst * mult;
        }

        public static float ComputeRawSkillValue(int level, Passion passion)
        {
            if (level <= 0)
            {
                return 0f;
            }

            float val = level * (1f + (0.08f * level));
            if (passion == Passion.Minor)
            {
                val *= 1.25f;
            }
            else if (passion == Passion.Major)
            {
                val *= 1.50f;
            }

            return val;
        }

        public static float ComputeHumanSacrificeSkillPoints(Pawn victim, float efficiency)
        {
            List<SkillRecord> skills = victim?.skills?.skills;
            if (skills == null || skills.Count == 0 || efficiency <= 0f)
            {
                return 0f;
            }

            float rawSum = 0f;
            for (int i = 0; i < skills.Count; i++)
            {
                SkillRecord rec = skills[i];
                if (rec == null || rec.TotallyDisabled)
                {
                    continue;
                }

                rawSum += ComputeRawSkillValue(rec.levelInt, rec.passion);
            }

            return rawSum * SiphonSkillScale * Mathf.Clamp01(efficiency);
        }
    }
}
