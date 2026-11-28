using RimWorld;
using RimWorld.Planet;

namespace PeskyPersonae.Production
{
    /// <summary>
    /// Ensures PP_Biome_MechanoidSubstrate never generates naturally during planet creation;
    /// it only appears where amalgamators convert world tiles.
    /// </summary>
    public class BiomeWorker_MechanoidSubstrate : BiomeWorker
    {
        public override float GetScore(BiomeDef biome, Tile tile, PlanetTile planetTile)
        {
            return -100f;
        }
    }
}
