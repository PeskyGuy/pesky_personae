using System;
using System.Collections.Generic;
using HarmonyLib;
using PeskyPersonae.Archivium;
using PeskyPersonae.Health;
using PeskyPersonae.Needs;
using PeskyPersonae.Production;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Core
{
    public static class PersonaInfoCardStats
    {
        private const int BaseDisplayPriority = 4180;

        public static IEnumerable<StatDrawEntry> GetExtraThingDefStats(ThingDef def, StatRequest req)
        {
            if (def == null)
            {
                yield break;
            }

            // 1. Persona frame races (PersonaTierExtension)
            PersonaTierExtension tierExt = def.GetModExtension<PersonaTierExtension>();
            if (tierExt != null)
            {
                int baseline = PersonaTierMetrics.ResolveBaselineSkillLevel(tierExt);
                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsPawn,
                    "Core skill profile",
                    $"Lv {baseline} (cap {tierExt.maxSkillLevel})",
                    "Starting skill level for newly assembled units of this tier, and the maximum skill level supported by its matching core.",
                    BaseDisplayPriority + 10);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsPawn,
                    "Battery drain factor",
                    tierExt.powerDrainMultiplier.ToStringPercent(),
                    "Multiplier applied to internal battery consumption while active.",
                    BaseDisplayPriority + 9);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsPawn,
                    "EMP stun factor",
                    tierExt.empStunMultiplier.ToStringPercent(),
                    "Multiplier applied to incoming EMP stun duration on this chassis.",
                    BaseDisplayPriority + 8);

                int nodeCost = ArchiviumMath.GetNodeCostForTier(tierExt.tier);
                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsPawn,
                    "Archivium uplink cost",
                    nodeCost == 1 ? "1 slot" : $"{nodeCost} slots",
                    "Number of Archivium or field-relay uplink slots occupied by this tier.",
                    BaseDisplayPriority + 7);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsPawn,
                    "Core preserved on death",
                    tierExt.preserveCoreOnDeath ? "Yes" : "No",
                    "Whether an intact head allows recovering this unit's neural core with its identity preserved when the frame is destroyed.",
                    BaseDisplayPriority + 6);

                if (tierExt.allowMechlink)
                {
                    yield return new StatDrawEntry(
                        StatCategoryDefOf.BasicsPawn,
                        "Mechlink bus",
                        "Supported (AI persona core)",
                        "This frame includes a cranial mechlink bus capable of commanding Biotech mechanoids when running an AI persona core.",
                        BaseDisplayPriority + 5);
                }
            }

            // 2. Core items (PP_Core_T1..T3 & AIPersonaCore)
            if (PersonaUtility.TryParseCoreTierFromDefName(def.defName, out int coreItemTier) && def.race == null)
            {
                PersonaTierSpec spec = PersonaTierMetrics.GetDefaultSpec((PersonaTierKind)coreItemTier);
                ThingDef raceDef = PersonaUtility.GetFrameRaceForTier(coreItemTier);
                PersonaTierExtension raceExt = raceDef?.GetModExtension<PersonaTierExtension>();
                int startLvl = raceExt != null ? PersonaTierMetrics.ResolveBaselineSkillLevel(raceExt) : spec.BaselineSkillLevel;
                int capLvl = raceExt != null ? raceExt.maxSkillLevel : spec.MaxSkillLevel;
                float learn = raceExt != null ? raceExt.learningFactor : spec.LearningFactor;
                bool preserve = raceExt != null ? raceExt.preserveCoreOnDeath : spec.PreserveCoreOnDeath;
                int uplinkSlots = ArchiviumMath.GetNodeCostForTier(coreItemTier);

                var links = raceDef != null
                    ? new List<Dialog_InfoCard.Hyperlink> { new Dialog_InfoCard.Hyperlink(raceDef) }
                    : null;

                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsImportant,
                    "Skill range",
                    $"Lv {startLvl} to {capLvl}",
                    "Starting skill level on newly built Personae and maximum trainable skill cap.",
                    BaseDisplayPriority + 10,
                    hyperlinks: links);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsImportant,
                    "Learning rate",
                    learn.ToStringPercent(),
                    "Global skill learning speed multiplier provided by this core tier.",
                    BaseDisplayPriority + 9);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsImportant,
                    "Archivium uplink cost",
                    uplinkSlots == 1 ? "1 slot" : $"{uplinkSlots} slots",
                    "Number of Archivium network uplink slots required while active.",
                    BaseDisplayPriority + 8);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsImportant,
                    "Identity recovery",
                    preserve ? "Preserved on recovery" : "Lost if frame destroyed",
                    "Whether this core retains a colonist's name, skills, passions, and traits when extracted or salvaged intact.",
                    BaseDisplayPriority + 7);
            }

            // 3. Chassis kits -> link to assembled frame race
            int chassisKitTier = ResolveChassisKitTier(def.defName);
            if (chassisKitTier > 0)
            {
                ThingDef targetFrame = PersonaUtility.GetFrameRaceForTier(chassisKitTier);
                if (targetFrame != null)
                {
                    yield return new StatDrawEntry(
                        StatCategoryDefOf.BasicsImportant,
                        "Target frame",
                        targetFrame.LabelCap,
                        "Assembles or re-shells into this mechanical frame race. Open the linked frame entry for natural armor, speed, and health scale.",
                        BaseDisplayPriority + 10,
                        hyperlinks: new List<Dialog_InfoCard.Hyperlink> { new Dialog_InfoCard.Hyperlink(targetFrame) });
                }
            }

            // 4. Field telemetry logs (PersonaTelemetryExtension)
            PersonaTelemetryExtension telExt = def.GetModExtension<PersonaTelemetryExtension>();
            if (telExt != null)
            {
                float days = telExt.requiredActiveWorkTicks / PersonaTelemetryUtility.TicksPerDay;
                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsImportant,
                    "Base recording time",
                    $"{days:0.#} active work days",
                    "Active colony labor time required to record one log at 1.0x speed (1.5x in active combat). Repeat logs after initial research study take longer and scale with active Persona count.",
                    BaseDisplayPriority + 10);

                if (telExt.hubEngramBonus > 0f)
                {
                    yield return new StatDrawEntry(
                        StatCategoryDefOf.BasicsImportant,
                        "Archivium assimilation",
                        $"+{telExt.hubEngramBonus:0.#} Engrams",
                        "Engrams added to a proto-archivium or Archivium core pool when assimilated.",
                        BaseDisplayPriority + 9);
                }

                if (telExt.rackEngramBonus > 0f)
                {
                    yield return new StatDrawEntry(
                        StatCategoryDefOf.BasicsImportant,
                        "Cogitator rack servicing",
                        $"+{telExt.rackEngramBonus:0.#} Engrams",
                        "Bonus Engrams added when used to service a worn cogitator rack.",
                        BaseDisplayPriority + 8);
                }

                List<ResearchProjectDef> deps = PersonaTelemetryUtility.GetDependentProjectsForTier(telExt.tier);
                string depsText = PersonaTelemetryUtility.FormatDependentProjectsList(deps);
                if (!string.IsNullOrEmpty(depsText))
                {
                    var projLinks = new List<Dialog_InfoCard.Hyperlink>();
                    for (int i = 0; i < deps.Count; i++)
                    {
                        if (deps[i] != null)
                        {
                            projLinks.Add(new Dialog_InfoCard.Hyperlink(deps[i]));
                        }
                    }

                    yield return new StatDrawEntry(
                        StatCategoryDefOf.BasicsImportant,
                        "Unlocks research",
                        depsText,
                        "Research projects gated behind studying one copy of this telemetry log at a research bench.",
                        BaseDisplayPriority + 7,
                        hyperlinks: projLinks);
                }
            }

            // 5. Frame repair kit (PersonaRepairKitExtension)
            PersonaRepairKitExtension repairExt = def.GetModExtension<PersonaRepairKitExtension>();
            if (repairExt != null)
            {
                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsImportant,
                    "Hull repair budget",
                    $"{repairExt.hpBudget:0.#} HP",
                    "Total hull and actuator wound damage mended by one repair kit.",
                    BaseDisplayPriority + 10);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsImportant,
                    "Repair speed multiplier",
                    $"{repairExt.repairKitSpeedMultiplier:0.##}x",
                    "Crafting repair speed multiplier compared to unassisted self-repair.",
                    BaseDisplayPriority + 9);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsImportant,
                    "Battery cost per HP",
                    repairExt.batteryDrainPerHp.ToStringPercent("0.#"),
                    "Internal battery charge drawn from the repaired Persona per HP mended.",
                    BaseDisplayPriority + 8);
            }

            // 6. Portable power cell (CompProperties_UseEffectRechargePersonaPower)
            CompProperties_UseEffectRechargePersonaPower cellComp = def.GetCompProperties<CompProperties_UseEffectRechargePersonaPower>();
            if (cellComp != null)
            {
                yield return new StatDrawEntry(
                    StatCategoryDefOf.BasicsImportant,
                    "Battery restored",
                    "+" + cellComp.restoreAmount.ToStringPercent(),
                    "Internal Persona battery charge restored immediately upon single-use discharge.",
                    BaseDisplayPriority + 10);
            }

            // 7. Persona chargers (PersonaChargerExtension)
            PersonaChargerExtension chargerExt = def.GetModExtension<PersonaChargerExtension>();
            if (chargerExt != null)
            {
                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Recharge rate",
                    $"{chargerExt.chargePerDay.ToStringPercent()} / day",
                    "Rate at which an occupying Persona frame recovers internal battery charge.",
                    BaseDisplayPriority + 10);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Charging bays",
                    chargerExt.maxConcurrentPawns.ToString(),
                    "Maximum number of Persona frames that can recharge simultaneously.",
                    BaseDisplayPriority + 9);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Active draw per user",
                    $"+{chargerExt.activePowerDrawPerPawn:0} W",
                    "Additional grid power consumed per actively charging Persona.",
                    BaseDisplayPriority + 8);

                if (chargerExt.wastePerFullCharge > 0f)
                {
                    yield return new StatDrawEntry(
                        StatCategoryDefOf.Building,
                        "Wastepacks per full charge",
                        chargerExt.wastePerFullCharge.ToString("0.##"),
                        "Toxic wastepacks generated per 100% battery charge delivered (when wastepack setting is enabled).",
                        BaseDisplayPriority + 7);
                }

                if (chargerExt.minTier > 1)
                {
                    yield return new StatDrawEntry(
                        StatCategoryDefOf.Building,
                        "Minimum chassis tier",
                        PersonaTierMetrics.GetChassisArmorName(chargerExt.minTier),
                        "Lowest Persona chassis model wired to interface with this charger.",
                        BaseDisplayPriority + 6);
                }
            }

            // 8. Amalgamator (CompProperties_Amalgamator)
            CompProperties_Amalgamator amalgComp = def.GetCompProperties<CompProperties_Amalgamator>();
            if (amalgComp != null)
            {
                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Conversion radius",
                    $"{amalgComp.radius:0.#} tiles",
                    "Maximum terrain conversion radius around the spire.",
                    BaseDisplayPriority + 10);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Full conversion time",
                    $"{amalgComp.daysToRadius:0.#} days",
                    "Active operating time required for the conversion ring to reach maximum radius.",
                    BaseDisplayPriority + 9);

                if (amalgComp.targets != null && amalgComp.targets.Count > 0)
                {
                    var targetNames = new List<string>();
                    var targetLinks = new List<Dialog_InfoCard.Hyperlink>();
                    for (int i = 0; i < amalgComp.targets.Count; i++)
                    {
                        ThingDef td = amalgComp.targets[i]?.thingDef;
                        if (td != null)
                        {
                            targetNames.Add(td.LabelCap);
                            targetLinks.Add(new Dialog_InfoCard.Hyperlink(td));
                        }
                    }

                    if (targetNames.Count > 0)
                    {
                        yield return new StatDrawEntry(
                            StatCategoryDefOf.Building,
                            "Synthesized outputs",
                            string.Join(", ", targetNames),
                            "Raw resources that this spire can be tuned to synthesize while converting natural ground.",
                            BaseDisplayPriority + 8,
                            hyperlinks: targetLinks);
                    }
                }
            }

            // 9. Archivium buildings
            foreach (StatDrawEntry entry in GetArchiviumBuildingStats(def))
            {
                yield return entry;
            }

            // 10. Implant / Bionic / Governor items: mirror matching HediffDef stats directly onto the item Info Card
            if (def.isTechHediff && !string.IsNullOrEmpty(def.defName) && def.defName.StartsWith("PP_", StringComparison.Ordinal))
            {
                HediffDef matchingHediff = DefDatabase<HediffDef>.GetNamedSilentFail(def.defName);
                if (matchingHediff != null)
                {
                    foreach (StatDrawEntry hediffStat in matchingHediff.SpecialDisplayStats(StatRequest.ForEmpty()))
                    {
                        yield return hediffStat;
                    }
                }
            }
        }

        public static IEnumerable<StatDrawEntry> GetExtraHediffStats(HediffDef def)
        {
            if (def == null)
            {
                yield break;
            }

            PersonaUtilityBionicExtension utilExt = def.GetModExtension<PersonaUtilityBionicExtension>();
            if (utilExt != null)
            {
                if (utilExt.telemetryGainMultiplier > 0f && Math.Abs(utilExt.telemetryGainMultiplier - 1f) > 0.001f)
                {
                    yield return new StatDrawEntry(
                        StatCategoryDefOf.Implant,
                        "Telemetry logging rate",
                        $"x{utilExt.telemetryGainMultiplier.ToStringPercent()}",
                        "Multiplier applied to continuous field telemetry progress and milestone bursts.",
                        BaseDisplayPriority + 10);
                }

                if (utilExt.archiviumNodeDiscount > 0)
                {
                    yield return new StatDrawEntry(
                        StatCategoryDefOf.Implant,
                        "Archivium uplink discount",
                        $"-{utilExt.archiviumNodeDiscount} {(utilExt.archiviumNodeDiscount == 1 ? "slot" : "slots")}",
                        "Reduces this Persona's Archivium or field-relay uplink cost (minimum 0 slots).",
                        BaseDisplayPriority + 9);
                }
            }

            PersonaBlockedApparelExtension blockedApparel = def.GetModExtension<PersonaBlockedApparelExtension>();
            if (blockedApparel?.blockedLayers != null && blockedApparel.blockedLayers.Count > 0)
            {
                var layerLabels = new List<string>();
                for (int i = 0; i < blockedApparel.blockedLayers.Count; i++)
                {
                    ApparelLayerDef layer = blockedApparel.blockedLayers[i];
                    if (layer != null)
                    {
                        layerLabels.Add(!string.IsNullOrEmpty(layer.label) ? layer.LabelCap.ToString() : layer.defName);
                    }
                }

                if (layerLabels.Count > 0)
                {
                    yield return new StatDrawEntry(
                        StatCategoryDefOf.Implant,
                        "Occupies apparel layer",
                        string.Join(", ", layerLabels),
                        "External armor mount occupies these apparel layers on matching body groups.",
                        BaseDisplayPriority + 8);
                }
            }

            if (def.comps != null)
            {
                for (int i = 0; i < def.comps.Count; i++)
                {
                    HediffCompProperties comp = def.comps[i];
                    if (comp is HediffCompProperties_KineticDynamo dynamo)
                    {
                        yield return new StatDrawEntry(
                            StatCategoryDefOf.Implant,
                            "Kinetic charge recovery",
                            $"Up to +{dynamo.chargePerDay.ToStringPercent()} / day",
                            "Internal battery recovered per day while moving or fighting in melee.",
                            BaseDisplayPriority + 7);
                    }
                    else if (comp is HediffCompProperties_AutorepairWelders welders)
                    {
                        yield return new StatDrawEntry(
                            StatCategoryDefOf.Implant,
                            "Autorepair rate",
                            $"{welders.healPerDay:0.#} HP / day",
                            $"Automatically mends frame wounds while internal battery stays above {welders.minBatteryReserve.ToStringPercent()} ({welders.batteryPerHp.ToStringPercent("0.#")} battery per HP).",
                            BaseDisplayPriority + 6);
                    }
                    else if (comp is HediffCompProperties_PersonaTurret turret && turret.turretDef != null)
                    {
                        yield return new StatDrawEntry(
                            StatCategoryDefOf.Implant,
                            "Mounted weapon",
                            turret.turretDef.LabelCap,
                            $"Autonomous shoulder weapon ({turret.powerDrainPerBurst.ToStringPercent("0.#")} battery per burst).",
                            BaseDisplayPriority + 5,
                            hyperlinks: new List<Dialog_InfoCard.Hyperlink> { new Dialog_InfoCard.Hyperlink(turret.turretDef) });
                    }
                    else if (comp is HediffCompProperties_BehavioralGovernor gov)
                    {
                        yield return new StatDrawEntry(
                            StatCategoryDefOf.Implant,
                            "Governor slot",
                            "Exclusive (1 active)",
                            "Installing another behavioral governor automatically ejects the previous chip intact.",
                            BaseDisplayPriority + 4);

                        if (gov.moduleGeneDef != null)
                        {
                            foreach (StatDrawEntry geneEntry in gov.moduleGeneDef.SpecialDisplayStats(StatRequest.ForEmpty()))
                            {
                                yield return geneEntry;
                            }
                        }
                    }
                }
            }
        }

        private static IEnumerable<StatDrawEntry> GetArchiviumBuildingStats(ThingDef def)
        {
            string dn = def.defName;
            if (string.IsNullOrEmpty(dn))
            {
                yield break;
            }

            ArchiviumNetworkConfigExtension cfg = ArchiviumMath.GetConfig();

            if (dn == "PP_ProtoArchivium")
            {
                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Base uplink capacity",
                    $"{cfg.protoArchiviumBaseNodes} slots (max {cfg.protoArchiviumBaseNodes + (cfg.protoArchiviumMaxRelays * cfg.conduitSpireNodes)} with {cfg.protoArchiviumMaxRelays} spires)",
                    "Base Persona uplink capacity provided by this hub, and maximum capacity with powered conduit spires.",
                    BaseDisplayPriority + 10);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Base Engram storage",
                    $"{cfg.protoBaseCapacity:0} (+{cfg.protoSpireBonusCapacity:0} per spire)",
                    "Maximum Engrams stored by the hub before conduit spire bonuses.",
                    BaseDisplayPriority + 9);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Passive Engram output",
                    $"+{cfg.protoPassiveEngramsPerDay:0.#} / day",
                    "Baseline Engrams generated per day while powered.",
                    BaseDisplayPriority + 8);
            }
            else if (dn == "PP_ArchiviumCore")
            {
                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Base uplink capacity",
                    $"{cfg.archiviumCoreBaseNodes} slots (max {cfg.archiviumCoreBaseNodes + (cfg.archiviumCoreMaxRelays * cfg.conduitSpireNodes)} with {cfg.archiviumCoreMaxRelays} spires)",
                    "Base Persona uplink capacity provided by the Archivium core, and maximum capacity with powered conduit spires.",
                    BaseDisplayPriority + 10);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Base Engram storage",
                    $"{cfg.baseCoreCapacity:0} (+{cfg.conduitSpireBonusCapacity:0}/spire, +{cfg.rackBonusCapacity:0}/rack)",
                    "Engram pool capacity provided by the core and its linked spires and cogitator racks.",
                    BaseDisplayPriority + 9);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Passive Engram output",
                    $"+{cfg.corePassiveEngramsPerDay:0.#} / day (up to {cfg.maxRacksPerCore} racks)",
                    "Baseline Engrams generated per day before linked cogitator racks.",
                    BaseDisplayPriority + 8);
            }
            else if (dn == "PP_ConduitSpire")
            {
                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Uplink capacity bonus",
                    $"+{cfg.conduitSpireNodes} slots",
                    $"Each powered spire anywhere on the map adds +{cfg.conduitSpireNodes} uplink slots (up to {cfg.protoArchiviumMaxRelays} on a proto-archivium or {cfg.archiviumCoreMaxRelays} on an Archivium core).",
                    BaseDisplayPriority + 10);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Engram storage bonus",
                    $"+{cfg.protoSpireBonusCapacity:0} (proto) / +{cfg.conduitSpireBonusCapacity:0} (core)",
                    "Additional Engram pool capacity added per active spire.",
                    BaseDisplayPriority + 9);
            }
            else if (dn == "PP_CogitatorRack")
            {
                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Base Engram output",
                    $"+{cfg.baseRackSpPerDay:0.#} / day",
                    $"Engrams generated per day at 100% maintenance on the first rack (up to {cfg.maxRacksPerCore} racks per Archivium core, with diminishing returns on additional racks).",
                    BaseDisplayPriority + 10);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Engram storage bonus",
                    $"+{cfg.rackBonusCapacity:0}",
                    "Additional Engram storage added to a linked Archivium core.",
                    BaseDisplayPriority + 9);

                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Overheat threshold",
                    $"{cfg.rackOverheatTempC:0.#} C ({cfg.rackOverheatFactor.ToStringPercent()} output)",
                    "Above this room temperature, cogitator rack Engram output is reduced.",
                    BaseDisplayPriority + 8);
            }
            else if (dn == "PP_ArchiviumUploadPod")
            {
                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Skill upload rate",
                    $"{cfg.uploadPodProtoSpPerDay:0.#} / {cfg.uploadPodSpPerDay:0.#} Engrams/day",
                    "Engrams converted into skill experience per day on a proto-archivium vs. a full Archivium core.",
                    BaseDisplayPriority + 10);
            }
            else if (dn == "PP_NeuralSiphon")
            {
                yield return new StatDrawEntry(
                    StatCategoryDefOf.Building,
                    "Extraction efficiency",
                    $"{cfg.siphonBaseEfficiency.ToStringPercent()} to {cfg.maxSiphonEfficiency.ToStringPercent()}",
                    "Fraction of subject skill value converted into Engrams (standalone vs. linked with synaptic amplifiers, cryo-stabilizers, and a multi-analyzer).",
                    BaseDisplayPriority + 10);

                if (cfg.siphonWastepacksEmitted > 0)
                {
                    yield return new StatDrawEntry(
                        StatCategoryDefOf.Building,
                        "Wastepacks per cycle",
                        cfg.siphonWastepacksEmitted.ToString(),
                        "Toxic wastepacks produced per completed siphon cycle.",
                        BaseDisplayPriority + 9);
                }
            }

            ArchiviumSiphonFacilityExtension facExt = def.GetModExtension<ArchiviumSiphonFacilityExtension>();
            if (facExt != null)
            {
                if (facExt.efficiencyBonus > 0f)
                {
                    yield return new StatDrawEntry(
                        StatCategoryDefOf.Building,
                        "Siphon efficiency bonus",
                        $"+{facExt.efficiencyBonus.ToStringPercent()} (max {facExt.maxCounted})",
                        "Additional skill extraction efficiency granted to a linked neural siphon.",
                        BaseDisplayPriority + 10);
                }

                if (facExt.heatBurstReduction > 0f)
                {
                    yield return new StatDrawEntry(
                        StatCategoryDefOf.Building,
                        "Siphon heat reduction",
                        $"-{facExt.heatBurstReduction.ToStringPercent()}",
                        "Reduction applied to the neural siphon's cycle heat burst.",
                        BaseDisplayPriority + 9);
                }
            }
        }

        private static int ResolveChassisKitTier(string defName)
        {
            switch (defName)
            {
                case "PP_Chassis_T1_Classifier":
                    return 1;
                case "PP_Chassis_T2_Emulator":
                    return 2;
                case "PP_Chassis_T3_Subpersona":
                    return 3;
                case "PP_Chassis_T4_Persona":
                    return 4;
                default:
                    return 0;
            }
        }
    }

    [HarmonyPatch(typeof(ThingDef), nameof(ThingDef.SpecialDisplayStats))]
    public static class Patch_ThingDef_SpecialDisplayStats
    {
        public static IEnumerable<StatDrawEntry> Postfix(IEnumerable<StatDrawEntry> values, ThingDef __instance, StatRequest req)
        {
            if (values != null)
            {
                foreach (StatDrawEntry entry in values)
                {
                    yield return entry;
                }
            }

            foreach (StatDrawEntry extra in PersonaInfoCardStats.GetExtraThingDefStats(__instance, req))
            {
                yield return extra;
            }
        }
    }

    [HarmonyPatch(typeof(HediffDef), nameof(HediffDef.SpecialDisplayStats))]
    public static class Patch_HediffDef_SpecialDisplayStats
    {
        public static IEnumerable<StatDrawEntry> Postfix(IEnumerable<StatDrawEntry> values, HediffDef __instance, StatRequest req)
        {
            if (values != null)
            {
                foreach (StatDrawEntry entry in values)
                {
                    yield return entry;
                }
            }

            foreach (StatDrawEntry extra in PersonaInfoCardStats.GetExtraHediffStats(__instance))
            {
                yield return extra;
            }
        }
    }
}
