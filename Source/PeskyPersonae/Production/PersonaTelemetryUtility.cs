using System.Collections.Generic;
using System.Text;
using PeskyPersonae.Core;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Production
{
    public enum TelemetryBurstKind
    {
        HostileKill = 0,
        EmpSurvived = 1,
        CombatDamageTaken = 2,
        SkillLevelUp = 3,
        TechnicalOperation = 4
    }

    public static class PersonaTelemetryUtility
    {
        public const int SensusAnalysisID = 749182401;
        public const int ImagoAnalysisID = 749182402;
        public const int AnimusAnalysisID = 749182403;
        public const int PersonaCoreAnalysisID = 749182404;

        // Active work ticks required per tier before a unit can export a telemetry drive.
        // 60,000 ticks = 1 RimWorld day. Active combat duty logs 1.5x faster, plus milestone bursts.
        public const float SensusRequiredWorkTicks = 240000f;
        public const float ImagoRequiredWorkTicks = 360000f;
        public const float AnimusRequiredWorkTicks = 480000f;
        public const float PersonaRequiredWorkTicks = 600000f;

        public const float WorkingActivityWeight = 1.0f;
        public const float DraftedActivityWeight = 1.5f;
        public const float TicksPerDay = 60000f;
        public const int CombatRecencyTicks = 2500;

        public static float GetRequiredActiveWorkTicks(int coreTier)
        {
            switch (coreTier)
            {
                case 1:
                    return SensusRequiredWorkTicks;
                case 2:
                    return ImagoRequiredWorkTicks;
                case 3:
                    return AnimusRequiredWorkTicks;
                case 4:
                    return PersonaRequiredWorkTicks;
                default:
                    return 0f;
            }
        }

        public static ThingDef GetTelemetryThingDef(int coreTier)
        {
            switch (coreTier)
            {
                case 1:
                    return PersonaDefOf.PP_Telemetry_Sensus
                        ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Sensus");
                case 2:
                    return PersonaDefOf.PP_Telemetry_Imago
                        ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Imago");
                case 3:
                    return PersonaDefOf.PP_Telemetry_Animus
                        ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Animus");
                case 4:
                    return PersonaDefOf.PP_Telemetry_Persona
                        ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Persona");
                default:
                    return null;
            }
        }

        public static int GetTelemetryAnalysisID(int coreTier)
        {
            ThingDef def = GetTelemetryThingDef(coreTier);
            CompProperties_CompAnalyzableUnlockResearch props = def?.GetCompProperties<CompProperties_CompAnalyzableUnlockResearch>();
            if (props != null && props.analysisID != 0)
            {
                return props.analysisID;
            }

            switch (coreTier)
            {
                case 1:
                    return SensusAnalysisID;
                case 2:
                    return ImagoAnalysisID;
                case 3:
                    return AnimusAnalysisID;
                default:
                    return 0;
            }
        }

        public static bool IsAnalysisCompleteForId(int analysisID)
        {
            // Note: Vanilla AnalysisManager.IsAnalysisComplete(id) returns TRUE when id has not been
            // registered by CompAnalyzable.PostSpawnSetup yet. Query TryGetAnalysisProgress directly
            // (matching CompAnalyzable.CanInteract) so unspawned telemetry tasks are treated as incomplete.
            return analysisID != 0
                && Current.Game != null
                && Find.AnalysisManager != null
                && Find.AnalysisManager.TryGetAnalysisProgress(analysisID, out AnalysisDetails details)
                && details != null
                && details.Satisfied;
        }

        public static bool IsIdleOrRechargeJob(JobDef curJobDef)
        {
            if (curJobDef == null)
            {
                return true;
            }

            if (curJobDef == JobDefOf.Wait
                || curJobDef == JobDefOf.Wait_Wander
                || curJobDef == JobDefOf.GotoWander
                || curJobDef == JobDefOf.Wait_MaintainPosture
                || curJobDef == JobDefOf.Wait_SafeTemperature
                || curJobDef == PersonaDefOf.PP_Standby
                || curJobDef == PersonaDefOf.PP_RechargeAtPad)
            {
                return true;
            }

            string defName = curJobDef.defName;
            return defName == "Wait"
                || defName == "Wait_Wander"
                || defName == "GotoWander"
                || defName == "Wait_MaintainPosture"
                || defName == "Wait_SafeTemperature"
                || defName == "PP_Standby"
                || defName == "PP_RechargeAtPad";
        }

        public static bool IsCombatActionJob(JobDef curJobDef)
        {
            if (curJobDef == null)
            {
                return false;
            }

            if (curJobDef == JobDefOf.AttackMelee
                || curJobDef == JobDefOf.AttackStatic
                || curJobDef == JobDefOf.CastAbilityOnThing
                || curJobDef == JobDefOf.CastAbilityOnWorldTile
                || curJobDef == JobDefOf.CastJump
                || curJobDef == JobDefOf.UseVerbOnThing)
            {
                return true;
            }

            string dn = curJobDef.defName;
            return dn == "AttackMelee"
                || dn == "AttackStatic"
                || dn == "CastAbilityOnThing"
                || dn == "CastAbilityOnWorldTile"
                || dn == "CastJump"
                || dn == "UseVerbOnThing";
        }

        public static bool IsActivelyEngagedInCombat(Pawn pawn, int lastCombatTick, int currentTick)
        {
            if (pawn == null || !pawn.Drafted)
            {
                return false;
            }

            if (lastCombatTick > 0 && currentTick >= lastCombatTick && (currentTick - lastCombatTick) <= CombatRecencyTicks)
            {
                return true;
            }

            if (pawn.stances?.curStance is Stance_Busy)
            {
                return true;
            }

            JobDef curJob = pawn.CurJobDef;
            if (IsCombatActionJob(curJob))
            {
                return true;
            }

            if (pawn.Map != null && GenHostility.AnyHostileActiveThreatToPlayer(pawn.Map, countDormantPawnsAsHostile: false))
            {
                return true;
            }

            return false;
        }

        public static float ComputeActivityWeight(JobDef curJobDef, bool isDrafted, bool inStandby, bool isDormant)
        {
            return ComputeActivityWeight(curJobDef, isDrafted, inStandby, isDormant, activelyEngagedInCombat: true);
        }

        public static float ComputeActivityWeight(
            JobDef curJobDef,
            bool isDrafted,
            bool inStandby,
            bool isDormant,
            bool activelyEngagedInCombat)
        {
            if (inStandby || isDormant)
            {
                return 0f;
            }

            if (isDrafted)
            {
                return activelyEngagedInCombat ? DraftedActivityWeight : 0f;
            }

            return IsIdleOrRechargeJob(curJobDef) ? 0f : WorkingActivityWeight;
        }

        public static float GetBurstProgressGain(TelemetryBurstKind kind, int coreTier)
        {
            if (coreTier < 1 || coreTier > 4)
            {
                return 0f;
            }

            switch (kind)
            {
                case TelemetryBurstKind.HostileKill:
                    switch (coreTier)
                    {
                        case 1: return 0.08f;
                        case 2: return 0.06f;
                        case 3: return 0.05f;
                        default: return 0.04f;
                    }
                case TelemetryBurstKind.EmpSurvived:
                    return 0.07f;
                case TelemetryBurstKind.CombatDamageTaken:
                    return 0.035f;
                case TelemetryBurstKind.SkillLevelUp:
                    return coreTier <= 2 ? 0.08f : 0.06f;
                case TelemetryBurstKind.TechnicalOperation:
                    return 0.06f;
                default:
                    return 0f;
            }
        }

        public static int GetBurstCooldownTicks(TelemetryBurstKind kind)
        {
            switch (kind)
            {
                case TelemetryBurstKind.HostileKill:
                    return 300;
                case TelemetryBurstKind.EmpSurvived:
                    return 1200;
                case TelemetryBurstKind.CombatDamageTaken:
                    return 900;
                case TelemetryBurstKind.SkillLevelUp:
                    return 0;
                case TelemetryBurstKind.TechnicalOperation:
                    return 600;
                default:
                    return 300;
            }
        }

        public static float ComputeProgressDelta(int coreTier, float intervalTicks, float activityWeight)
        {
            float required = GetRequiredActiveWorkTicks(coreTier);
            if (required <= 0f || intervalTicks <= 0f || activityWeight <= 0f)
            {
                return 0f;
            }

            return (intervalTicks * activityWeight) / required;
        }

        public static float GetPawnTelemetryMultiplier(Pawn pawn)
        {
            if (pawn != null && PeskyPersonae.Health.PersonaUtilityBionics.HasTelemetryBlackbox(pawn))
            {
                return PeskyPersonae.Health.PersonaUtilityBionics.TelemetryBlackboxMultiplier;
            }

            return 1f;
        }

        public static float ComputeRemainingActiveWorkDays(int coreTier, float currentProgress, float activityWeight)
        {
            float required = GetRequiredActiveWorkTicks(coreTier);
            if (required <= 0f)
            {
                return 0f;
            }

            float remainingFraction = Mathf.Clamp01(1f - currentProgress);
            float effectiveRate = activityWeight > 0f ? activityWeight : WorkingActivityWeight;
            return (remainingFraction * required) / (TicksPerDay * effectiveRate);
        }

        public static List<ResearchProjectDef> GetDependentProjectsForTier(int coreTier)
        {
            var result = new List<ResearchProjectDef>();
            ThingDef gateItemDef = GetTelemetryThingDef(coreTier);
            if (gateItemDef != null)
            {
                List<ResearchProjectDef> allDefs = DefDatabase<ResearchProjectDef>.AllDefsListForReading;
                if (allDefs != null && allDefs.Count > 0)
                {
                    for (int i = 0; i < allDefs.Count; i++)
                    {
                        ResearchProjectDef proj = allDefs[i];
                        if (proj?.requiredAnalyzed != null && proj.requiredAnalyzed.Contains(gateItemDef))
                        {
                            result.Add(proj);
                        }
                    }

                    if (result.Count > 0)
                    {
                        return result;
                    }
                }
            }

            switch (coreTier)
            {
                case 1:
                    AddIfNotNull(result, PersonaDefOf.PP_Research_Imago ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Imago"));
                    break;
                case 2:
                    AddIfNotNull(result, PersonaDefOf.PP_Research_Animus ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Animus"));
                    AddIfNotNull(result, PersonaDefOf.PP_Research_Augments ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Augments"));
                    AddIfNotNull(result, PersonaDefOf.PP_Research_AutoGestation ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_AutoGestation"));
                    break;
                case 3:
                    AddIfNotNull(result, PersonaDefOf.PP_Research_Archivium ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Archivium"));
                    AddIfNotNull(result, PersonaDefOf.PP_Research_Amalgamation ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Amalgamation"));
                    AddIfNotNull(result, PersonaDefOf.PP_Research_Persona ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Persona"));
                    break;
            }

            return result;
        }

        public static string FormatDependentProjectsList(List<ResearchProjectDef> projects)
        {
            if (projects == null || projects.Count == 0)
            {
                return null;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < projects.Count; i++)
            {
                ResearchProjectDef proj = projects[i];
                if (proj == null)
                {
                    continue;
                }

                if (sb.Length > 0)
                {
                    sb.Append(", ");
                }

                sb.Append(!string.IsNullOrEmpty(proj.label) ? proj.LabelCap.ToString() : proj.defName);
            }

            return sb.Length > 0 ? sb.ToString() : null;
        }

        public static bool AreAnyDependentProjectsUnfinished(int coreTier)
        {
            if (Current.Game == null || Find.ResearchManager == null)
            {
                return coreTier >= 1 && coreTier <= 3;
            }

            List<ResearchProjectDef> projects = GetDependentProjectsForTier(coreTier);
            if (projects.Count > 0)
            {
                for (int i = 0; i < projects.Count; i++)
                {
                    if (IsProjectUnfinished(projects[i]))
                    {
                        return true;
                    }
                }

                return false;
            }

            switch (coreTier)
            {
                case 1:
                    return IsProjectUnfinished(PersonaDefOf.PP_Research_Imago ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Imago"));
                case 2:
                    return IsProjectUnfinished(PersonaDefOf.PP_Research_Animus ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Animus"))
                        || IsProjectUnfinished(PersonaDefOf.PP_Research_Augments ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Augments"))
                        || IsProjectUnfinished(PersonaDefOf.PP_Research_AutoGestation ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_AutoGestation"));
                case 3:
                    return IsProjectUnfinished(PersonaDefOf.PP_Research_Archivium ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Archivium"))
                        || IsProjectUnfinished(PersonaDefOf.PP_Research_Amalgamation ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Amalgamation"))
                        || IsProjectUnfinished(PersonaDefOf.PP_Research_Persona ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Persona"));
                default:
                    return false;
            }
        }

        public static bool IsArchiviumTelemetryFuelUnlocked()
        {
            if (Current.Game == null || Find.ResearchManager == null)
            {
                return false;
            }

            if (PeskyPersonae.Archivium.GameComponent_Archivium.Current?.HasAnyActiveHub == true)
            {
                return true;
            }

            ResearchProjectDef protoProj = PersonaDefOf.PP_Research_ProtoArchivium
                ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_ProtoArchivium");
            if (protoProj != null && protoProj.IsFinished)
            {
                return true;
            }

            ResearchProjectDef archProj = PersonaDefOf.PP_Research_Archivium
                ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Archivium");
            return archProj != null && archProj.IsFinished;
        }

        public static bool IsTelemetryNeededForTier(int coreTier)
        {
            if (coreTier < 1 || coreTier > 4)
            {
                return false;
            }

            if (coreTier == 4)
            {
                return IsArchiviumTelemetryFuelUnlocked();
            }

            if (IsArchiviumTelemetryFuelUnlocked())
            {
                return true;
            }

            if (Current.Game != null)
            {
                int analysisID = GetTelemetryAnalysisID(coreTier);
                if (IsAnalysisCompleteForId(analysisID))
                {
                    return false;
                }
            }

            return AreAnyDependentProjectsUnfinished(coreTier);
        }

        private static void AddIfNotNull(List<ResearchProjectDef> list, ResearchProjectDef def)
        {
            if (def != null && !list.Contains(def))
            {
                list.Add(def);
            }
        }

        private static bool IsProjectUnfinished(ResearchProjectDef project)
        {
            return project == null || !project.IsFinished;
        }
    }
}
