using System.Collections.Generic;
using PeskyPersonae.Core;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace PeskyPersonae.Production
{
    public static class SubstrateBiomeSpreadUtility
    {
        public const int TicksPerDay = 60000;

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

        public static bool TryConvertNextTile(
            WorldGrid grid,
            PlanetTile origin,
            int maxRadius,
            BiomeDef substrateBiome,
            out PlanetTile convertedTile)
        {
            convertedTile = PlanetTile.Invalid;
            if (grid == null || !origin.Valid || substrateBiome == null)
            {
                return false;
            }

            if (!TryPickNextTileToConvert(
                grid,
                origin,
                maxRadius,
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

            if (Find.World?.renderer != null)
            {
                if (targetTile.Layer != null)
                {
                    Find.World.renderer.SetDirty<WorldDrawLayer_Terrain>(targetTile.Layer);
                }
                else
                {
                    Find.World.renderer.SetAllLayersDirty();
                }
            }

            return true;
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
