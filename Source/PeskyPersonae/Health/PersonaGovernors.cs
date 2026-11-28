using System.Collections.Generic;
using PeskyPersonae.Core;
using RimWorld;
using Verse;

namespace PeskyPersonae.Health
{
    public class PersonaGovernorExtension : DefModExtension
    {
        public GeneDef moduleGeneDef;
    }

    public class HediffCompProperties_BehavioralGovernor : HediffCompProperties
    {
        public GeneDef moduleGeneDef;

        public HediffCompProperties_BehavioralGovernor()
        {
            compClass = typeof(HediffComp_BehavioralGovernor);
        }
    }

    public class HediffComp_BehavioralGovernor : HediffComp
    {
        public HediffCompProperties_BehavioralGovernor Props => (HediffCompProperties_BehavioralGovernor)props;

        public GeneDef ResolveModuleGene()
        {
            return Props?.moduleGeneDef ?? Def?.GetModExtension<PersonaGovernorExtension>()?.moduleGeneDef;
        }

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            SyncGovernorGene(Pawn, ResolveModuleGene(), add: true);
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            SyncGovernorGene(Pawn, ResolveModuleGene(), add: false);
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                SyncGovernorGene(Pawn, ResolveModuleGene(), add: true);
            }
        }

        public static void SyncGovernorGene(Pawn pawn, GeneDef geneDef, bool add)
        {
            if (pawn?.genes == null || geneDef == null || !ModsConfig.BiotechActive)
            {
                return;
            }

            Gene existing = pawn.genes.GetGene(geneDef);
            if (add)
            {
                if (existing == null)
                {
                    pawn.genes.AddGene(geneDef, xenogene: true);
                }
            }
            else if (existing != null)
            {
                pawn.genes.RemoveGene(existing);
            }
        }
    }

    public class Recipe_InstallBehavioralGovernor : Recipe_InstallImplant
    {
        public const string GovernorHediffTag = "PersonaBehavioralGovernor";

        public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
        {
            if (pawn == null || recipe?.appliedOnFixedBodyParts == null || !PersonaUtility.IsPersonaPawn(pawn))
            {
                yield break;
            }

            BodyPartRecord brain = pawn.health?.hediffSet?.GetBrain();
            if (brain != null && !pawn.health.hediffSet.PartIsMissing(brain))
            {
                Hediff existingExact = recipe.addsHediff != null
                    ? pawn.health.hediffSet.GetFirstHediffOfDef(recipe.addsHediff)
                    : null;
                if (existingExact == null)
                {
                    yield return brain;
                }
            }
        }

        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            if (pawn?.health?.hediffSet != null && recipe?.addsHediff != null)
            {
                EjectExistingGovernors(pawn, billDoer);
            }

            base.ApplyOnPawn(pawn, part, billDoer, ingredients, bill);
        }

        public static int EjectExistingGovernors(Pawn pawn, Pawn billDoer = null)
        {
            List<Hediff> hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null || hediffs.Count == 0)
            {
                return 0;
            }

            int removedCount = 0;
            Map map = billDoer?.Map ?? pawn.MapHeld;
            IntVec3 dropPos = billDoer != null && billDoer.Spawned ? billDoer.Position : pawn.PositionHeld;

            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                Hediff h = hediffs[i];
                if (h?.def?.tags == null || !h.def.tags.Contains(GovernorHediffTag))
                {
                    continue;
                }

                ThingDef chipDef = h.def.spawnThingOnRemoved;
                pawn.health.RemoveHediff(h);
                removedCount++;

                if (chipDef != null && map != null && dropPos.IsValid && dropPos.InBounds(map))
                {
                    Thing chip = ThingMaker.MakeThing(chipDef);
                    GenPlace.TryPlaceThing(chip, dropPos, map, ThingPlaceMode.Near);
                }
            }

            return removedCount;
        }
    }
}
