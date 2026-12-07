using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PeskyPersonae.Core;
using RimWorld;
using Verse;

namespace PeskyPersonae.HarmonyPatches
{
    public static partial class HarmonyPatches_TierGating
    {
        private static readonly AccessTools.FieldRef<SkillRecord, Pawn> SkillPawn =
            AccessTools.FieldRefAccess<SkillRecord, Pawn>("pawn");

        private static readonly AccessTools.FieldRef<Pawn_RecordsTracker, Pawn> RecordsPawn =
            AccessTools.FieldRefAccess<Pawn_RecordsTracker, Pawn>("pawn");

        private static readonly Func<ITab_Pawn_Social, Pawn> SocialTabSelPawnGetter =
            CreateSocialTabPawnDelegate();

        private static Func<ITab_Pawn_Social, Pawn> CreateSocialTabPawnDelegate()
        {
            MethodInfo getter = AccessTools.PropertyGetter(typeof(ITab_Pawn_Social), "SelPawnForSocialInfo");
            return getter != null
                ? (Func<ITab_Pawn_Social, Pawn>)Delegate.CreateDelegate(typeof(Func<ITab_Pawn_Social, Pawn>), getter)
                : null;
        }

        [HarmonyPatch(typeof(SkillRecord), nameof(SkillRecord.Learn))]
        public static class Patch_SkillRecord_Learn
        {
            public static bool Prefix(SkillRecord __instance, float xp, out int __state)
            {
                __state = __instance != null ? __instance.levelInt : 0;
                Pawn pawn = SkillPawn(__instance);
                if (!PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext))
                {
                    return true;
                }

                if (ext.learningFactor <= 0f)
                {
                    return false;
                }

                if (xp > 0f && __instance.levelInt >= ext.maxSkillLevel)
                {
                    __instance.xpSinceLastLevel = 0f;
                    return false;
                }

                return true;
            }

            public static void Postfix(SkillRecord __instance, float xp, int __state)
            {
                if (xp <= 0f || __instance == null || __instance.levelInt <= __state)
                {
                    return;
                }

                Pawn pawn = SkillPawn(__instance);
                pawn?.TryGetComp<PeskyPersonae.Needs.CompPersonaFrame>()
                    ?.TryAddFieldTelemetryBurst(PeskyPersonae.Production.TelemetryBurstKind.SkillLevelUp);
            }
        }

        [HarmonyPatch(typeof(Pawn_RecordsTracker), nameof(Pawn_RecordsTracker.Increment))]
        public static class Patch_Pawn_RecordsTracker_Increment_Telemetry
        {
            public static void Postfix(Pawn_RecordsTracker __instance, RecordDef def)
            {
                if (__instance == null || def == null)
                {
                    return;
                }

                if (def != RecordDefOf.KillsHumanlikes
                    && def != RecordDefOf.KillsMechanoids
                    && def != RecordDefOf.ShotsFired
                    && def != RecordDefOf.OperationsPerformed)
                {
                    return;
                }

                Faction playerFaction = Faction.OfPlayerSilentFail;
                Pawn pawn = RecordsPawn(__instance);
                if (pawn == null || pawn.Dead || playerFaction == null || pawn.Faction != playerFaction)
                {
                    return;
                }

                PeskyPersonae.Needs.CompPersonaFrame comp = pawn.TryGetComp<PeskyPersonae.Needs.CompPersonaFrame>();
                if (comp == null)
                {
                    return;
                }

                if (def == RecordDefOf.KillsHumanlikes || def == RecordDefOf.KillsMechanoids)
                {
                    comp.RecordCombatActivity();
                    comp.TryAddFieldTelemetryBurst(PeskyPersonae.Production.TelemetryBurstKind.HostileKill);
                }
                else if (def == RecordDefOf.ShotsFired)
                {
                    comp.RecordCombatActivity();
                }
                else if (def == RecordDefOf.OperationsPerformed)
                {
                    comp.TryAddFieldTelemetryBurst(PeskyPersonae.Production.TelemetryBurstKind.TechnicalOperation);
                }
            }
        }

        [HarmonyPatch(typeof(SkillRecord), nameof(SkillRecord.Level), MethodType.Setter)]
        public static class Patch_SkillRecord_SetLevel
        {
            public static void Prefix(SkillRecord __instance, ref int value)
            {
                Pawn pawn = SkillPawn(__instance);
                if (PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext))
                {
                    value = PersonaTierMetrics.ClampSkillLevel(value, ext.maxSkillLevel);
                }
            }
        }

        [HarmonyPatch(typeof(SkillRecord), nameof(SkillRecord.GetLevel))]
        public static class Patch_SkillRecord_GetLevel
        {
            public static void Postfix(SkillRecord __instance, ref int __result)
            {
                Pawn pawn = SkillPawn(__instance);
                if (PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext))
                {
                    __result = PersonaTierMetrics.ClampSkillLevel(__result, ext.maxSkillLevel);
                }
            }
        }

        [HarmonyPatch(typeof(CompUseEffect_InstallImplantMechlink), nameof(CompUseEffect_InstallImplantMechlink.CanBeUsedBy))]
        public static class Patch_Mechlink_CanBeUsedBy
        {
            public static void Postfix(Pawn p, ref AcceptanceReport __result)
            {
                if (__result.Accepted && !PersonaUtility.CanInstallMechlink(p))
                {
                    __result = new AcceptanceReport("PP_MechlinkRestricted".Translate());
                }
            }
        }

        [HarmonyPatch(typeof(CompUseEffect_InstallImplant), nameof(CompUseEffect_InstallImplant.CanBeUsedBy))]
        public static class Patch_InstallImplant_CanBeUsedBy
        {
            public static void Postfix(CompUseEffect_InstallImplant __instance, Pawn p, ref AcceptanceReport __result)
            {
                if (!__result.Accepted || p == null || !PersonaUtility.HasMechanicalPhysiology(p))
                {
                    return;
                }

                if (PersonaUtility.IsMechanitorImplant(__instance))
                {
                    if (!PersonaUtility.CanInstallMechlink(p))
                    {
                        __result = new AcceptanceReport("PP_MechlinkRestricted".Translate());
                    }
                    return;
                }

                HediffDef hediff = __instance?.Props?.hediffDef;
                if (hediff != null && !PersonaHediffPolicy.IsAllowedMechanicalHediffDef(hediff))
                {
                    __result = new AcceptanceReport("PP_OrganicImplantRestricted".Translate());
                }
            }
        }

        [HarmonyPatch(typeof(Recipe_Surgery), nameof(Recipe_Surgery.AvailableOnNow))]
        public static class Patch_Recipe_Surgery_AvailableOnNow
        {
            public static void Postfix(Recipe_Surgery __instance, Thing thing, ref bool __result)
            {
                if (!__result || !(thing is Pawn pawn))
                {
                    return;
                }

                bool isPersona = PersonaUtility.HasMechanicalPhysiology(pawn);
                bool isPersonaSurgery = PersonaUtility.IsAllowedPersonaSurgery(__instance?.recipe);
                if (isPersona != isPersonaSurgery)
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(ITab_Pawn_Social), nameof(ITab_Pawn_Social.IsVisible), MethodType.Getter)]
        public static class Patch_ITab_Pawn_Social_IsVisible
        {
            public static void Postfix(ITab_Pawn_Social __instance, ref bool __result)
            {
                Pawn pawn = SocialTabSelPawnGetter?.Invoke(__instance);
                if (pawn != null && PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext))
                {
                    __result = PersonaUtility.ShouldShowSocialTab(ext);
                }
            }
        }

        [HarmonyPatch(typeof(SocialInteractionUtility), nameof(SocialInteractionUtility.CanReceiveRandomInteraction))]
        public static class Patch_SocialInteraction_CanReceiveRandom
        {
            public static void Postfix([HarmonyArgument(0)] Pawn pawn, ref bool __result)
            {
                if (__result
                    && PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext)
                    && !PersonaUtility.CanParticipateInRandomSocial(ext))
                {
                    __result = false;
                }
            }
        }
    }
}
