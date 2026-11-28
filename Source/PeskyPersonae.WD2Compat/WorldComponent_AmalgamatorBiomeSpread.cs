using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using TSA_WorldDomination;
using UnityEngine;
using Verse;

namespace PeskyPersonae.WD2Compat
{
    /// <summary>
    /// Tracks world-map Mechanoid Substrate biome spread originating from outposts with Amalgamator upgrades,
    /// and dispatches periodic amalgamated resource shipments for non-item-delivery outposts.
    /// </summary>
    public class WorldComponent_AmalgamatorBiomeSpread : WorldComponent
    {
        private const int TickCheckInterval = 2500;

        private Dictionary<int, int> conversionTicksByOutpostId = new Dictionary<int, int>();
        private Dictionary<int, int> standaloneShipTicksByOutpostId = new Dictionary<int, int>();

        private readonly HashSet<int> activeOutpostIdScratch = new HashSet<int>();
        private readonly List<int> staleKeyScratch = new List<int>();

        public WorldComponent_AmalgamatorBiomeSpread(World world)
            : base(world)
        {
        }

        public static WorldComponent_AmalgamatorBiomeSpread Get()
        {
            return Find.World?.GetComponent<WorldComponent_AmalgamatorBiomeSpread>();
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();

            if (Find.TickManager == null || Find.TickManager.TicksGame % TickCheckInterval != 0)
            {
                return;
            }

            BiomeDef substrateBiome = PersonaWD2Math.ResolveSubstrateBiomeDef();
            if (substrateBiome == null)
            {
                return;
            }

            IReadOnlyList<WorldObject_WD_Outpost> playerOutposts = WdPlayerOutpostCache.PlayerOutposts;
            if (playerOutposts == null || playerOutposts.Count == 0)
            {
                return;
            }

            activeOutpostIdScratch.Clear();
            bool anyBiomeChanged = false;
            PlanetLayer dirtyLayer = null;

            for (int i = 0; i < playerOutposts.Count; i++)
            {
                WorldObject_WD_Outpost outpost = playerOutposts[i];
                if (outpost == null || outpost.Destroyed || outpost.Faction != Faction.OfPlayer)
                {
                    continue;
                }

                OutpostAmalgamatorExtension ext = PersonaWD2Math.GetActiveAmalgamatorExtension(outpost);
                if (ext == null)
                {
                    continue;
                }

                int id = outpost.ID;
                activeOutpostIdScratch.Add(id);

                // 1. Advance radial Mechanoid Substrate biome conversion from this outpost.
                int requiredTicks = Mathf.Max(TickCheckInterval, Mathf.RoundToInt(ext.daysPerTileConversion * PersonaWD2Math.TicksPerDay));
                int prevTicks = conversionTicksByOutpostId.TryGetValue(id, out int stored) ? stored : 0;
                int nextTicks = prevTicks + TickCheckInterval;

                if (nextTicks >= requiredTicks)
                {
                    if (TryConvertNextTileForOutpost(outpost, ext, substrateBiome, out PlanetTile convertedTile))
                    {
                        nextTicks -= requiredTicks;
                        anyBiomeChanged = true;
                        dirtyLayer = convertedTile.Layer;
                    }
                    else
                    {
                        // All eligible land tiles in max spread radius are already converted.
                        nextTicks = requiredTicks;
                    }
                }

                conversionTicksByOutpostId[id] = nextTicks;

                // 2. For outposts without native WD2 item delivery, dispatch periodic amalgamator resource hauls.
                if (!PersonaWD2Math.UsesNativeItemDelivery(outpost) && ext.bonusResources != null && ext.bonusResources.Count > 0)
                {
                    int shipInterval = Mathf.Max(TickCheckInterval, Mathf.RoundToInt(ext.standaloneDeliveryDays * PersonaWD2Math.TicksPerDay));
                    int prevShip = standaloneShipTicksByOutpostId.TryGetValue(id, out int s) ? s : 0;
                    int nextShip = prevShip + TickCheckInterval;
                    if (nextShip >= shipInterval)
                    {
                        if (TryDispatchStandaloneAmalgamatorHaul(outpost, ext))
                        {
                            nextShip = 0;
                        }
                        else
                        {
                            nextShip = shipInterval;
                        }
                    }

                    standaloneShipTicksByOutpostId[id] = nextShip;
                }
            }

            if (anyBiomeChanged)
            {
                RefreshWorldAfterBiomeConversion(dirtyLayer);
            }

            PruneStaleEntries(conversionTicksByOutpostId);
            PruneStaleEntries(standaloneShipTicksByOutpostId);
        }

        public bool TryConvertNextTileNow(WorldObject_WD_Outpost outpost)
        {
            if (outpost == null || outpost.Destroyed)
            {
                return false;
            }

            OutpostAmalgamatorExtension ext = PersonaWD2Math.GetActiveAmalgamatorExtension(outpost);
            BiomeDef substrateBiome = PersonaWD2Math.ResolveSubstrateBiomeDef();
            if (ext == null || substrateBiome == null)
            {
                return false;
            }

            if (TryConvertNextTileForOutpost(outpost, ext, substrateBiome, out PlanetTile convertedTile))
            {
                conversionTicksByOutpostId[outpost.ID] = 0;
                RefreshWorldAfterBiomeConversion(convertedTile.Layer);
                return true;
            }

            return false;
        }

        private static bool TryConvertNextTileForOutpost(
            WorldObject_WD_Outpost outpost,
            OutpostAmalgamatorExtension ext,
            BiomeDef substrateBiome,
            out PlanetTile convertedTile)
        {
            convertedTile = PlanetTile.Invalid;
            WorldGrid grid = Find.WorldGrid;
            if (grid == null || !outpost.Tile.Valid)
            {
                return false;
            }

            if (!PersonaWD2Math.TryPickNextTileToConvert(
                grid,
                outpost.Tile,
                ext.spreadRadiusTiles,
                substrateBiome,
                out PlanetTile targetTile,
                out _,
                out _))
            {
                return false;
            }

            Tile tileObj = grid[targetTile];
            if (tileObj == null)
            {
                return false;
            }

            tileObj.PrimaryBiome = substrateBiome;
            convertedTile = targetTile;

            Find.WorldPathGrid?.RecalculatePerceivedMovementDifficultyAt(targetTile, out _);
            outpost.InvalidateInspectCache();
            outpost.RecomputeProductionRequirementCache();
            return true;
        }

        private static bool TryDispatchStandaloneAmalgamatorHaul(WorldObject_WD_Outpost outpost, OutpostAmalgamatorExtension ext)
        {
            if (outpost == null || ext?.bonusResources == null || ext.bonusResources.Count == 0)
            {
                return false;
            }

            var delivery = new List<ThingDefCountClass>();
            PersonaWD2Math.MergeBonusResourcesInto(delivery, ext.bonusResources);
            if (delivery.Count == 0)
            {
                return false;
            }

            return WorldActions_Traveler.SpawnOutpostDeliveryTraveler(outpost, delivery);
        }

        private static void RefreshWorldAfterBiomeConversion(PlanetLayer layer)
        {
            if (Find.World?.renderer == null)
            {
                return;
            }

            if (layer != null)
            {
                Find.World.renderer.SetDirty<WorldDrawLayer_Terrain>(layer);
            }
            else
            {
                Find.World.renderer.SetAllLayersDirty();
            }
        }

        public string GetInspectLine(WorldObject_WD_Outpost outpost)
        {
            if (outpost == null || outpost.Destroyed)
            {
                return null;
            }

            OutpostAmalgamatorExtension ext = PersonaWD2Math.GetActiveAmalgamatorExtension(outpost);
            BiomeDef substrateBiome = PersonaWD2Math.ResolveSubstrateBiomeDef();
            WorldGrid grid = Find.WorldGrid;
            if (ext == null || substrateBiome == null || grid == null || !outpost.Tile.Valid)
            {
                return null;
            }

            bool hasMore = PersonaWD2Math.TryPickNextTileToConvert(
                grid,
                outpost.Tile,
                ext.spreadRadiusTiles,
                substrateBiome,
                out _,
                out int converted,
                out int total);

            if (!hasMore)
            {
                return "PP_WD2_AmalgamatorSpreadComplete".Translate(converted, total, ext.spreadRadiusTiles).ToString();
            }

            int requiredTicks = Mathf.Max(TickCheckInterval, Mathf.RoundToInt(ext.daysPerTileConversion * PersonaWD2Math.TicksPerDay));
            int elapsed = conversionTicksByOutpostId.TryGetValue(outpost.ID, out int stored) ? stored : 0;
            float daysLeft = Mathf.Max(0.1f, (requiredTicks - elapsed) / (float)PersonaWD2Math.TicksPerDay);

            string line = "PP_WD2_AmalgamatorSpreadInspect".Translate(
                converted,
                total,
                ext.spreadRadiusTiles,
                daysLeft.ToString("0.0")).ToString();

            if (!PersonaWD2Math.UsesNativeItemDelivery(outpost) && ext.bonusResources != null && ext.bonusResources.Count > 0)
            {
                int shipInterval = Mathf.Max(TickCheckInterval, Mathf.RoundToInt(ext.standaloneDeliveryDays * PersonaWD2Math.TicksPerDay));
                int shipElapsed = standaloneShipTicksByOutpostId.TryGetValue(outpost.ID, out int s) ? s : 0;
                float shipDaysLeft = Mathf.Max(0.1f, (shipInterval - shipElapsed) / (float)PersonaWD2Math.TicksPerDay);
                line += "\n" + "PP_WD2_AmalgamatorShipmentInspect".Translate(
                    PersonaWD2Math.FormatBonusResourcesCompact(ext.bonusResources),
                    shipDaysLeft.ToString("0.0"));
            }

            return line;
        }

        private void PruneStaleEntries(Dictionary<int, int> map)
        {
            if (map == null || map.Count == 0)
            {
                return;
            }

            staleKeyScratch.Clear();
            foreach (int key in map.Keys)
            {
                if (!activeOutpostIdScratch.Contains(key))
                {
                    staleKeyScratch.Add(key);
                }
            }

            for (int i = 0; i < staleKeyScratch.Count; i++)
            {
                map.Remove(staleKeyScratch[i]);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref conversionTicksByOutpostId, "ppAmalgamatorConversionTicks", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref standaloneShipTicksByOutpostId, "ppAmalgamatorStandaloneShipTicks", LookMode.Value, LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                conversionTicksByOutpostId ??= new Dictionary<int, int>();
                standaloneShipTicksByOutpostId ??= new Dictionary<int, int>();
            }
        }
    }
}
