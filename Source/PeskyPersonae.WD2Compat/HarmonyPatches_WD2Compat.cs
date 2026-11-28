using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using TSA_WorldDomination;
using UnityEngine;
using Verse;

namespace PeskyPersonae.WD2Compat
{
    [StaticConstructorOnStartup]
    public static class HarmonyPatches_WD2Compat
    {
        private const string HarmonyId = "pesky.personae.wd2compat";
        private static readonly object CachedProductionEfficiencyKind = ResolveProductionEfficiencyKind();

        private static object ResolveProductionEfficiencyKind()
        {
            Type benefitKindType = AccessTools.TypeByName("TSA_WorldDomination.UpgradeBenefitKind");
            return benefitKindType != null && benefitKindType.IsEnum
                ? Enum.Parse(benefitKindType, "ProductionEfficiency")
                : null;
        }

        static HarmonyPatches_WD2Compat()
        {
            try
            {
                var harmony = new Harmony(HarmonyId);

                // 1. Append Amalgamator bonus inorganic resources to item-producing outposts.
                MethodInfo getDeliveryItems = AccessTools.Method(
                    typeof(Outpost_Production),
                    nameof(Outpost_Production.GetCurrentDeliveryItems),
                    new[] { typeof(WorldObject_WD_Outpost), typeof(float?) });
                if (getDeliveryItems != null)
                {
                    harmony.Patch(
                        getDeliveryItems,
                        postfix: new HarmonyMethod(typeof(HarmonyPatches_WD2Compat), nameof(Postfix_GetCurrentDeliveryItems)));
                }

                // 2. Offset local power demand on outposts equipped with self-powered Amalgamator upgrades.
                MethodInfo getPowerDemand = AccessTools.Method(
                    typeof(OutpostPowerGrid),
                    nameof(OutpostPowerGrid.GetPowerDemandWatts),
                    new[] { typeof(WorldObject_WD_Outpost) });
                if (getPowerDemand != null)
                {
                    harmony.Patch(
                        getPowerDemand,
                        postfix: new HarmonyMethod(typeof(HarmonyPatches_WD2Compat), nameof(Postfix_GetPowerDemandWatts)));
                }

                // 3. Skip WD2's generic item-production gizmo on Personae Factory outposts (replaced by custom tier/redirect gizmos).
                MethodInfo getProdGizmos = AccessTools.Method(
                    typeof(Outpost_Production),
                    nameof(Outpost_Production.GetGizmos),
                    new[] { typeof(WorldObject_WD_Outpost) });
                if (getProdGizmos != null)
                {
                    harmony.Patch(
                        getProdGizmos,
                        prefix: new HarmonyMethod(typeof(HarmonyPatches_WD2Compat), nameof(Prefix_OutpostProduction_GetGizmos)));
                }

                // 4. Populate WD2 Overview & Stats tab production status for Personae Factory outposts.
                MethodInfo buildProdStatus = AccessTools.Method(
                    typeof(WorldObject_WD_Outpost),
                    nameof(WorldObject_WD_Outpost.BuildProductionStatus));
                if (buildProdStatus != null)
                {
                    harmony.Patch(
                        buildProdStatus,
                        prefix: new HarmonyMethod(typeof(HarmonyPatches_WD2Compat), nameof(Prefix_BuildProductionStatus)));
                }

                // 5. Append Personae Factory status and Amalgamator biome-spread progress to outpost inspect text.
                MethodInfo getInspect = AccessTools.Method(
                    typeof(WorldObject_WD_Outpost),
                    nameof(WorldObject_WD_Outpost.GetInspectString));
                if (getInspect != null)
                {
                    harmony.Patch(
                        getInspect,
                        postfix: new HarmonyMethod(typeof(HarmonyPatches_WD2Compat), nameof(Postfix_GetInspectString)));
                }

                // 6. Add dev gizmo to advance Amalgamator biome spread on any upgraded outpost.
                MethodInfo getOutpostGizmos = AccessTools.Method(
                    typeof(WorldObject_WD_Outpost),
                    nameof(WorldObject_WD_Outpost.GetGizmos));
                if (getOutpostGizmos != null)
                {
                    harmony.Patch(
                        getOutpostGizmos,
                        postfix: new HarmonyMethod(typeof(HarmonyPatches_WD2Compat), nameof(Postfix_OutpostGetGizmos)));
                }

                // 7. Fix WD2's OutpostUpgradeDef.AppliesToOutpost hardcoding productionEfficiencyBonus > 0 + "All"
                //    to TSA_WD_Outpost_DrugLab only, which hid Amalgamator upgrades on every other outpost type.
                MethodInfo appliesToOutpost = AccessTools.Method(
                    typeof(OutpostUpgradeDef),
                    nameof(OutpostUpgradeDef.AppliesToOutpost),
                    new[] { typeof(string) });
                if (appliesToOutpost != null)
                {
                    harmony.Patch(
                        appliesToOutpost,
                        postfix: new HarmonyMethod(typeof(HarmonyPatches_WD2Compat), nameof(Postfix_AppliesToOutpost)));
                }

                FieldInfo cachedGroupsField = AccessTools.Field(typeof(WITab_Outpost_Upgrades), "UpgradeGroupsByOutpostDef");
                if (cachedGroupsField?.GetValue(null) is System.Collections.IDictionary cachedGroupsDict)
                {
                    cachedGroupsDict.Clear();
                }

                // 8. Surface custom Amalgamator and Personae Factory upgrade effects in WD2's Upgrades tab.
                Type upgradeUiType = AccessTools.TypeByName("TSA_WorldDomination.Outpost_Upgrade_UI");
                if (upgradeUiType != null)
                {
                    MethodInfo countBenefits = AccessTools.Method(upgradeUiType, "CountBenefitLines", new[] { typeof(OutpostUpgradeDef) });
                    if (countBenefits != null)
                    {
                        harmony.Patch(
                            countBenefits,
                            postfix: new HarmonyMethod(typeof(HarmonyPatches_WD2Compat), nameof(Postfix_CountBenefitLines)));
                    }

                    MethodInfo compactSummary = AccessTools.Method(upgradeUiType, "FormatCompactImpactSummary", new[] { typeof(OutpostUpgradeDef) });
                    if (compactSummary != null)
                    {
                        harmony.Patch(
                            compactSummary,
                            postfix: new HarmonyMethod(typeof(HarmonyPatches_WD2Compat), nameof(Postfix_FormatCompactImpactSummary)));
                    }

                    MethodInfo drawBenefits = AccessTools.Method(
                        upgradeUiType,
                        "DrawBenefitLines",
                        new[] { typeof(float), typeof(float), typeof(float), typeof(OutpostUpgradeDef), typeof(bool), typeof(bool), typeof(WorldObject_WD_Outpost) });
                    if (drawBenefits != null)
                    {
                        harmony.Patch(
                            drawBenefits,
                            postfix: new HarmonyMethod(typeof(HarmonyPatches_WD2Compat), nameof(Postfix_DrawBenefitLines)));
                    }

                    Type benefitKindType = AccessTools.TypeByName("TSA_WorldDomination.UpgradeBenefitKind");
                    if (benefitKindType != null)
                    {
                        Type benefitListType = typeof(List<>).MakeGenericType(benefitKindType);
                        MethodInfo collectBenefitKinds = AccessTools.Method(
                            upgradeUiType,
                            "CollectBenefitKinds",
                            new[] { typeof(OutpostUpgradeDef), benefitListType });
                        if (collectBenefitKinds != null)
                        {
                            harmony.Patch(
                                collectBenefitKinds,
                                postfix: new HarmonyMethod(typeof(HarmonyPatches_WD2Compat), nameof(Postfix_CollectBenefitKinds)));
                        }

                        MethodInfo defAffectsBenefit = AccessTools.Method(
                            upgradeUiType,
                            "DefAffectsBenefit",
                            new[] { typeof(OutpostUpgradeDef), benefitKindType });
                        if (defAffectsBenefit != null)
                        {
                            harmony.Patch(
                                defAffectsBenefit,
                                postfix: new HarmonyMethod(typeof(HarmonyPatches_WD2Compat), nameof(Postfix_DefAffectsBenefit)));
                        }
                    }
                }

                Log.Message("[Pesky's Personae] World Domination 2.0 compatibility active.");
            }
            catch (Exception ex)
            {
                Log.Error("[Pesky's Personae] Failed to initialize World Domination 2.0 compatibility: " + ex);
            }
        }

        public static void Postfix_GetCurrentDeliveryItems(WorldObject_WD_Outpost outpost, ref List<ThingDefCountClass> __result)
        {
            if (outpost == null || !PersonaWD2Math.UsesNativeItemDelivery(outpost))
            {
                return;
            }

            OutpostAmalgamatorExtension ext = PersonaWD2Math.GetActiveAmalgamatorExtension(outpost);
            if (ext?.bonusResources == null || ext.bonusResources.Count == 0)
            {
                return;
            }

            if (__result == null || __result.Count == 0)
            {
                return;
            }

            PersonaWD2Math.MergeBonusResourcesInto(__result, ext.bonusResources);
        }

        public static void Postfix_GetPowerDemandWatts(WorldObject_WD_Outpost outpost, ref float __result)
        {
            if (outpost == null || __result <= 0f)
            {
                return;
            }

            OutpostAmalgamatorExtension ext = PersonaWD2Math.GetActiveAmalgamatorExtension(outpost);
            if (ext != null && ext.localPowerOffsetWatts > 0f)
            {
                __result = Mathf.Max(0f, __result - ext.localPowerOffsetWatts);
            }
        }

        public static bool Prefix_OutpostProduction_GetGizmos(WorldObject_WD_Outpost outpost, ref IEnumerable<Gizmo> __result)
        {
            if (outpost is WorldObject_WD_PersonaFactory)
            {
                __result = System.Array.Empty<Gizmo>();
                return false;
            }

            return true;
        }

        public static bool Prefix_BuildProductionStatus(WorldObject_WD_Outpost __instance, out string productLine, out string timeLine)
        {
            if (__instance is WorldObject_WD_PersonaFactory factory)
            {
                productLine = factory.GetFactoryProductLine();
                timeLine = factory.GetFactoryTimeLine();
                return false;
            }

            productLine = null;
            timeLine = null;
            return true;
        }

        public static void Postfix_GetInspectString(WorldObject_WD_Outpost __instance, ref string __result)
        {
            if (__instance == null)
            {
                return;
            }

            if (__instance is WorldObject_WD_PersonaFactory factory)
            {
                string prodLine = factory.GetFactoryProductLine();
                string timeLine = factory.GetFactoryTimeLine();
                string factoryLine = ColoredText.Colorize(
                    "PP_WD2_PersonaFactoryInspect".Translate(prodLine, timeLine),
                    Color.cyan);

                string noneLine = "TSA_WD_Outpost_Inspect_ProducingNone".Translate().ToString();
                if (!string.IsNullOrEmpty(__result) && !string.IsNullOrEmpty(noneLine) && __result.Contains(noneLine))
                {
                    __result = __result.Replace(noneLine, factoryLine);
                }
                else
                {
                    __result = string.IsNullOrEmpty(__result) ? factoryLine : (__result + "\n" + factoryLine);
                }
            }

            string spreadLine = WorldComponent_AmalgamatorBiomeSpread.Get()?.GetInspectLine(__instance);
            if (!string.IsNullOrEmpty(spreadLine))
            {
                __result = string.IsNullOrEmpty(__result)
                    ? spreadLine
                    : (__result + "\n" + ColoredText.Colorize(spreadLine, new Color(0.95f, 0.68f, 0.35f)));
            }
        }

        public static IEnumerable<Gizmo> Postfix_OutpostGetGizmos(IEnumerable<Gizmo> values, WorldObject_WD_Outpost __instance)
        {
            foreach (Gizmo g in values)
            {
                yield return g;
            }

            if (Prefs.DevMode && __instance != null && __instance.Faction == Faction.OfPlayer
                && PersonaWD2Math.GetActiveAmalgamatorExtension(__instance) != null)
            {
                yield return new Command_Action
                {
                    defaultLabel = "DEV: Convert next biome tile",
                    action = () => WorldComponent_AmalgamatorBiomeSpread.Get()?.TryConvertNextTileNow(__instance)
                };
            }
        }

        public static void Postfix_AppliesToOutpost(OutpostUpgradeDef __instance, string worldObjectDefName, ref bool __result)
        {
            if (__result || __instance == null || string.IsNullOrEmpty(worldObjectDefName))
            {
                return;
            }

            if (__instance.GetModExtension<OutpostAmalgamatorExtension>() == null
                && (__instance.defName == null || !__instance.defName.StartsWith("PP_WD_Upgrade_", StringComparison.Ordinal)))
            {
                return;
            }

            string applicability = string.IsNullOrWhiteSpace(__instance.outpostApplicability)
                ? "All"
                : __instance.outpostApplicability.Trim();
            if (applicability.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                __result = true;
            }
        }

        public static void Postfix_CollectBenefitKinds(OutpostUpgradeDef def, System.Collections.IList into)
        {
            if (def == null || into == null || CachedProductionEfficiencyKind == null)
            {
                return;
            }

            if (def.GetModExtension<PersonaFactoryTierUpgradeExtension>() != null
                && !into.Contains(CachedProductionEfficiencyKind))
            {
                into.Add(CachedProductionEfficiencyKind);
            }
        }

        public static void Postfix_DefAffectsBenefit(OutpostUpgradeDef def, object kind, ref bool __result)
        {
            if (__result || def == null || kind == null || CachedProductionEfficiencyKind == null)
            {
                return;
            }

            if (Equals(kind, CachedProductionEfficiencyKind)
                && def.GetModExtension<PersonaFactoryTierUpgradeExtension>() != null)
            {
                __result = true;
            }
        }

        public static void Postfix_CountBenefitLines(OutpostUpgradeDef def, ref int __result)
        {
            if (def == null)
            {
                return;
            }

            OutpostAmalgamatorExtension amalg = def.GetModExtension<OutpostAmalgamatorExtension>();
            if (amalg != null)
            {
                if (amalg.bonusResources != null && amalg.bonusResources.Count > 0)
                {
                    __result++;
                }

                if (amalg.localPowerOffsetWatts > 0f)
                {
                    __result++;
                }

                __result++; // Biome conversion warning/info line
            }

            if (def.GetModExtension<PersonaFactoryTierUpgradeExtension>() != null)
            {
                __result++;
            }
        }

        public static void Postfix_FormatCompactImpactSummary(OutpostUpgradeDef def, ref string __result)
        {
            if (def == null)
            {
                return;
            }

            PersonaFactoryTierUpgradeExtension tierExt = def.GetModExtension<PersonaFactoryTierUpgradeExtension>();
            if (tierExt != null)
            {
                string unlockText = "PP_WD2_UpgradeBenefit_UnlockPersonaTier".Translate(
                    PersonaWD2Math.GetPersonaTierDisplayName(tierExt.unlockedPersonaTier));
                __result = string.IsNullOrEmpty(__result) ? unlockText : (__result + ", " + unlockText);
            }

            OutpostAmalgamatorExtension amalg = def.GetModExtension<OutpostAmalgamatorExtension>();
            if (amalg != null)
            {
                string spreadText = "PP_WD2_UpgradeBenefit_AmalgamatorSpreadShort".Translate(amalg.spreadRadiusTiles);
                __result = string.IsNullOrEmpty(__result) ? spreadText : (__result + ", " + spreadText);
            }
        }

        public static void Postfix_DrawBenefitLines(
            float x,
            float w,
            OutpostUpgradeDef def,
            bool dimmed,
            bool benefitsActive,
            ref float __result)
        {
            if (def == null)
            {
                return;
            }

            Color lineColor = dimmed ? Color.gray : (benefitsActive ? Color.green : Color.white);

            PersonaFactoryTierUpgradeExtension tierExt = def.GetModExtension<PersonaFactoryTierUpgradeExtension>();
            if (tierExt != null)
            {
                string text = "PP_WD2_UpgradeBenefit_UnlockPersonaTier".Translate(
                    PersonaWD2Math.GetPersonaTierDisplayName(tierExt.unlockedPersonaTier));
                __result = DrawCustomBenefitLine(x, __result, w, text, lineColor);
            }

            OutpostAmalgamatorExtension amalg = def.GetModExtension<OutpostAmalgamatorExtension>();
            if (amalg != null)
            {
                if (amalg.bonusResources != null && amalg.bonusResources.Count > 0)
                {
                    string haul = PersonaWD2Math.FormatBonusResourcesCompact(amalg.bonusResources);
                    __result = DrawCustomBenefitLine(
                        x,
                        __result,
                        w,
                        "PP_WD2_UpgradeBenefit_AmalgamatorHaul".Translate(haul),
                        lineColor);
                }

                if (amalg.localPowerOffsetWatts > 0f)
                {
                    __result = DrawCustomBenefitLine(
                        x,
                        __result,
                        w,
                        "PP_WD2_UpgradeBenefit_AmalgamatorSelfPower".Translate(Outpost_PowerPlant.FormatWatts(amalg.localPowerOffsetWatts)),
                        lineColor);
                }

                Color warnColor = dimmed ? Color.gray : new Color(0.95f, 0.65f, 0.30f);
                __result = DrawCustomBenefitLine(
                    x,
                    __result,
                    w,
                    "PP_WD2_UpgradeBenefit_AmalgamatorSpread".Translate(amalg.spreadRadiusTiles, amalg.daysPerTileConversion.ToString("0.#")),
                    warnColor);
            }
        }

        private static float DrawCustomBenefitLine(float x, float y, float w, string text, Color color)
        {
            const float lineH = 26f;
            TextAnchor prevAnchor = Text.Anchor;
            Color prevColor = GUI.color;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = color;
            Widgets.Label(new Rect(x, y, w, lineH), text);
            GUI.color = prevColor;
            Text.Anchor = prevAnchor;
            return y + lineH;
        }
    }
}
