using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using PeskyPersonae.Core;
using PeskyPersonae.Health;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace PeskyPersonae.HarmonyPatches
{
    public static class HarmonyPatches_MechanicalPhysiology
    {
        private static readonly AccessTools.FieldRef<Pawn_HealthTracker, Pawn> HealthPawn =
            AccessTools.FieldRefAccess<Pawn_HealthTracker, Pawn>("pawn");

        private static readonly AccessTools.FieldRef<Pawn_DrugPolicyTracker, Pawn> DrugTrackerPawn =
            AccessTools.FieldRefAccess<Pawn_DrugPolicyTracker, Pawn>("pawn");

        private static readonly AccessTools.FieldRef<Pawn_ApparelTracker, Pawn> ApparelTrackerPawn =
            AccessTools.FieldRefAccess<Pawn_ApparelTracker, Pawn>("pawn");

        private static readonly AccessTools.FieldRef<Apparel, bool> ApparelWornByCorpse =
            AccessTools.FieldRefAccess<Apparel, bool>("wornByCorpseInt");

        [HarmonyPatch(
            typeof(Pawn_HealthTracker),
            nameof(Pawn_HealthTracker.AddHediff),
            new[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
        public static class Patch_Pawn_HealthTracker_AddHediff
        {
            [HarmonyPriority(Priority.First)]
            public static bool Prefix(Pawn_HealthTracker __instance, Hediff hediff, DamageInfo? dinfo)
            {
                Pawn pawn = HealthPawn(__instance);
                bool isGenerating = pawn != null && PawnGenerator.IsBeingGenerated(pawn);
                return PersonaHediffPolicy.CanApplyHediff(pawn, hediff, dinfo, isGenerating);
            }
        }

        [HarmonyPatch(typeof(CompBiosculpterPod), nameof(CompBiosculpterPod.CannotUseNowPawnReason))]
        public static class Patch_CompBiosculpterPod_CannotUseNowPawnReason
        {
            public static void Postfix(Pawn p, ref string __result)
            {
                if (string.IsNullOrEmpty(__result) && PersonaUtility.HasMechanicalPhysiology(p))
                {
                    __result = "PP_BioMachineRejectPersona".Translate();
                }
            }
        }

        [HarmonyPatch(typeof(Building_SubcoreScanner), nameof(Building_SubcoreScanner.CanAcceptPawn))]
        public static class Patch_Building_SubcoreScanner_CanAcceptPawn
        {
            public static void Postfix(Pawn selPawn, ref AcceptanceReport __result)
            {
                if (__result.Accepted && PersonaUtility.HasMechanicalPhysiology(selPawn))
                {
                    __result = new AcceptanceReport("PP_BioMachineRejectPersona".Translate());
                }
            }
        }

        [HarmonyPatch(typeof(Building_GrowthVat), nameof(Building_GrowthVat.CanAcceptPawn))]
        public static class Patch_Building_GrowthVat_CanAcceptPawn
        {
            public static void Postfix(Pawn pawn, ref AcceptanceReport __result)
            {
                if (__result.Accepted && PersonaUtility.HasMechanicalPhysiology(pawn))
                {
                    __result = new AcceptanceReport("PP_BioMachineRejectPersona".Translate());
                }
            }
        }

        [HarmonyPatch(typeof(MetalhorrorUtility), nameof(MetalhorrorUtility.CanBeInfected))]
        public static class Patch_MetalhorrorUtility_CanBeInfected
        {
            public static void Postfix(Pawn pawn, ref bool __result)
            {
                if (__result && PersonaUtility.HasMechanicalPhysiology(pawn))
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(MutantUtility), nameof(MutantUtility.SetFreshPawnAsMutant))]
        public static class Patch_MutantUtility_SetFreshPawnAsMutant
        {
            public static bool Prefix(Pawn pawn)
            {
                return !PersonaUtility.HasMechanicalPhysiology(pawn);
            }
        }

        [HarmonyPatch(typeof(MutantUtility), nameof(MutantUtility.SetPawnAsMutantInstantly))]
        public static class Patch_MutantUtility_SetPawnAsMutantInstantly
        {
            public static bool Prefix(Pawn pawn)
            {
                return !PersonaUtility.HasMechanicalPhysiology(pawn);
            }
        }

        [HarmonyPatch(typeof(Pawn_DrugPolicyTracker), nameof(Pawn_DrugPolicyTracker.AllowedToTakeScheduledEver))]
        public static class Patch_DrugPolicy_AllowedToTakeScheduledEver
        {
            public static void Postfix(Pawn_DrugPolicyTracker __instance, ref bool __result)
            {
                if (__result && PersonaUtility.HasMechanicalPhysiology(DrugTrackerPawn(__instance)))
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(Pawn_DrugPolicyTracker), nameof(Pawn_DrugPolicyTracker.AllowedToTakeToInventory))]
        public static class Patch_DrugPolicy_AllowedToTakeToInventory
        {
            public static void Postfix(Pawn_DrugPolicyTracker __instance, ref bool __result)
            {
                if (__result && PersonaUtility.HasMechanicalPhysiology(DrugTrackerPawn(__instance)))
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(JobGiver_TakeCombatEnhancingDrug), "TryGiveJob")]
        public static class Patch_JobGiver_TakeCombatEnhancingDrug_TryGiveJob
        {
            public static bool Prefix(Pawn pawn, ref Job __result)
            {
                if (PersonaUtility.HasMechanicalPhysiology(pawn))
                {
                    __result = null;
                    return false;
                }

                return true;
            }
        }

        public static bool IsMechanicalPersonaCorpse(Thing thing)
        {
            if (!(thing is Corpse corpse))
            {
                return false;
            }

            ThingOwner held = corpse.GetDirectlyHeldThings();
            Pawn inner = held != null && held.Count > 0 ? corpse.InnerPawn : null;
            if (inner != null && PersonaUtility.HasMechanicalPhysiology(inner))
            {
                return true;
            }

            return HarmonyPatches_Performance.IsPersonaCorpseDef(corpse.def);
        }

        [HarmonyPatch(typeof(Designator_ExtractSkull), nameof(Designator_ExtractSkull.CanDesignateThing))]
        public static class Patch_Designator_ExtractSkull_CanDesignateThing
        {
            public static void Postfix(Thing t, ref AcceptanceReport __result)
            {
                if (__result.Accepted && IsMechanicalPersonaCorpse(t))
                {
                    __result = AcceptanceReport.WasRejected;
                }
            }
        }

        [HarmonyPatch(typeof(WorkGiver_ExtractSkull), nameof(WorkGiver_ExtractSkull.HasJobOnThing))]
        public static class Patch_WorkGiver_ExtractSkull_HasJobOnThing
        {
            public static void Postfix(Thing t, ref bool __result)
            {
                if (__result && IsMechanicalPersonaCorpse(t))
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(Apparel), nameof(Apparel.Notify_PawnKilled))]
        public static class Patch_Apparel_Notify_PawnKilled
        {
            public static void Prefix(Apparel __instance, out bool __state)
            {
                __state = __instance != null && ApparelWornByCorpse(__instance);
            }

            public static void Postfix(Apparel __instance, bool __state)
            {
                if (!__state
                    && __instance != null
                    && PersonaUtility.HasMechanicalPhysiology(__instance.Wearer))
                {
                    ApparelWornByCorpse(__instance) = false;
                }
            }
        }

        [HarmonyPatch(
            typeof(EquipmentUtility),
            nameof(EquipmentUtility.CanEquip),
            new[] { typeof(Thing), typeof(Pawn), typeof(string), typeof(bool) },
            new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out, ArgumentType.Normal })]
        public static class Patch_EquipmentUtility_CanEquip
        {
            public static void Postfix(Thing thing, Pawn pawn, ref string cantReason, ref bool __result)
            {
                if (!__result || !(thing is Apparel apparel))
                {
                    return;
                }

                if (PersonaAugmentUtility.IsApparelBlockedByAugments(pawn, apparel.def, out Hediff blocker))
                {
                    cantReason = "PP_ApparelBlockedByAugment".Translate(blocker.Label);
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(JobGiver_OptimizeApparel), nameof(JobGiver_OptimizeApparel.ApparelScoreGain))]
        public static class Patch_JobGiver_OptimizeApparel_ApparelScoreGain
        {
            public static bool Prefix(Pawn pawn, Apparel ap, ref float __result)
            {
                if (ap != null && PersonaAugmentUtility.IsApparelBlockedByAugments(pawn, ap.def, out _))
                {
                    __result = -1000f;
                    return false;
                }

                return true;
            }
        }

        [HarmonyPatch(typeof(Pawn_ApparelTracker), nameof(Pawn_ApparelTracker.Wear))]
        public static class Patch_Pawn_ApparelTracker_Wear
        {
            public static bool Prefix(Pawn_ApparelTracker __instance, Apparel newApparel)
            {
                if (newApparel == null || __instance == null)
                {
                    return true;
                }

                Pawn pawn = ApparelTrackerPawn(__instance);
                return !PersonaAugmentUtility.IsApparelBlockedByAugments(pawn, newApparel.def, out _);
            }
        }

        [HarmonyPatch(
            typeof(Verb_ShootBeam),
            "ApplyDamage",
            new[] { typeof(Thing), typeof(IntVec3), typeof(float) })]
        public static class Patch_Verb_ShootBeam_ApplyDamage
        {
            private static readonly MethodInfo EquipmentSourceGetter =
                AccessTools.PropertyGetter(typeof(Verb), nameof(Verb.EquipmentSource));

            private static readonly FieldInfo ThingDefField =
                AccessTools.Field(typeof(Thing), nameof(Thing.def));

            private static readonly MethodInfo SafeEquipmentSourceDefHelper =
                AccessTools.Method(typeof(Patch_Verb_ShootBeam_ApplyDamage), nameof(SafeGetEquipmentSourceDef));

            public static ThingDef SafeGetEquipmentSourceDef(Verb verb)
            {
                return verb?.EquipmentSource?.def;
            }

            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var list = new List<CodeInstruction>(instructions);
                for (int i = 0; i < list.Count; i++)
                {
                    if (i + 1 < list.Count
                        && list[i].Calls(EquipmentSourceGetter)
                        && list[i + 1].LoadsField(ThingDefField))
                    {
                        var replacement = new CodeInstruction(OpCodes.Call, SafeEquipmentSourceDefHelper);
                        replacement.labels.AddRange(list[i].labels);
                        replacement.blocks.AddRange(list[i].blocks);
                        if (list[i + 1].labels.Count > 0)
                        {
                            replacement.labels.AddRange(list[i + 1].labels);
                        }
                        if (list[i + 1].blocks.Count > 0)
                        {
                            replacement.blocks.AddRange(list[i + 1].blocks);
                        }

                        yield return replacement;
                        i++;
                        continue;
                    }

                    yield return list[i];
                }
            }
        }

        [HarmonyPatch(typeof(Ability), nameof(Ability.Casting), MethodType.Getter)]
        public static class Patch_Ability_Casting
        {
            public static void Postfix(Ability __instance, ref bool __result)
            {
                if (!__result
                    && __instance?.verb is Verb_AbilityShootBeam beam
                    && (beam.Bursting || beam.state == VerbState.Bursting))
                {
                    __result = true;
                }
            }
        }

        [HarmonyPatch(typeof(ThoughtWorker_WantToSleepWithSpouseOrLover), "CurrentStateInternal")]
        public static class Patch_ThoughtWorker_WantToSleepWithSpouseOrLover
        {
            public static void Postfix(Pawn p, ref ThoughtState __result)
            {
                if (!__result.Active || p == null)
                {
                    return;
                }

                if (PersonaUtility.HasMechanicalPhysiology(p))
                {
                    __result = ThoughtState.Inactive;
                    return;
                }

                List<DirectPawnRelation> partners = LovePartnerRelationUtility.ExistingLovePartners(p, allowDead: false);
                if (partners.NullOrEmpty())
                {
                    return;
                }

                bool hasPersonaPartner = false;
                for (int i = 0; i < partners.Count; i++)
                {
                    if (PersonaUtility.HasMechanicalPhysiology(partners[i]?.otherPawn))
                    {
                        hasPersonaPartner = true;
                        break;
                    }
                }

                if (!hasPersonaPartner)
                {
                    return;
                }

                bool isSlave = p.IsSlaveOfColony;
                for (int i = 0; i < partners.Count; i++)
                {
                    Pawn other = partners[i]?.otherPawn;
                    if (other == null
                        || !other.IsColonist
                        || other.IsWorldPawn()
                        || other.relations == null
                        || !other.relations.everSeenByPlayer
                        || isSlave != other.IsSlaveOfColony)
                    {
                        continue;
                    }

                    if (PersonaUtility.HasMechanicalPhysiology(other))
                    {
                        continue;
                    }

                    if (p.ownership?.OwnedBed != null && p.ownership.OwnedBed == other.ownership?.OwnedBed)
                    {
                        return;
                    }

                    if (p.ownership?.OwnedRoom != null && p.ownership.OwnedRoom == other.ownership?.OwnedRoom)
                    {
                        return;
                    }

                    HistoryEventDef evtDef = partners[i].def == PawnRelationDefOf.Spouse
                        ? HistoryEventDefOf.SharedBed_Spouse
                        : HistoryEventDefOf.SharedBed_NonSpouse;
                    if (new HistoryEvent(evtDef, p.Named(HistoryEventArgsNames.Doer)).DoerWillingToDo())
                    {
                        return;
                    }
                }

                __result = ThoughtState.Inactive;
            }
        }
    }
}
