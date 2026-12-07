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

    public class PersonaTelemetryExtension : DefModExtension
    {
        public int tier = 1;
        public float requiredActiveWorkTicks = 600000f;
        public float postAnalysisWorkMultiplier = PersonaTelemetryUtility.DefaultPostAnalysisWorkMultiplier;
        public float perExtraUnitWorkPenalty = PersonaTelemetryUtility.DefaultPerExtraUnitWorkPenalty;
        public float rackEngramBonus = 2f;
        public float hubEngramBonus = 4f;
        public float uploadDecryptBonus = 10f;
        public float workingActivityWeight = PersonaTelemetryUtility.WorkingActivityWeight;
        public float draftedActivityWeight = PersonaTelemetryUtility.DraftedActivityWeight;
        public int combatRecencyTicks = PersonaTelemetryUtility.CombatRecencyTicks;
        public float burstHostileKill = 0.04f;
        public float burstEmpSurvived = 0.035f;
        public float burstCombatDamage = 0.0175f;
        public float burstSkillLevelUp = 0.04f;
        public float burstTechnicalOperation = 0.03f;
        public int cooldownHostileKill = 300;
        public int cooldownEmpSurvived = 1200;
        public int cooldownCombatDamage = 900;
        public int cooldownSkillLevelUp = 0;
        public int cooldownTechnicalOperation = 600;
    }

    public static class PersonaTelemetryUtility
    {
        public const int ClassifierAnalysisID = 749182401;
        public const int EmulatorAnalysisID = 749182402;
        public const int SubpersonaAnalysisID = 749182403;
        public const int PersonaCoreAnalysisID = 749182404;

        // Active work ticks required per tier before a unit can export a telemetry drive.
        // 60,000 ticks = 1 RimWorld day. Active combat duty logs 1.5x faster, plus milestone bursts.
        public const float ClassifierRequiredWorkTicks = 600000f;
        public const float EmulatorRequiredWorkTicks = 840000f;
        public const float SubpersonaRequiredWorkTicks = 1080000f;
        public const float PersonaRequiredWorkTicks = 1320000f;

        public const float DefaultPostAnalysisWorkMultiplier = 1.5f;
        public const float DefaultPerExtraUnitWorkPenalty = 0.35f;

        public const float WorkingActivityWeight = 1.0f;
        public const float DraftedActivityWeight = 1.5f;
        public const float TicksPerDay = 60000f;
        public const int CombatRecencyTicks = 2500;

        private static int cachedActivePersonaTick = -1;
        private static int cachedActivePersonaCount = 1;

        public static PersonaTelemetryExtension GetTelemetryExtension(int coreTier)
        {
            return GetTelemetryThingDef(coreTier)?.GetModExtension<PersonaTelemetryExtension>();
        }

        public static float GetRequiredActiveWorkTicks(int coreTier)
        {
            PersonaTelemetryExtension ext = GetTelemetryExtension(coreTier);
            if (ext != null && ext.requiredActiveWorkTicks > 0f)
            {
                return ext.requiredActiveWorkTicks;
            }

            switch (coreTier)
            {
                case 1:
                    return ClassifierRequiredWorkTicks;
                case 2:
                    return EmulatorRequiredWorkTicks;
                case 3:
                    return SubpersonaRequiredWorkTicks;
                case 4:
                    return PersonaRequiredWorkTicks;
                default:
                    return 0f;
            }
        }

        public static bool IsRepeatTelemetryLogging(int coreTier)
        {
            if (coreTier == 4)
            {
                return true;
            }

            if (coreTier < 1 || coreTier > 3 || Current.Game == null)
            {
                return false;
            }

            int analysisId = GetTelemetryAnalysisID(coreTier);
            if (IsAnalysisCompleteForId(analysisId))
            {
                return true;
            }

            return !AreAnyDependentProjectsUnfinished(coreTier);
        }

        public static int GetActiveColonyPersonaCount()
        {
            if (Current.Game == null || Find.Maps == null)
            {
                return 1;
            }

            int nowTick = Find.TickManager != null ? Find.TickManager.TicksGame : -1;
            if (nowTick >= 0 && nowTick == cachedActivePersonaTick)
            {
                return cachedActivePersonaCount;
            }

            int count = 0;
            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                List<Pawn> colonists = maps[m]?.mapPawns?.FreeColonistsSpawned;
                if (colonists == null)
                {
                    continue;
                }

                for (int i = 0; i < colonists.Count; i++)
                {
                    Pawn p = colonists[i];
                    if (p == null || p.Dead || !PersonaUtility.IsPersonaPawn(p))
                    {
                        continue;
                    }

                    PeskyPersonae.Needs.CompPersonaFrame fc = p.TryGetComp<PeskyPersonae.Needs.CompPersonaFrame>();
                    if (fc != null && (fc.manualStandby || fc.isInStandby || fc.isPowerDormant))
                    {
                        continue;
                    }

                    count++;
                }
            }

            int resolved = Mathf.Max(1, count);
            if (nowTick >= 0)
            {
                cachedActivePersonaTick = nowTick;
                cachedActivePersonaCount = resolved;
            }

            return resolved;
        }

        public static float ComputeRepeatSlowdownFactor(int coreTier, int activePersonaCount, bool isRepeatLogging)
        {
            if (!isRepeatLogging || coreTier < 1 || coreTier > 4)
            {
                return 1f;
            }

            PersonaTelemetryExtension ext = GetTelemetryExtension(coreTier);
            float postMult = coreTier <= 3
                ? Mathf.Max(1f, ext != null ? ext.postAnalysisWorkMultiplier : DefaultPostAnalysisWorkMultiplier)
                : 1f;
            float perExtra = Mathf.Max(0f, ext != null ? ext.perExtraUnitWorkPenalty : DefaultPerExtraUnitWorkPenalty);
            int extraUnits = Mathf.Max(0, activePersonaCount - 1);
            return postMult * (1f + (extraUnits * perExtra));
        }

        public static float GetEffectiveRepeatSlowdownFactor(int coreTier, Pawn pawn = null)
        {
            if (pawn == null || Current.Game == null)
            {
                return 1f;
            }

            bool repeat = IsRepeatTelemetryLogging(coreTier);
            if (!repeat)
            {
                return 1f;
            }

            return ComputeRepeatSlowdownFactor(coreTier, GetActiveColonyPersonaCount(), isRepeatLogging: true);
        }

        public static float GetEffectiveRequiredActiveWorkTicks(int coreTier, Pawn pawn = null)
        {
            return GetRequiredActiveWorkTicks(coreTier) * GetEffectiveRepeatSlowdownFactor(coreTier, pawn);
        }

        public static ThingDef GetTelemetryThingDef(int coreTier)
        {
            switch (coreTier)
            {
                case 1:
                    return PersonaDefOf.PP_Telemetry_Classifier
                        ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Classifier");
                case 2:
                    return PersonaDefOf.PP_Telemetry_Emulator
                        ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Emulator");
                case 3:
                    return PersonaDefOf.PP_Telemetry_Subpersona
                        ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Subpersona");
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
                    return ClassifierAnalysisID;
                case 2:
                    return EmulatorAnalysisID;
                case 3:
                    return SubpersonaAnalysisID;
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

            PersonaTelemetryExtension ext = GetTelemetryExtension(coreTier);
            if (ext != null)
            {
                switch (kind)
                {
                    case TelemetryBurstKind.HostileKill:
                        return ext.burstHostileKill;
                    case TelemetryBurstKind.EmpSurvived:
                        return ext.burstEmpSurvived;
                    case TelemetryBurstKind.CombatDamageTaken:
                        return ext.burstCombatDamage;
                    case TelemetryBurstKind.SkillLevelUp:
                        return ext.burstSkillLevelUp;
                    case TelemetryBurstKind.TechnicalOperation:
                        return ext.burstTechnicalOperation;
                }
            }

            switch (kind)
            {
                case TelemetryBurstKind.HostileKill:
                    switch (coreTier)
                    {
                        case 1: return 0.04f;
                        case 2: return 0.03f;
                        case 3: return 0.025f;
                        default: return 0.02f;
                    }
                case TelemetryBurstKind.EmpSurvived:
                    return 0.035f;
                case TelemetryBurstKind.CombatDamageTaken:
                    return 0.0175f;
                case TelemetryBurstKind.SkillLevelUp:
                    return coreTier <= 2 ? 0.04f : 0.03f;
                case TelemetryBurstKind.TechnicalOperation:
                    return 0.03f;
                default:
                    return 0f;
            }
        }

        public static int GetBurstCooldownTicks(TelemetryBurstKind kind, int coreTier = 1)
        {
            PersonaTelemetryExtension ext = GetTelemetryExtension(coreTier);
            if (ext != null)
            {
                switch (kind)
                {
                    case TelemetryBurstKind.HostileKill:
                        return ext.cooldownHostileKill;
                    case TelemetryBurstKind.EmpSurvived:
                        return ext.cooldownEmpSurvived;
                    case TelemetryBurstKind.CombatDamageTaken:
                        return ext.cooldownCombatDamage;
                    case TelemetryBurstKind.SkillLevelUp:
                        return ext.cooldownSkillLevelUp;
                    case TelemetryBurstKind.TechnicalOperation:
                        return ext.cooldownTechnicalOperation;
                }
            }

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

        public static float ComputeProgressDelta(int coreTier, float intervalTicks, float activityWeight, Pawn pawn = null)
        {
            float required = GetEffectiveRequiredActiveWorkTicks(coreTier, pawn);
            if (required <= 0f || intervalTicks <= 0f || activityWeight <= 0f)
            {
                return 0f;
            }

            return (intervalTicks * activityWeight) / required;
        }

        public static float GetPawnTelemetryMultiplier(Pawn pawn)
        {
            return pawn != null ? PeskyPersonae.Health.PersonaUtilityBionics.GetEffectiveTelemetryMultiplier(pawn) : 1f;
        }

        public static float ComputeRemainingActiveWorkDays(int coreTier, float currentProgress, float activityWeight, Pawn pawn = null)
        {
            float required = GetEffectiveRequiredActiveWorkTicks(coreTier, pawn);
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
                    AddIfNotNull(result, PersonaDefOf.PP_Research_Emulator ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Emulator"));
                    break;
                case 2:
                    AddIfNotNull(result, PersonaDefOf.PP_Research_Subpersona ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Subpersona"));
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
                    return IsProjectUnfinished(PersonaDefOf.PP_Research_Emulator ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Emulator"));
                case 2:
                    return IsProjectUnfinished(PersonaDefOf.PP_Research_Subpersona ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PP_Research_Subpersona"))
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
