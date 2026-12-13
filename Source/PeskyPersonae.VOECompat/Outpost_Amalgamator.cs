using System.Collections.Generic;
using Outposts;
using PeskyPersonae.Needs;
using PeskyPersonae.Production;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace PeskyPersonae.VOECompat
{
    public class VoeAmalgamatorExtension : DefModExtension
    {
        public ResearchProjectDef requiredResearch;
        public int spreadRadiusTiles = 8;
        public float daysPerTileConversion = 3f;
        public int minConversionTickInterval = 2500;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
            {
                yield return err;
            }

            if (spreadRadiusTiles < 0)
            {
                yield return "VoeAmalgamatorExtension spreadRadiusTiles cannot be negative.";
            }

            if (daysPerTileConversion <= 0f)
            {
                yield return "VoeAmalgamatorExtension daysPerTileConversion must be > 0.";
            }

            if (minConversionTickInterval <= 0)
            {
                yield return "VoeAmalgamatorExtension minConversionTickInterval must be > 0.";
            }
        }
    }

    public class Outpost_Amalgamator : Outpost
    {
        private const string OutpostDefName = "PP_VOE_Outpost_Amalgamator";
        private static readonly VoeAmalgamatorExtension FallbackConfig = new VoeAmalgamatorExtension();

        private int ticksSinceLastConversion;

        public VoeAmalgamatorExtension AmalgamatorConfig => def?.GetModExtension<VoeAmalgamatorExtension>() ?? FallbackConfig;

        public static VoeAmalgamatorExtension ResolveDefConfig(WorldObjectDef outpostDef = null)
        {
            WorldObjectDef resolved = outpostDef ?? DefDatabase<WorldObjectDef>.GetNamedSilentFail(OutpostDefName);
            return resolved?.GetModExtension<VoeAmalgamatorExtension>() ?? FallbackConfig;
        }

        public static string CanSpawnOnWith(PlanetTile tile, List<Pawn> pawns)
        {
            ResearchProjectDef req = ResolveDefConfig()?.requiredResearch;
            if (req != null && !req.IsFinished)
            {
                return "PP_VOE_RequiresResearch".Translate(req.LabelCap).ToString();
            }

            return null;
        }

        public static string RequirementsString(PlanetTile tile, List<Pawn> pawns)
        {
            ResearchProjectDef req = ResolveDefConfig()?.requiredResearch;
            if (req == null)
            {
                return string.Empty;
            }

            return Outposts.Utils.Requirement("PP_VOE_RequiresResearch".Translate(req.LabelCap), req.IsFinished);
        }

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);

            if (Packing || PawnCount <= 0 || delta <= 0)
            {
                return;
            }

            VoeAmalgamatorExtension cfg = AmalgamatorConfig;
            BiomeDef substrateBiome = SubstrateBiomeSpreadUtility.ResolveSubstrateBiomeDef();
            if (substrateBiome == null)
            {
                return;
            }

            int requiredTicks = Mathf.Max(
                cfg.minConversionTickInterval,
                Mathf.RoundToInt(cfg.daysPerTileConversion * SubstrateBiomeSpreadUtility.TicksPerDay));
            ticksSinceLastConversion += delta;

            if (ticksSinceLastConversion >= requiredTicks)
            {
                if (SubstrateBiomeSpreadUtility.TryConvertNextTile(
                    Find.WorldGrid,
                    Tile,
                    cfg.spreadRadiusTiles,
                    substrateBiome,
                    out _))
                {
                    ticksSinceLastConversion -= requiredTicks;
                }
                else
                {
                    ticksSinceLastConversion = requiredTicks;
                }
            }
        }

        public override void SatisfyNeedsInterval(Pawn pawn, int delta)
        {
            base.SatisfyNeedsInterval(pawn, delta);

            if (pawn == null || pawn.Dead || pawn.Spawned || pawn.needs == null)
            {
                return;
            }

            Need_PersonaPower power = pawn.needs.TryGetNeed<Need_PersonaPower>();
            if (power != null)
            {
                power.CurLevel = power.MaxLevel;
            }
        }

        public override string GetInspectString()
        {
            string baseStr = base.GetInspectString();
            VoeAmalgamatorExtension cfg = AmalgamatorConfig;
            BiomeDef substrateBiome = SubstrateBiomeSpreadUtility.ResolveSubstrateBiomeDef();
            WorldGrid grid = Find.WorldGrid;
            if (substrateBiome == null || grid == null || !Tile.Valid)
            {
                return baseStr;
            }

            bool hasMore = SubstrateBiomeSpreadUtility.TryPickNextTileToConvert(
                grid,
                Tile,
                cfg.spreadRadiusTiles,
                substrateBiome,
                out _,
                out int converted,
                out int total);

            string spreadLine;
            if (!hasMore)
            {
                spreadLine = "PP_VOE_AmalgamatorSpreadComplete".Translate(converted, total, cfg.spreadRadiusTiles).ToString();
            }
            else
            {
                int requiredTicks = Mathf.Max(
                    cfg.minConversionTickInterval,
                    Mathf.RoundToInt(cfg.daysPerTileConversion * SubstrateBiomeSpreadUtility.TicksPerDay));
                float daysLeft = Mathf.Max(0.1f, (requiredTicks - ticksSinceLastConversion) / (float)SubstrateBiomeSpreadUtility.TicksPerDay);
                spreadLine = "PP_VOE_AmalgamatorSpreadInspect".Translate(
                    converted,
                    total,
                    cfg.spreadRadiusTiles,
                    daysLeft.ToString("0.0")).ToString();
            }

            if (string.IsNullOrEmpty(spreadLine))
            {
                return baseStr;
            }

            return string.IsNullOrEmpty(baseStr)
                ? spreadLine
                : baseStr + "\n" + spreadLine;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref ticksSinceLastConversion, "ppVoeConversionTicks", 0);
        }
    }
}
