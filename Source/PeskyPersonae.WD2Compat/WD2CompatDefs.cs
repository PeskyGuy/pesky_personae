using System;
using System.Collections.Generic;
using System.Text;
using PeskyPersonae.Core;
using RimWorld;
using RimWorld.Planet;
using TSA_WorldDomination;
using UnityEngine;
using Verse;

namespace PeskyPersonae.WD2Compat
{
    public class OutpostAmalgamatorExtension : DefModExtension
    {
        public int amalgamatorTier = 1;
        public int spreadRadiusTiles = 3;
        public float daysPerTileConversion = 4f;
        public float localPowerOffsetWatts = 4200f;
        public float standaloneDeliveryDays = 15f;
        public List<ThingDefCountClass> bonusResources = new List<ThingDefCountClass>();

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
            {
                yield return err;
            }

            if (amalgamatorTier < 1)
            {
                yield return "OutpostAmalgamatorExtension amalgamatorTier must be >= 1.";
            }

            if (spreadRadiusTiles < 0)
            {
                yield return "OutpostAmalgamatorExtension spreadRadiusTiles cannot be negative.";
            }

            if (daysPerTileConversion <= 0f)
            {
                yield return "OutpostAmalgamatorExtension daysPerTileConversion must be > 0.";
            }
        }
    }

    public class PersonaFactoryTierUpgradeExtension : DefModExtension
    {
        public int unlockedPersonaTier = 2;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
            {
                yield return err;
            }

            if (unlockedPersonaTier < 1 || unlockedPersonaTier > 3)
            {
                yield return $"PersonaFactoryTierUpgradeExtension unlockedPersonaTier ({unlockedPersonaTier}) must be between 1 and 3.";
            }
        }
    }

    public class PersonaFactoryConfigExtension : DefModExtension
    {
        public int maxPersonaTier = PersonaWD2Math.MaxFactoryPersonaTier;
        public int productionStepTicks = 2500;
        public float t1SkillPerExtraUnit = 15f;
        public float t2SkillPerExtraUnit = 25f;
        public float t3SkillPerExtraUnit = 40f;
    }

    public static class PersonaWD2Math
    {
        public const int MaxFactoryPersonaTier = 3;
        public const int TicksPerDay = 60000;

        private static readonly PersonaFactoryConfigExtension FallbackFactoryConfig = new PersonaFactoryConfigExtension();

        public static PersonaFactoryConfigExtension GetFactoryConfig(WorldObjectDef factoryDef = null)
        {
            WorldObjectDef resolved = factoryDef ?? DefDatabase<WorldObjectDef>.GetNamedSilentFail("PP_WD_Outpost_PersonaFactory");
            return resolved?.GetModExtension<PersonaFactoryConfigExtension>() ?? FallbackFactoryConfig;
        }

        public static int ClampFactoryTier(int tier, int maxUnlockedTier)
        {
            int maxCap = Math.Max(1, GetFactoryConfig().maxPersonaTier);
            int max = Mathf.Clamp(maxUnlockedTier, 1, maxCap);
            return Mathf.Clamp(tier, 1, max);
        }

        public static int ComputeFactoryPersonaCount(int tier, float craftingSkillSum, float outputMultiplier)
        {
            PersonaFactoryConfigExtension cfg = GetFactoryConfig();
            int clampedTier = Mathf.Clamp(tier, 1, Math.Max(1, cfg.maxPersonaTier));
            float skillPerExtraUnit = clampedTier switch
            {
                1 => cfg.t1SkillPerExtraUnit > 0f ? cfg.t1SkillPerExtraUnit : 15f,
                2 => cfg.t2SkillPerExtraUnit > 0f ? cfg.t2SkillPerExtraUnit : 25f,
                _ => cfg.t3SkillPerExtraUnit > 0f ? cfg.t3SkillPerExtraUnit : 40f
            };

            float safeSkill = craftingSkillSum > 0f ? craftingSkillSum : 0f;
            int baseCount = 1 + Mathf.FloorToInt(safeSkill / skillPerExtraUnit);
            float mult = outputMultiplier > 0f ? outputMultiplier : 1f;
            return Mathf.Max(1, Mathf.RoundToInt(baseCount * mult));
        }

        public static PawnKindDef GetPersonaKindForTier(int tier)
        {
            switch (Mathf.Clamp(tier, 1, MaxFactoryPersonaTier))
            {
                case 2:
                    return PersonaDefOf.PP_PawnKind_T2 ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("PP_PawnKind_T2");
                case 3:
                    return PersonaDefOf.PP_PawnKind_T3 ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("PP_PawnKind_T3");
                default:
                    return PersonaDefOf.PP_PawnKind_T1 ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("PP_PawnKind_T1");
            }
        }

        public static string GetPersonaTierDisplayName(int tier)
        {
            return Mathf.Clamp(tier, 1, MaxFactoryPersonaTier) switch
            {
                2 => "T2 Emulator",
                3 => "T3 Sub-persona",
                _ => "T1 Classifier"
            };
        }

        public static BiomeDef ResolveSubstrateBiomeDef()
        {
            return PersonaDefOf.PP_Biome_MechanoidSubstrate
                ?? DefDatabase<BiomeDef>.GetNamedSilentFail("PP_Biome_MechanoidSubstrate");
        }

        public static bool IsTileEligibleForSubstrateConversion(Tile tile, BiomeDef substrateBiome)
        {
            if (tile == null || substrateBiome == null || tile.PrimaryBiome == null)
            {
                return false;
            }

            if (tile.PrimaryBiome == substrateBiome)
            {
                return false;
            }

            if (tile.WaterCovered || tile.PrimaryBiome == BiomeDefOf.Ocean || tile.PrimaryBiome == BiomeDefOf.Lake)
            {
                return false;
            }

            return tile.PrimaryBiome.canBuildBase;
        }

        public static bool IsLandTileCountedInSpread(Tile tile, BiomeDef substrateBiome)
        {
            if (tile == null || tile.PrimaryBiome == null)
            {
                return false;
            }

            if (tile.PrimaryBiome == substrateBiome)
            {
                return true;
            }

            return IsTileEligibleForSubstrateConversion(tile, substrateBiome);
        }

        public static OutpostAmalgamatorExtension GetActiveAmalgamatorExtension(WorldObject_WD_Outpost outpost)
        {
            IReadOnlyDictionary<string, int> built = outpost?.BuiltUpgradeLevels;
            if (built == null || built.Count == 0)
            {
                return null;
            }

            OutpostAmalgamatorExtension best = null;
            foreach (KeyValuePair<string, int> kv in built)
            {
                if (kv.Value <= 0)
                {
                    continue;
                }

                OutpostUpgradeDef upgrade = DefDatabase<OutpostUpgradeDef>.GetNamedSilentFail(kv.Key);
                OutpostAmalgamatorExtension ext = upgrade?.GetModExtension<OutpostAmalgamatorExtension>();
                if (ext != null && (best == null || ext.amalgamatorTier > best.amalgamatorTier))
                {
                    best = ext;
                }
            }

            return best;
        }

        public static int GetMaxUnlockedPersonaTier(WorldObject_WD_Outpost outpost)
        {
            int maxTier = 1;
            IReadOnlyDictionary<string, int> built = outpost?.BuiltUpgradeLevels;
            if (built == null || built.Count == 0)
            {
                return maxTier;
            }

            foreach (KeyValuePair<string, int> kv in built)
            {
                if (kv.Value <= 0)
                {
                    continue;
                }

                OutpostUpgradeDef upgrade = DefDatabase<OutpostUpgradeDef>.GetNamedSilentFail(kv.Key);
                PersonaFactoryTierUpgradeExtension ext = upgrade?.GetModExtension<PersonaFactoryTierUpgradeExtension>();
                if (ext != null && ext.unlockedPersonaTier > maxTier)
                {
                    maxTier = ext.unlockedPersonaTier;
                }
            }

            return Mathf.Clamp(maxTier, 1, MaxFactoryPersonaTier);
        }

        public static bool UsesNativeItemDelivery(WorldObject_WD_Outpost outpost)
        {
            if (outpost == null || outpost.def == null || outpost is WorldObject_WD_PersonaFactory)
            {
                return false;
            }

            WorldObjectDef def = outpost.def;
            if (outpost.IsPowerPlantOutpost
                || outpost.IsResearchOutpost
                || outpost.IsMortarOutpost
                || outpost.IsRapidResponseOutpost
                || outpost.IsAcademyOutpost
                || Outpost_Production_Utils.IsWarehouseOutpost(def)
                || Outpost_Production_Utils.IsRecruitingOutpost(def)
                || Outpost_Production_Utils.IsTradingOutpost(def)
                || Outpost_Production_Utils.IsEmbassyOutpost(def)
                || Outpost_Production_Utils.IsScavengingOutpost(def))
            {
                return false;
            }

            return Outpost_Production_Utils.UsesPhysicalGoodsProductionSkill(def);
        }

        public static void MergeBonusResourcesInto(List<ThingDefCountClass> items, List<ThingDefCountClass> bonus)
        {
            if (items == null || bonus == null || bonus.Count == 0)
            {
                return;
            }

            for (int i = 0; i < bonus.Count; i++)
            {
                ThingDefCountClass entry = bonus[i];
                if (entry?.thingDef == null || entry.count <= 0)
                {
                    continue;
                }

                bool merged = false;
                for (int j = 0; j < items.Count; j++)
                {
                    ThingDefCountClass existing = items[j];
                    if (existing != null && existing.thingDef == entry.thingDef)
                    {
                        existing.count += entry.count;
                        merged = true;
                        break;
                    }
                }

                if (!merged)
                {
                    items.Add(new ThingDefCountClass(entry.thingDef, entry.count));
                }
            }
        }

        public static string FormatBonusResourcesCompact(List<ThingDefCountClass> bonus)
        {
            if (bonus == null || bonus.Count == 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < bonus.Count; i++)
            {
                ThingDefCountClass entry = bonus[i];
                if (entry?.thingDef == null || entry.count <= 0)
                {
                    continue;
                }

                if (sb.Length > 0)
                {
                    sb.Append(", ");
                }

                sb.Append('+').Append(entry.count).Append(' ').Append(entry.thingDef.LabelCap);
            }

            return sb.ToString();
        }

        public static bool TryPickNextTileToConvert(
            WorldGrid grid,
            PlanetTile origin,
            int maxRadius,
            BiomeDef substrateBiome,
            out PlanetTile nextTile,
            out int convertedCount,
            out int totalLandCount)
        {
            nextTile = PlanetTile.Invalid;
            convertedCount = 0;
            totalLandCount = 0;

            if (grid == null || !origin.Valid || maxRadius < 0 || substrateBiome == null)
            {
                return false;
            }

            var visited = new Dictionary<int, int>();
            var queue = new Queue<PlanetTile>();
            var neighbors = new List<PlanetTile>(8);

            visited[origin.tileId] = 0;
            queue.Enqueue(origin);

            int bestRing = int.MaxValue;
            int bestHash = int.MaxValue;
            PlanetTile bestCandidate = PlanetTile.Invalid;

            while (queue.Count > 0)
            {
                PlanetTile current = queue.Dequeue();
                int ring = visited[current.tileId];
                Tile tileObj = grid[current];

                if (tileObj != null)
                {
                    if (tileObj.PrimaryBiome == substrateBiome)
                    {
                        convertedCount++;
                        totalLandCount++;
                    }
                    else if (IsTileEligibleForSubstrateConversion(tileObj, substrateBiome))
                    {
                        totalLandCount++;
                        if (ring < bestRing)
                        {
                            bestRing = ring;
                            bestHash = DeterministicTieBreaker(origin.tileId, current.tileId);
                            bestCandidate = current;
                        }
                        else if (ring == bestRing)
                        {
                            int hash = DeterministicTieBreaker(origin.tileId, current.tileId);
                            if (hash < bestHash)
                            {
                                bestHash = hash;
                                bestCandidate = current;
                            }
                        }
                    }
                }

                if (ring >= maxRadius)
                {
                    continue;
                }

                neighbors.Clear();
                grid.GetTileNeighbors(current, neighbors);
                for (int i = 0; i < neighbors.Count; i++)
                {
                    PlanetTile nb = neighbors[i];
                    if (nb.Valid && !visited.ContainsKey(nb.tileId))
                    {
                        visited[nb.tileId] = ring + 1;
                        queue.Enqueue(nb);
                    }
                }
            }

            if (bestCandidate.Valid)
            {
                nextTile = bestCandidate;
                return true;
            }

            return false;
        }

        private static int DeterministicTieBreaker(int seedA, int seedB)
        {
            unchecked
            {
                int h = seedA * 397 ^ seedB * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return h ^ (h >> 16);
            }
        }
    }
}
