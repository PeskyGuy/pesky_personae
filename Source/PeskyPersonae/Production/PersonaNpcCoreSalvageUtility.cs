using System.Collections.Generic;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Production
{
    public class PersonaCoreSalvageExtension : DefModExtension
    {
        public float liveSurgeryMultiplier = PersonaNpcCoreSalvageUtility.LiveSurgeryMultiplier;
        public float unresearchedBreakthroughFactor = PersonaNpcCoreSalvageUtility.UnresearchedBreakthroughFactor;
        public float maxEffectiveChance = PersonaNpcCoreSalvageUtility.MaxEffectiveSalvageChance;
        public float minCraftingSkillFactor = 0.75f;
        public float maxCraftingSkillFactor = 1.35f;
        public int fallbackWorkerCraftingLevel = 8;
    }

    public static class PersonaNpcCoreSalvageUtility
    {
        public const float BaseCorpseSalvageChanceT2 = 0.15f;
        public const float BaseCorpseSalvageChanceT3 = 0.08f;
        public const float BaseCorpseSalvageChanceT4 = 0.04f;
        public const float LiveSurgeryMultiplier = 2.0f;
        public const float UnresearchedBreakthroughFactor = 0.45f;
        public const float MaxEffectiveSalvageChance = 0.65f;

        private static readonly PersonaCoreSalvageExtension FallbackSalvageConfig = new PersonaCoreSalvageExtension();

        public static PersonaCoreSalvageExtension GetConfig(RecipeDef salvageRecipe = null)
        {
            RecipeDef resolved = salvageRecipe ?? DefDatabase<RecipeDef>.GetNamedSilentFail("PP_Salvage_Persona");
            return resolved?.GetModExtension<PersonaCoreSalvageExtension>() ?? FallbackSalvageConfig;
        }

        public static bool IsForeignNpcCore(Pawn pawn, CompPersonaFrame comp = null)
        {
            if (pawn == null)
            {
                return false;
            }

            comp ??= pawn.TryGetComp<CompPersonaFrame>();
            if (comp != null && comp.isForeignCore)
            {
                return true;
            }

            Faction playerFaction = Current.Game != null ? Faction.OfPlayerSilentFail : null;
            if (playerFaction != null && pawn.Faction != null && pawn.Faction != playerFaction)
            {
                return true;
            }

            return false;
        }

        public static float GetBaseCorpseSalvageChance(int coreTier)
        {
            ThingDef raceDef = PersonaUtility.GetFrameRaceForTier(coreTier);
            PersonaTierExtension ext = raceDef?.GetModExtension<PersonaTierExtension>();
            if (ext != null && ext.baseCorpseCoreSalvageChance > 0f)
            {
                return ext.baseCorpseCoreSalvageChance;
            }

            switch (coreTier)
            {
                case 2:
                    return BaseCorpseSalvageChanceT2;
                case 3:
                    return BaseCorpseSalvageChanceT3;
                case 4:
                    return BaseCorpseSalvageChanceT4;
                default:
                    return 0f;
            }
        }

        public static float ComputeCraftingSkillFactor(int craftingLevel)
        {
            PersonaCoreSalvageExtension cfg = GetConfig();
            float t = Mathf.Clamp01(craftingLevel / 20f);
            return Mathf.Lerp(cfg.minCraftingSkillFactor, cfg.maxCraftingSkillFactor, t);
        }

        public static bool IsTierCoreResearchUnlocked(int coreTier)
        {
            if (Current.Game == null)
            {
                return true;
            }

            switch (coreTier)
            {
                case 2:
                    return PersonaDefOf.PP_Research_Emulator == null || PersonaDefOf.PP_Research_Emulator.IsFinished;
                case 3:
                    return PersonaDefOf.PP_Research_Subpersona == null || PersonaDefOf.PP_Research_Subpersona.IsFinished;
                case 4:
                    return PersonaDefOf.PP_Research_Persona == null || PersonaDefOf.PP_Research_Persona.IsFinished;
                default:
                    return false;
            }
        }

        public static float ComputeEffectiveSalvageChance(
            int coreTier,
            int craftingLevel,
            bool isLiveSurgery,
            float settingsMultiplier = 1f,
            bool researchUnlocked = true)
        {
            if (settingsMultiplier <= 0f)
            {
                return 0f;
            }

            float baseChance = GetBaseCorpseSalvageChance(coreTier);
            if (baseChance <= 0f)
            {
                return 0f;
            }

            PersonaCoreSalvageExtension cfg = GetConfig();
            float mult = isLiveSurgery ? cfg.liveSurgeryMultiplier : 1f;
            float researchFactor = researchUnlocked ? 1f : cfg.unresearchedBreakthroughFactor;
            float skillFactor = ComputeCraftingSkillFactor(craftingLevel);
            float chance = baseChance * mult * researchFactor * skillFactor * settingsMultiplier;
            return Mathf.Clamp(chance, 0f, cfg.maxEffectiveChance);
        }

        public static int GetWorkerCraftingLevel(Pawn worker)
        {
            SkillRecord rec = worker?.skills?.GetSkill(SkillDefOf.Crafting);
            return rec != null && !rec.TotallyDisabled ? rec.Level : GetConfig().fallbackWorkerCraftingLevel;
        }

        public static List<ThingDefCountClass> GetBurnedCoreSalvageForTier(int coreTier, float? telemetryRollOverride = null)
        {
            var list = new List<ThingDefCountClass>();
            ThingDef raceDef = PersonaUtility.GetFrameRaceForTier(coreTier);
            PersonaTierExtension ext = raceDef?.GetModExtension<PersonaTierExtension>();
            if (ext?.burnedCoreSalvageProducts != null && ext.burnedCoreSalvageProducts.Count > 0)
            {
                for (int i = 0; i < ext.burnedCoreSalvageProducts.Count; i++)
                {
                    ThingDefCountClass entry = ext.burnedCoreSalvageProducts[i];
                    if (entry?.thingDef != null && entry.count > 0)
                    {
                        list.Add(new ThingDefCountClass(entry.thingDef, entry.count));
                    }
                }

                if (coreTier >= 2 && ext.burnedCoreTelemetryChance > 0f)
                {
                    TryAppendTelemetryDrop(list, telemetryTier: coreTier - 1, chance: ext.burnedCoreTelemetryChance, telemetryRollOverride);
                }

                return list;
            }

            switch (coreTier)
            {
                case 2:
                    if (ThingDefOf.Gold != null) list.Add(new ThingDefCountClass(ThingDefOf.Gold, 5));
                    if (ThingDefOf.ComponentIndustrial != null) list.Add(new ThingDefCountClass(ThingDefOf.ComponentIndustrial, 1));
                    TryAppendTelemetryDrop(list, telemetryTier: 1, chance: 0.20f, telemetryRollOverride);
                    break;
                case 3:
                    if (ThingDefOf.Gold != null) list.Add(new ThingDefCountClass(ThingDefOf.Gold, 10));
                    if (ThingDefOf.ComponentSpacer != null) list.Add(new ThingDefCountClass(ThingDefOf.ComponentSpacer, 1));
                    TryAppendTelemetryDrop(list, telemetryTier: 2, chance: 0.25f, telemetryRollOverride);
                    break;
                case 4:
                    if (ThingDefOf.Gold != null) list.Add(new ThingDefCountClass(ThingDefOf.Gold, 20));
                    if (ThingDefOf.ComponentSpacer != null) list.Add(new ThingDefCountClass(ThingDefOf.ComponentSpacer, 2));
                    TryAppendTelemetryDrop(list, telemetryTier: 3, chance: 0.30f, telemetryRollOverride);
                    break;
            }

            return list;
        }

        private static void TryAppendTelemetryDrop(List<ThingDefCountClass> list, int telemetryTier, float chance, float? rollOverride)
        {
            if (!PersonaTelemetryUtility.IsTelemetryNeededForTier(telemetryTier))
            {
                return;
            }

            ThingDef telemetryDef = PersonaTelemetryUtility.GetTelemetryThingDef(telemetryTier);
            if (telemetryDef == null)
            {
                return;
            }

            float roll = rollOverride ?? Rand.Value;
            if (roll < chance)
            {
                list.Add(new ThingDefCountClass(telemetryDef, 1));
            }
        }

        public static List<Thing> MakeThingsFromCounts(List<ThingDefCountClass> counts)
        {
            var items = new List<Thing>();
            if (counts == null)
            {
                return items;
            }

            for (int i = 0; i < counts.Count; i++)
            {
                ThingDefCountClass entry = counts[i];
                if (entry?.thingDef == null || entry.count <= 0)
                {
                    continue;
                }

                int remaining = entry.count;
                int stackLimit = entry.thingDef.stackLimit > 0 ? entry.thingDef.stackLimit : 75;
                while (remaining > 0)
                {
                    Thing item = ThingMaker.MakeThing(entry.thingDef);
                    int stack = remaining > stackLimit ? stackLimit : remaining;
                    item.stackCount = stack;
                    remaining -= stack;
                    items.Add(item);
                }
            }

            return items;
        }

        public static List<Thing> ResolveCorpseCoreSalvage(Pawn innerPawn, Pawn worker, float? rollOverride = null)
        {
            var result = new List<Thing>();
            if (innerPawn == null)
            {
                return result;
            }

            CompPersonaFrame frameComp = innerPawn.TryGetComp<CompPersonaFrame>();
            if (frameComp != null && frameComp.coreExtracted)
            {
                return result;
            }

            if (!IsForeignNpcCore(innerPawn, frameComp))
            {
                return result;
            }

            if (!PersonaUtility.TryGetCoreTierExtension(innerPawn, out PersonaTierExtension coreExt) || !coreExt.preserveCoreOnDeath)
            {
                return result;
            }

            if (innerPawn.RaceProps?.body != null && innerPawn.health?.hediffSet != null && innerPawn.health.hediffSet.GetBrain() == null)
            {
                return result;
            }

            if (frameComp != null)
            {
                frameComp.coreExtracted = true;
            }

            int coreTier = (int)coreExt.TierKind;
            float settingsMult = PersonaMod.Settings != null ? PersonaMod.Settings.npcCoreSalvageMultiplier : 1f;
            float chance = ComputeEffectiveSalvageChance(
                coreTier,
                GetWorkerCraftingLevel(worker),
                isLiveSurgery: false,
                settingsMultiplier: settingsMult,
                researchUnlocked: IsTierCoreResearchUnlocked(coreTier));

            float roll = rollOverride ?? Rand.Value;
            ThingDef coreDef = PersonaUtility.GetCoreDefForTier(coreExt.TierKind);
            if (coreDef != null && chance > 0f && roll < chance)
            {
                Thing coreItem = ThingMaker.MakeThing(coreDef);
                CompPersonaIdentity identityComp = coreItem.TryGetComp<CompPersonaIdentity>();
                if (identityComp != null)
                {
                    identityComp.CaptureFrom(innerPawn);
                    identityComp.SetEncryptedForeign(true);
                }

                worker?.TryGetComp<CompPersonaFrame>()?.TryAddFieldTelemetryBurst(TelemetryBurstKind.TechnicalOperation);
                result.Add(coreItem);

                if (Current.Game != null)
                {
                    string workerName = worker != null ? worker.LabelShortCap : "Colony";
                    Messages.Message(
                        "PP_NpcCoreSalvagedIntact".Translate(workerName, innerPawn.LabelShortCap, coreItem.LabelCap),
                        worker,
                        MessageTypeDefOf.PositiveEvent);
                }

                return result;
            }

            worker?.TryGetComp<CompPersonaFrame>()?.TryAddFieldTelemetryBurst(TelemetryBurstKind.TechnicalOperation);
            return MakeThingsFromCounts(GetBurnedCoreSalvageForTier(coreTier));
        }

        public static List<Thing> ResolveSurgicalNpcCoreExtraction(
            Pawn targetPawn,
            Pawn surgeon,
            out bool recoveredIntact,
            float? rollOverride = null)
        {
            recoveredIntact = false;
            if (targetPawn == null || !PersonaUtility.TryGetCoreTierExtension(targetPawn, out PersonaTierExtension coreExt))
            {
                return new List<Thing>();
            }

            int coreTier = (int)coreExt.TierKind;
            float settingsMult = PersonaMod.Settings != null ? PersonaMod.Settings.npcCoreSalvageMultiplier : 1f;
            float chance = ComputeEffectiveSalvageChance(
                coreTier,
                GetWorkerCraftingLevel(surgeon),
                isLiveSurgery: true,
                settingsMultiplier: settingsMult,
                researchUnlocked: IsTierCoreResearchUnlocked(coreTier));

            float roll = rollOverride ?? Rand.Value;
            ThingDef coreDef = PersonaUtility.GetCoreDefForTier(coreExt.TierKind);
            if (coreDef != null && chance > 0f && roll < chance)
            {
                Thing coreItem = ThingMaker.MakeThing(coreDef);
                CompPersonaIdentity identityComp = coreItem.TryGetComp<CompPersonaIdentity>();
                if (identityComp != null)
                {
                    identityComp.CaptureFrom(targetPawn);
                    identityComp.SetEncryptedForeign(true);
                }

                recoveredIntact = true;
                return new List<Thing> { coreItem };
            }

            return MakeThingsFromCounts(GetBurnedCoreSalvageForTier(coreTier));
        }
    }
}
