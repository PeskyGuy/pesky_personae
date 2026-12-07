using System.Collections.Generic;
using System.Linq;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace PeskyPersonae.FactionOps
{
    public class OverseerRaidSpawnOption
    {
        public string kindDefName;
        public float minPoints = 0f;
        public float weight = 1f;
    }

    public class PersonaOverseerRaidExtension : DefModExtension
    {
        public float minOverseerRaidPoints = PersonaOverseerUtility.MinOverseerRaidPoints;
        public float secondOverseerThresholdPoints = PersonaOverseerUtility.SecondOverseerThresholdPoints;
        public float mechanoidBudgetShare = PersonaOverseerUtility.MechanoidBudgetShare;
        public float auxiliaMechanoidBudgetShare = PersonaOverseerUtility.AuxiliaMechanoidBudgetShare;
        public float feedbackEmpDamage = PersonaOverseerUtility.FeedbackEmpDamage;
        public List<OverseerRaidSpawnOption> mechanoidOptions;
        public List<OverseerRaidSpawnOption> personaCohortOptions;
    }

    public static class PersonaOverseerUtility
    {
        public const float MinOverseerRaidPoints = 900f;
        public const float SecondOverseerThresholdPoints = 3800f;
        public const float MechanoidBudgetShare = 0.65f;
        public const float AuxiliaMechanoidBudgetShare = 0.45f;
        public const float FeedbackEmpDamage = 30f;

        private static readonly PersonaOverseerRaidExtension FallbackRaidConfig = new PersonaOverseerRaidExtension();

        public static PersonaOverseerRaidExtension GetConfig(FactionDef factionDef = null)
        {
            FactionDef resolved = factionDef
                ?? PersonaDefOf.PP_PersonaCollective
                ?? DefDatabase<FactionDef>.GetNamedSilentFail("PP_PersonaCollective");
            return resolved?.GetModExtension<PersonaOverseerRaidExtension>() ?? FallbackRaidConfig;
        }

        private static readonly (string KindDefName, float MinPoints, float Weight)[] CombatMechanoidTable =
        {
            ("Mech_Militor", 0f, 8f),
            ("Mech_Scorcher", 0f, 5f),
            ("Mech_Scyther", 350f, 6f),
            ("Mech_Pikeman", 350f, 5f),
            ("Mech_Lancer", 600f, 5f),
            ("Mech_Tesseron", 800f, 4f),
            ("Mech_Legionary", 800f, 4f),
            ("Mech_Tunneler", 1100f, 2.5f),
            ("Mech_Centurion", 1200f, 2.5f),
            ("Mech_CentipedeGunner", 1600f, 1.5f),
            ("Mech_CentipedeBlaster", 1600f, 1.5f),
            ("Mech_CentipedeBurner", 1800f, 1.0f)
        };

        private static readonly (string KindDefName, float MinPoints, float Weight)[] PersonaCohortTable =
        {
            ("PP_Persona_TiroSkirmisher", 0f, 10f),
            ("PP_Persona_TiroEnforcer", 0f, 6f),
            ("PP_Persona_TiroGrenadier", 250f, 2.5f),
            ("PP_Persona_OptioRifleman", 250f, 10f),
            ("PP_Persona_OptioSlasher", 350f, 4.5f),
            ("PP_Persona_OptioMarksman", 400f, 3.5f),
            ("PP_Persona_OptioSuppressor", 450f, 3f),
            ("PP_Persona_CenturioVanguard", 700f, 3.5f),
            ("PP_Persona_CenturioLancer", 700f, 3f),
            ("PP_Persona_CenturioChampion", 750f, 2f)
        };

        public static bool IsPersonaCollectiveFaction(Faction faction)
        {
            if (faction?.def == null)
            {
                return false;
            }

            return faction.def == PersonaDefOf.PP_PersonaCollective
                || faction.def.defName == "PP_PersonaCollective";
        }

        public static bool IsMechanitorOverseer(Pawn pawn)
        {
            if (pawn?.kindDef == null)
            {
                return false;
            }

            return pawn.kindDef == PersonaDefOf.PP_Persona_MechanitorOverseer
                || pawn.kindDef.defName == "PP_Persona_MechanitorOverseer";
        }

        public static int ComputeOverseerCountForPoints(float totalPoints)
        {
            return totalPoints >= GetConfig().secondOverseerThresholdPoints ? 2 : 1;
        }

        public static List<(PawnKindDef Kind, float Weight)> GetEligibleCombatMechanoids(float totalPoints, float remainingBudget)
        {
            var list = new List<(PawnKindDef Kind, float Weight)>();
            PersonaOverseerRaidExtension cfg = GetConfig();
            if (cfg.mechanoidOptions != null && cfg.mechanoidOptions.Count > 0)
            {
                for (int i = 0; i < cfg.mechanoidOptions.Count; i++)
                {
                    OverseerRaidSpawnOption entry = cfg.mechanoidOptions[i];
                    if (entry == null || string.IsNullOrEmpty(entry.kindDefName) || totalPoints < entry.minPoints)
                    {
                        continue;
                    }

                    PawnKindDef kd = DefDatabase<PawnKindDef>.GetNamedSilentFail(entry.kindDefName);
                    if (kd != null && kd.combatPower > 0f && kd.combatPower <= remainingBudget)
                    {
                        list.Add((kd, entry.weight));
                    }
                }
                return list;
            }

            for (int i = 0; i < CombatMechanoidTable.Length; i++)
            {
                var entry = CombatMechanoidTable[i];
                if (totalPoints < entry.MinPoints)
                {
                    continue;
                }

                PawnKindDef kd = DefDatabase<PawnKindDef>.GetNamedSilentFail(entry.KindDefName);
                if (kd != null && kd.combatPower > 0f && kd.combatPower <= remainingBudget)
                {
                    list.Add((kd, entry.Weight));
                }
            }

            return list;
        }

        public static List<(PawnKindDef Kind, float Weight)> GetEligiblePersonaEscorts(float totalPoints, float remainingBudget, float minTierCombatPower = 0f)
        {
            var list = new List<(PawnKindDef Kind, float Weight)>();
            PersonaOverseerRaidExtension cfg = GetConfig();
            if (cfg.personaCohortOptions != null && cfg.personaCohortOptions.Count > 0)
            {
                for (int i = 0; i < cfg.personaCohortOptions.Count; i++)
                {
                    OverseerRaidSpawnOption entry = cfg.personaCohortOptions[i];
                    if (entry == null || string.IsNullOrEmpty(entry.kindDefName) || totalPoints < entry.minPoints)
                    {
                        continue;
                    }

                    PawnKindDef kd = DefDatabase<PawnKindDef>.GetNamedSilentFail(entry.kindDefName);
                    if (kd != null && kd.combatPower >= minTierCombatPower && kd.combatPower <= remainingBudget)
                    {
                        list.Add((kd, entry.weight));
                    }
                }
                return list;
            }

            for (int i = 0; i < PersonaCohortTable.Length; i++)
            {
                var entry = PersonaCohortTable[i];
                if (totalPoints < entry.MinPoints)
                {
                    continue;
                }

                PawnKindDef kd = DefDatabase<PawnKindDef>.GetNamedSilentFail(entry.KindDefName);
                if (kd != null && kd.combatPower >= minTierCombatPower && kd.combatPower <= remainingBudget)
                {
                    list.Add((kd, entry.Weight));
                }
            }

            return list;
        }

        public static void PrepareSpawnedRaidMechanoids(List<Pawn> pawns, bool applyOverclock)
        {
            if (pawns == null)
            {
                return;
            }

            HediffDef overclockDef = applyOverclock
                ? (PersonaDefOf.PP_Hediff_MechOverclock ?? DefDatabase<HediffDef>.GetNamedSilentFail("PP_Hediff_MechOverclock"))
                : null;

            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead || p.RaceProps == null || !p.RaceProps.IsMechanoid)
                {
                    continue;
                }

                if (p.needs?.energy != null)
                {
                    p.needs.energy.CurLevelPercentage = 1f;
                }

                if (overclockDef != null && p.health?.hediffSet != null && !p.health.hediffSet.HasHediff(overclockDef))
                {
                    p.health.AddHediff(overclockDef);
                }
            }
        }

        public static List<Pawn> BuildOverseerAssaultForce(Faction faction, PlanetTile tile, float rawPoints)
        {
            var outPawns = new List<Pawn>();
            PawnKindDef overseerKind = PersonaDefOf.PP_Persona_MechanitorOverseer
                ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("PP_Persona_MechanitorOverseer");
            if (overseerKind == null)
            {
                return outPawns;
            }

            float totalPoints = Mathf.Max(rawPoints, overseerKind.combatPower + 150f);
            float remaining = totalPoints;
            int overseerCount = ComputeOverseerCountForPoints(totalPoints);

            for (int i = 0; i < overseerCount; i++)
            {
                Pawn boss = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    kind: overseerKind,
                    faction: faction,
                    context: PawnGenerationContext.NonPlayer,
                    tile: tile,
                    mustBeCapableOfViolence: true));
                if (boss != null)
                {
                    outPawns.Add(boss);
                    remaining -= overseerKind.combatPower;
                }
            }

            remaining = Mathf.Max(remaining, 150f);
            float mechBudget = remaining * GetConfig(faction?.def).mechanoidBudgetShare;
            float escortBudget = remaining - mechBudget;

            int spawnedMechs = SpawnWeightedForce(
                mechBudget,
                budget => GetEligibleCombatMechanoids(totalPoints, budget),
                faction,
                tile,
                outPawns,
                out float unusedMechPoints);

            PawnKindDef fallbackMechKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("Mech_Militor")
                ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("Mech_Scyther");
            while (spawnedMechs < 2 && fallbackMechKind != null)
            {
                Pawn fallbackMech = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    kind: fallbackMechKind,
                    faction: faction,
                    context: PawnGenerationContext.NonPlayer,
                    tile: tile,
                    mustBeCapableOfViolence: true));
                if (fallbackMech == null)
                {
                    break;
                }

                outPawns.Add(fallbackMech);
                spawnedMechs++;
            }

            float totalEscortBudget = escortBudget + Mathf.Max(0f, unusedMechPoints);
            SpawnWeightedForce(
                totalEscortBudget,
                budget => GetEligiblePersonaEscorts(totalPoints, budget, minTierCombatPower: 85f),
                faction,
                tile,
                outPawns,
                out float leftoverEscortPoints);

            if (leftoverEscortPoints >= 45f)
            {
                SpawnWeightedForce(
                    leftoverEscortPoints,
                    budget => GetEligibleCombatMechanoids(totalPoints, budget),
                    faction,
                    tile,
                    outPawns,
                    out _);
            }

            return outPawns;
        }

        public static List<Pawn> BuildMechanoidAuxiliaForce(Faction faction, PlanetTile tile, float rawPoints)
        {
            var outPawns = new List<Pawn>();
            float totalPoints = Mathf.Max(rawPoints, 250f);
            float mechBudget = totalPoints * GetConfig(faction?.def).auxiliaMechanoidBudgetShare;
            float personaBudget = totalPoints - mechBudget;

            int spawnedMechs = SpawnWeightedForce(
                mechBudget,
                budget => GetEligibleCombatMechanoids(totalPoints, budget),
                faction,
                tile,
                outPawns,
                out float unusedMechPoints);

            PawnKindDef fallbackMechKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("Mech_Militor")
                ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("Mech_Scyther");
            if (spawnedMechs == 0 && fallbackMechKind != null)
            {
                Pawn fallbackMech = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    kind: fallbackMechKind,
                    faction: faction,
                    context: PawnGenerationContext.NonPlayer,
                    tile: tile,
                    mustBeCapableOfViolence: true));
                if (fallbackMech != null)
                {
                    outPawns.Add(fallbackMech);
                }
            }

            SpawnWeightedForce(
                personaBudget + Mathf.Max(0f, unusedMechPoints),
                budget => GetEligiblePersonaEscorts(totalPoints, budget),
                faction,
                tile,
                outPawns,
                out _);

            return outPawns;
        }

        public static int SpawnWeightedForce(
            float budget,
            System.Func<float, List<(PawnKindDef Kind, float Weight)>> candidateSelector,
            Faction faction,
            PlanetTile tile,
            List<Pawn> outPawns,
            out float remainingBudget)
        {
            remainingBudget = budget;
            int spawned = 0;
            int guard = 0;
            while (remainingBudget > 40f && guard++ < 60)
            {
                List<(PawnKindDef Kind, float Weight)> candidates = candidateSelector(remainingBudget);
                if (candidates == null || candidates.Count == 0)
                {
                    break;
                }

                if (!candidates.TryRandomElementByWeight(c => c.Weight, out var chosen) || chosen.Kind == null)
                {
                    break;
                }

                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    kind: chosen.Kind,
                    faction: faction,
                    context: PawnGenerationContext.NonPlayer,
                    tile: tile,
                    mustBeCapableOfViolence: true));
                if (p != null)
                {
                    outPawns.Add(p);
                    spawned++;
                }

                remainingBudget -= Mathf.Max(25f, chosen.Kind.combatPower);
            }

            return spawned;
        }

        public static int TryTriggerOverseerCommandFeedback(Pawn overseer, Map map)
        {
            if (overseer == null || map == null || !IsMechanitorOverseer(overseer))
            {
                return 0;
            }

            Faction playerFaction = Current.Game != null ? Faction.OfPlayerSilentFail : null;
            if (overseer.Faction == null || overseer.Faction == playerFaction)
            {
                return 0;
            }

            CompPersonaFrame comp = overseer.TryGetComp<CompPersonaFrame>();
            if (comp != null)
            {
                if (comp.commandFeedbackTriggered)
                {
                    return 0;
                }

                comp.commandFeedbackTriggered = true;
            }

            IReadOnlyList<Pawn> allPawns = map.mapPawns?.AllPawnsSpawned;
            if (allPawns == null || allPawns.Count == 0)
            {
                return 0;
            }

            var targets = new List<Pawn>();
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn candidate = allPawns[i];
                if (candidate != null
                    && candidate != overseer
                    && !candidate.Dead
                    && !candidate.Downed
                    && candidate.Faction == overseer.Faction
                    && candidate.RaceProps != null
                    && candidate.RaceProps.IsMechanoid)
                {
                    targets.Add(candidate);
                }
            }

            if (targets.Count == 0)
            {
                return 0;
            }

            HediffDef overclockDef = PersonaDefOf.PP_Hediff_MechOverclock
                ?? DefDatabase<HediffDef>.GetNamedSilentFail("PP_Hediff_MechOverclock");

            for (int i = 0; i < targets.Count; i++)
            {
                Pawn mech = targets[i];
                if (overclockDef != null && mech.health?.hediffSet != null)
                {
                    Hediff existing = mech.health.hediffSet.GetFirstHediffOfDef(overclockDef);
                    if (existing != null)
                    {
                        mech.health.RemoveHediff(existing);
                    }
                }

                if (DamageDefOf.EMP != null)
                {
                    mech.TakeDamage(new DamageInfo(DamageDefOf.EMP, FeedbackEmpDamage, instigator: overseer));
                }
            }

            if (Current.Game != null)
            {
                Messages.Message(
                    "PP_OverseerCommandLinkSevered".Translate(overseer.LabelShortCap, targets.Count),
                    targets[0],
                    MessageTypeDefOf.PositiveEvent);
            }

            return targets.Count;
        }
    }

    public class RaidStrategyWorker_OverseerAssault : RaidStrategyWorker_ImmediateAttack
    {
        public override float MinimumPoints(Faction faction, PawnGroupKindDef groupKind)
        {
            return PersonaOverseerUtility.IsPersonaCollectiveFaction(faction) ? 400f : 999999f;
        }

        public override bool CanUseWith(IncidentParms parms, PawnGroupKindDef groupKind)
        {
            if (parms == null || !ModsConfig.BiotechActive || !PersonaOverseerUtility.IsPersonaCollectiveFaction(parms.faction))
            {
                return false;
            }

            if (parms.forced)
            {
                return true;
            }

            return parms.points >= PersonaOverseerUtility.MinOverseerRaidPoints && base.CanUseWith(parms, groupKind);
        }

        public override List<Pawn> SpawnThreats(IncidentParms parms)
        {
            if (parms == null || !(parms.target is Map map))
            {
                return null;
            }

            List<Pawn> pawns = PersonaOverseerUtility.BuildOverseerAssaultForce(parms.faction, map.Tile, parms.points);
            if (pawns.Count == 0)
            {
                return null;
            }

            parms.raidArrivalMode?.Worker?.Arrive(pawns, parms);
            PersonaOverseerUtility.PrepareSpawnedRaidMechanoids(pawns, applyOverclock: true);
            return pawns;
        }
    }

    public class RaidStrategyWorker_MechanoidAuxilia : RaidStrategyWorker_ImmediateAttack
    {
        public override float MinimumPoints(Faction faction, PawnGroupKindDef groupKind)
        {
            return PersonaOverseerUtility.IsPersonaCollectiveFaction(faction) ? 250f : 999999f;
        }

        public override bool CanUseWith(IncidentParms parms, PawnGroupKindDef groupKind)
        {
            if (parms == null || !ModsConfig.BiotechActive || !PersonaOverseerUtility.IsPersonaCollectiveFaction(parms.faction))
            {
                return false;
            }

            if (parms.forced)
            {
                return true;
            }

            return parms.points >= 350f && base.CanUseWith(parms, groupKind);
        }

        public override List<Pawn> SpawnThreats(IncidentParms parms)
        {
            if (parms == null || !(parms.target is Map map))
            {
                return null;
            }

            List<Pawn> pawns = PersonaOverseerUtility.BuildMechanoidAuxiliaForce(parms.faction, map.Tile, parms.points);
            if (pawns.Count == 0)
            {
                return null;
            }

            parms.raidArrivalMode?.Worker?.Arrive(pawns, parms);
            PersonaOverseerUtility.PrepareSpawnedRaidMechanoids(pawns, applyOverclock: false);
            return pawns;
        }
    }

    public class PawnGroupKindWorker_OverseerAssault : PawnGroupKindWorker_Normal
    {
        public override float MinPointsToGenerateAnything(PawnGroupMaker groupMaker, FactionDef faction, PawnGroupMakerParms parms = null)
        {
            return 350f;
        }

        public override bool CanGenerateFrom(PawnGroupMakerParms parms, PawnGroupMaker groupMaker)
        {
            return parms != null
                && groupMaker?.kindDef != null
                && groupMaker.kindDef.defName == "PP_OverseerAssault"
                && PersonaDefOf.PP_Persona_MechanitorOverseer != null;
        }

        protected override void GeneratePawns(
            PawnGroupMakerParms parms,
            PawnGroupMaker groupMaker,
            List<Pawn> outPawns,
            bool errorOnZeroResults = true)
        {
            if (parms == null || outPawns == null)
            {
                return;
            }

            List<Pawn> built = PersonaOverseerUtility.BuildOverseerAssaultForce(parms.faction, parms.tile, parms.points);
            outPawns.AddRange(built);
        }
    }

    public class IncidentWorker_PersonaOverseerRaid : IncidentWorker_RaidEnemy
    {
        protected override bool CanFireNowSub(IncidentParms parms)
        {
            if (!ModsConfig.BiotechActive || Find.FactionManager == null)
            {
                return false;
            }

            bool hasPersonaFaction = Find.FactionManager.AllFactionsListForReading.Any(
                f => f != null && !f.defeated && PersonaOverseerUtility.IsPersonaCollectiveFaction(f) && f.HostileTo(Faction.OfPlayer));
            if (!hasPersonaFaction)
            {
                return false;
            }

            return base.CanFireNowSub(parms);
        }

        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate = false)
        {
            return PersonaOverseerUtility.IsPersonaCollectiveFaction(f)
                && base.FactionCanBeGroupSource(f, parms, desperate);
        }

        protected override bool TryResolveRaidFaction(IncidentParms parms)
        {
            if (parms.faction != null && PersonaOverseerUtility.IsPersonaCollectiveFaction(parms.faction) && parms.faction.HostileTo(Faction.OfPlayer))
            {
                return true;
            }

            List<Faction> candidates = Find.FactionManager?.AllFactionsListForReading
                ?.Where(f => FactionCanBeGroupSource(f, parms, desperate: true))
                .ToList();
            if (candidates != null && candidates.Count > 0 && candidates.TryRandomElement(out Faction picked))
            {
                parms.faction = picked;
                return true;
            }

            return false;
        }

        public override void ResolveRaidStrategy(IncidentParms parms, PawnGroupKindDef groupKind)
        {
            RaidStrategyDef overseerStrat = PersonaDefOf.PP_OverseerAssaultStrategy
                ?? DefDatabase<RaidStrategyDef>.GetNamedSilentFail("PP_OverseerAssaultStrategy");
            if (overseerStrat != null)
            {
                parms.raidStrategy = overseerStrat;
                return;
            }

            base.ResolveRaidStrategy(parms, groupKind);
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            RaidStrategyDef overseerStrat = PersonaDefOf.PP_OverseerAssaultStrategy
                ?? DefDatabase<RaidStrategyDef>.GetNamedSilentFail("PP_OverseerAssaultStrategy");
            if (overseerStrat != null)
            {
                parms.raidStrategy = overseerStrat;
            }

            return base.TryExecuteWorker(parms);
        }
    }
}
