using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using PeskyPersonae.Archivium;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using PeskyPersonae.Production;
using RimWorld;
using Verse;

namespace PeskyPersonae.HarmonyPatches
{
    public static class HarmonyPatches_Production
    {
        public static bool SanitizeSalvageBillFilter(
            Bill bill,
            SpecialThingFilterDef colonistFilter = null,
            SpecialThingFilterDef slaveFilter = null,
            SpecialThingFilterDef strangerFilter = null,
            SpecialThingFilterDef mechFriendlyFilter = null,
            SpecialThingFilterDef mechEnemyFilter = null)
        {
            ThingFilter filter = bill?.ingredientFilter;
            if (filter == null || bill.recipe?.defName != "PP_Salvage_Persona")
            {
                return false;
            }

            colonistFilter ??= DefDatabase<SpecialThingFilterDef>.GetNamedSilentFail("AllowCorpsesColonist");
            slaveFilter ??= DefDatabase<SpecialThingFilterDef>.GetNamedSilentFail("AllowCorpsesSlave");
            strangerFilter ??= DefDatabase<SpecialThingFilterDef>.GetNamedSilentFail("AllowCorpsesStranger");
            mechFriendlyFilter ??= DefDatabase<SpecialThingFilterDef>.GetNamedSilentFail("AllowCorpsesMechFriendly");
            mechEnemyFilter ??= DefDatabase<SpecialThingFilterDef>.GetNamedSilentFail("AllowCorpsesMechEnemy");

            bool changed = false;

            // Heal legacy saved salvage bills whose hidden humanlike/mech corpse special filters defaulted to disallowed.
            if (colonistFilter != null && strangerFilter != null
                && !filter.Allows(colonistFilter) && !filter.Allows(strangerFilter))
            {
                filter.SetAllow(colonistFilter, allow: true);
                filter.SetAllow(strangerFilter, allow: true);
                if (slaveFilter != null)
                {
                    filter.SetAllow(slaveFilter, allow: true);
                }
                changed = true;
            }

            if (mechFriendlyFilter != null && mechEnemyFilter != null
                && !filter.Allows(mechFriendlyFilter) && !filter.Allows(mechEnemyFilter))
            {
                filter.SetAllow(mechFriendlyFilter, allow: true);
                filter.SetAllow(mechEnemyFilter, allow: true);
                changed = true;
            }

            return changed;
        }

        [HarmonyPatch(typeof(Bill), nameof(Bill.ExposeData))]
        public static class Patch_Bill_ExposeData_SanitizeSalvageFilter
        {
            public static void Postfix(Bill __instance)
            {
                if (Scribe.mode == LoadSaveMode.PostLoadInit)
                {
                    SanitizeSalvageBillFilter(__instance);
                }
            }
        }

        [HarmonyPatch(typeof(BillUtility), nameof(BillUtility.MakeNewBill))]
        public static class Patch_BillUtility_MakeNewBill
        {
            public static bool Prefix(RecipeDef recipe, Precept_ThingStyle precept, ref Bill __result)
            {
                if (recipe != null && recipe.HasModExtension<PersonaGestationExtension>())
                {
                    __result = new Bill_PersonaGestator(recipe, precept);
                    return false;
                }
                return true;
            }
        }

        private static Pawn TryGetCorpseInnerPawn(Corpse corpse)
        {
            ThingOwner held = corpse?.GetDirectlyHeldThings();
            return held != null && held.Count > 0 ? corpse.InnerPawn : null;
        }

        public static int ResolveCorpseFrameTier(Corpse corpse)
        {
            if (corpse == null)
            {
                return 1;
            }

            Pawn inner = TryGetCorpseInnerPawn(corpse);
            if (inner != null && PersonaUtility.TryGetTierExtension(inner, out PersonaTierExtension ext))
            {
                return (int)ext.TierKind;
            }

            string defName = corpse.def?.defName;
            switch (defName)
            {
                case "Corpse_PP_Frame_T1_Classifier":
                    return 1;
                case "Corpse_PP_Frame_T2_Emulator":
                    return 2;
                case "Corpse_PP_Frame_T3_Subpersona":
                    return 3;
                case "Corpse_PP_Frame_T4_Persona":
                    return 4;
                default:
                    return 1;
            }
        }

        public static List<ThingDefCountClass> GetDefaultCorpseSalvageForTier(int frameTier)
        {
            var result = new List<ThingDefCountClass>();
            switch (frameTier)
            {
                case 2:
                    if (ThingDefOf.Steel != null) result.Add(new ThingDefCountClass(ThingDefOf.Steel, 40));
                    if (ThingDefOf.Plasteel != null) result.Add(new ThingDefCountClass(ThingDefOf.Plasteel, 15));
                    if (ThingDefOf.ComponentIndustrial != null) result.Add(new ThingDefCountClass(ThingDefOf.ComponentIndustrial, 2));
                    break;
                case 3:
                    if (ThingDefOf.Steel != null) result.Add(new ThingDefCountClass(ThingDefOf.Steel, 35));
                    if (ThingDefOf.Plasteel != null) result.Add(new ThingDefCountClass(ThingDefOf.Plasteel, 30));
                    if (ThingDefOf.ComponentIndustrial != null) result.Add(new ThingDefCountClass(ThingDefOf.ComponentIndustrial, 2));
                    if (ThingDefOf.ComponentSpacer != null) result.Add(new ThingDefCountClass(ThingDefOf.ComponentSpacer, 1));
                    break;
                case 4:
                    if (ThingDefOf.Plasteel != null) result.Add(new ThingDefCountClass(ThingDefOf.Plasteel, 55));
                    if (ThingDefOf.Gold != null) result.Add(new ThingDefCountClass(ThingDefOf.Gold, 20));
                    if (ThingDefOf.ComponentSpacer != null) result.Add(new ThingDefCountClass(ThingDefOf.ComponentSpacer, 2));
                    break;
                default:
                    if (ThingDefOf.Steel != null) result.Add(new ThingDefCountClass(ThingDefOf.Steel, 35));
                    if (ThingDefOf.Plasteel != null) result.Add(new ThingDefCountClass(ThingDefOf.Plasteel, 5));
                    if (ThingDefOf.ComponentIndustrial != null) result.Add(new ThingDefCountClass(ThingDefOf.ComponentIndustrial, 2));
                    break;
            }

            return result;
        }

        public static List<ThingDefCountClass> GetCorpseSalvageDefCounts(Corpse corpse)
        {
            List<ThingDefCountClass> xmlProducts = TryGetCorpseInnerPawn(corpse)?.def?.butcherProducts;
            if (xmlProducts != null && xmlProducts.Count > 0)
            {
                var copy = new List<ThingDefCountClass>(xmlProducts.Count);
                for (int i = 0; i < xmlProducts.Count; i++)
                {
                    ThingDefCountClass entry = xmlProducts[i];
                    if (entry?.thingDef != null && entry.count > 0)
                    {
                        copy.Add(new ThingDefCountClass(entry.thingDef, entry.count));
                    }
                }

                if (copy.Count > 0)
                {
                    return copy;
                }
            }

            return GetDefaultCorpseSalvageForTier(ResolveCorpseFrameTier(corpse));
        }

        private static List<Thing> MakeCorpseSalvageProducts(List<Thing> ingredients, Pawn worker)
        {
            var products = new List<Thing>();
            if (ingredients == null)
            {
                return products;
            }

            for (int i = 0; i < ingredients.Count; i++)
            {
                if (!(ingredients[i] is Corpse corpse))
                {
                    continue;
                }

                List<ThingDefCountClass> yields = GetCorpseSalvageDefCounts(corpse);
                products.AddRange(PersonaNpcCoreSalvageUtility.MakeThingsFromCounts(yields));

                Pawn innerPawn = TryGetCorpseInnerPawn(corpse);
                if (innerPawn != null)
                {
                    products.AddRange(PersonaNpcCoreSalvageUtility.ResolveCorpseCoreSalvage(innerPawn, worker));
                }
            }

            return products;
        }

        [HarmonyPatch(typeof(GenRecipe), nameof(GenRecipe.MakeRecipeProducts))]
        public static class Patch_GenRecipe_MakeRecipeProducts
        {
            public static void Postfix(
                ref IEnumerable<Thing> __result,
                RecipeDef recipeDef,
                Pawn worker,
                List<Thing> ingredients,
                IBillGiver billGiver)
            {
                if (recipeDef == null)
                {
                    return;
                }

                if (recipeDef.defName == "PP_Salvage_Persona")
                {
                    __result = MakeCorpseSalvageProducts(ingredients, worker);
                    return;
                }

                PersonaAssemblyExtension assemblyExt = recipeDef.GetModExtension<PersonaAssemblyExtension>();
                if (assemblyExt != null)
                {
                    RecipeWorker_AssemblePersona.SpawnAssembledPersonae(assemblyExt, worker, ingredients, billGiver);
                    __result = Enumerable.Empty<Thing>();
                    return;
                }

                PersonaWasteExtension wasteExt = recipeDef.GetModExtension<PersonaWasteExtension>();
                if (wasteExt != null && wasteExt.wastepacksProduced > 0 && billGiver is Thing benchThing)
                {
                    PersonaWasteUtility.EmitWastepacks(benchThing, wasteExt.wastepacksProduced);
                }
            }
        }

        [HarmonyPatch(typeof(HealthAIUtility), nameof(HealthAIUtility.ShouldBeTendedNowByPlayer))]
        public static class Patch_HealthAI_ShouldBeTendedNowByPlayer
        {
            public static void Postfix(Pawn pawn, ref bool __result)
            {
                if (__result && PersonaUtility.IsPersonaPawn(pawn))
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(HealthAIUtility), nameof(HealthAIUtility.ShouldBeTendedNowByPlayerUrgent))]
        public static class Patch_HealthAI_ShouldBeTendedNowByPlayerUrgent
        {
            public static void Postfix(Pawn pawn, ref bool __result)
            {
                if (__result && PersonaUtility.IsPersonaPawn(pawn))
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(HealthAIUtility), nameof(HealthAIUtility.ShouldSeekMedicalRest))]
        public static class Patch_HealthAI_ShouldSeekMedicalRest
        {
            public static void Postfix(Pawn pawn, ref bool __result)
            {
                if (__result && PersonaUtility.IsPersonaPawn(pawn) && !HealthAIUtility.ShouldHaveSurgeryDoneNow(pawn))
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(HealthAIUtility), nameof(HealthAIUtility.ShouldSeekMedicalRestUrgent))]
        public static class Patch_HealthAI_ShouldSeekMedicalRestUrgent
        {
            public static void Postfix(Pawn pawn, ref bool __result)
            {
                if (__result && PersonaUtility.IsPersonaPawn(pawn) && !HealthAIUtility.ShouldHaveSurgeryDoneNow(pawn))
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(HealthAIUtility), nameof(HealthAIUtility.WantsToBeRescued))]
        public static class Patch_HealthAI_WantsToBeRescued
        {
            public static void Postfix(Pawn pawn, ref bool __result)
            {
                if (!__result || pawn == null || !PersonaUtility.IsPersonaPawn(pawn))
                {
                    return;
                }

                if (PersonaChargerUtility.IsStandingOnCharger(pawn, requirePowered: false)
                    || WorkGiver_CarryDormantPersonaToCharger.IsPowerDormant(pawn))
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(RestUtility), nameof(RestUtility.CanUseBedNow))]
        public static class Patch_RestUtility_CanUseBedNow
        {
            public static void Postfix(Thing bedThing, Pawn sleeper, ref bool __result)
            {
                if (!__result
                    || sleeper == null
                    || !(bedThing is Building_Bed bed)
                    || bed.Medical
                    || !PersonaUtility.IsPersonaPawn(sleeper))
                {
                    return;
                }

                if (PersonaChargerUtility.IsStandingOnCharger(sleeper, requirePowered: false)
                    || WorkGiver_CarryDormantPersonaToCharger.IsPowerDormant(sleeper))
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(HealthCardUtility), "DrawOverviewTab")]
        public static class Patch_HealthCardUtility_DrawOverviewTab
        {
            private static readonly AccessTools.FieldRef<Pawn_WorkSettings, Pawn> WorkSettingsPawn =
                AccessTools.FieldRefAccess<Pawn_WorkSettings, Pawn>("pawn");

            private static readonly MethodInfo WorkTypeIsDisabledMethod =
                AccessTools.Method(typeof(Pawn), nameof(Pawn.WorkTypeIsDisabled), new[] { typeof(WorkTypeDef) });

            private static readonly MethodInfo GetPriorityMethod =
                AccessTools.Method(typeof(Pawn_WorkSettings), nameof(Pawn_WorkSettings.GetPriority), new[] { typeof(WorkTypeDef) });

            private static readonly MethodInfo SelfTendDisabledHelper =
                AccessTools.Method(typeof(Patch_HealthCardUtility_DrawOverviewTab), nameof(IsSelfTendWorkDisabled));

            private static readonly MethodInfo SelfTendPriorityHelper =
                AccessTools.Method(typeof(Patch_HealthCardUtility_DrawOverviewTab), nameof(GetSelfTendWorkPriority));

            public static bool IsSelfTendWorkDisabled(Pawn pawn, WorkTypeDef workType)
            {
                if (pawn != null && PersonaUtility.IsPersonaPawn(pawn))
                {
                    return false;
                }

                return pawn != null && pawn.WorkTypeIsDisabled(workType);
            }

            public static int GetSelfTendWorkPriority(Pawn_WorkSettings workSettings, WorkTypeDef workType)
            {
                if (workSettings == null)
                {
                    return 0;
                }

                Pawn pawn = WorkSettingsPawn(workSettings);
                if (pawn != null && PersonaUtility.IsPersonaPawn(pawn))
                {
                    return 1;
                }

                return workSettings.GetPriority(workType);
            }

            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                foreach (CodeInstruction instruction in instructions)
                {
                    if (instruction.Calls(WorkTypeIsDisabledMethod))
                    {
                        yield return new CodeInstruction(OpCodes.Call, SelfTendDisabledHelper)
                        {
                            labels = instruction.labels,
                            blocks = instruction.blocks
                        };
                        continue;
                    }

                    if (instruction.Calls(GetPriorityMethod))
                    {
                        yield return new CodeInstruction(OpCodes.Call, SelfTendPriorityHelper)
                        {
                            labels = instruction.labels,
                            blocks = instruction.blocks
                        };
                        continue;
                    }

                    yield return instruction;
                }
            }
        }
    }
}
