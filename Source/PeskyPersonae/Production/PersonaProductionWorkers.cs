using System.Collections.Generic;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using RimWorld;
using Verse;

namespace PeskyPersonae.Production
{
    public class PersonaWasteExtension : DefModExtension
    {
        public int wastepacksProduced = 1;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
            {
                yield return err;
            }

            if (wastepacksProduced < 0)
            {
                yield return $"PersonaWasteExtension wastepacksProduced ({wastepacksProduced}) cannot be negative.";
            }
        }
    }

    public class PersonaAssemblyExtension : DefModExtension
    {
        public PawnKindDef pawnKindDef;
        public int spawnCount = 1;
        public int wastepacksProduced = 2;
        // 0 = auto-detect from core; 1-4 = forced tier.
        public int forcedCoreTier = 0;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
            {
                yield return err;
            }

            if (pawnKindDef == null)
            {
                yield return "PersonaAssemblyExtension requires a valid pawnKindDef.";
            }

            if (spawnCount < 1)
            {
                yield return $"PersonaAssemblyExtension spawnCount ({spawnCount}) must be at least 1.";
            }

            if (wastepacksProduced < 0)
            {
                yield return $"PersonaAssemblyExtension wastepacksProduced ({wastepacksProduced}) cannot be negative.";
            }

            if (forcedCoreTier < 0 || forcedCoreTier > 4)
            {
                yield return $"PersonaAssemblyExtension forcedCoreTier ({forcedCoreTier}) must be between 0 and 4.";
            }
        }
    }

    public class RecipeWorker_AssemblePersona : RecipeWorker
    {
        public static int DetectInstalledCoreTier(List<Thing> ingredients, int forcedCoreTier, int defaultChassisTier)
        {
            if (forcedCoreTier >= 1 && forcedCoreTier <= 4)
            {
                return forcedCoreTier;
            }

            int detected = 0;
            if (ingredients != null)
            {
                for (int i = 0; i < ingredients.Count; i++)
                {
                    if (PersonaUtility.TryParseCoreTierFromDefName(ingredients[i]?.def?.defName, out int tier)
                        && tier > detected)
                    {
                        detected = tier;
                    }
                }
            }

            if (detected >= 1 && detected <= 4)
            {
                return detected;
            }

            return defaultChassisTier >= 1 && defaultChassisTier <= 4 ? defaultChassisTier : 1;
        }

        public static List<Pawn> SpawnAssembledPersonae(
            PersonaAssemblyExtension ext,
            Pawn worker,
            List<Thing> ingredients,
            IBillGiver billGiver)
        {
            if (ext?.pawnKindDef == null)
            {
                return new List<Pawn>();
            }

            return SpawnAssembledPersonae(
                ext.pawnKindDef,
                ext.spawnCount,
                ext.wastepacksProduced,
                worker,
                ingredients,
                billGiver as Thing,
                useGestationMessage: false,
                forcedCoreTier: ext.forcedCoreTier);
        }

        public static Pawn GenerateFreshPersonaPawn(
            PawnKindDef pawnKindDef,
            int installedCoreTier,
            Faction targetFaction,
            CompPersonaIdentity storedIdentity = null)
        {
            if (pawnKindDef == null)
            {
                return null;
            }

            var request = new PawnGenerationRequest(
                kind: pawnKindDef,
                faction: targetFaction ?? Faction.OfPlayerSilentFail,
                context: PawnGenerationContext.NonPlayer,
                forceGenerateNewPawn: true,
                allowDead: false,
                allowDowned: false,
                canGeneratePawnRelations: false,
                allowFood: false,
                allowAddictions: false,
                fixedBiologicalAge: 0f,
                fixedChronologicalAge: 0f,
                forceNoGear: true);

            Pawn persona = PawnGenerator.GeneratePawn(request);
            if (persona == null)
            {
                return null;
            }

            PersonaUtility.SyncInstalledCoreState(persona, installedCoreTier);

            if (storedIdentity != null && storedIdentity.HasIdentity)
            {
                PersonaUtility.TryGetCoreTierExtension(persona, out PersonaTierExtension coreExt);
                storedIdentity.ApplyTo(persona, coreExt);
            }
            else
            {
                PersonaUtility.AssignColonyBuiltBackstories(persona);
                PersonaUtility.ApplyNewlyCreatedBaselineSkills(persona);
            }

            CompPersonaFrame assembledFrame = persona.TryGetComp<CompPersonaFrame>();
            if (assembledFrame != null)
            {
                assembledFrame.isForeignCore = false;
                assembledFrame.EnsureMechanicalHeadAndStyle();
            }

            Need_PersonaPower power = persona.needs?.TryGetNeed<Need_PersonaPower>();
            if (power != null)
            {
                power.CurLevelPercentage = 1f;
                power.UpdatePowerHediffs(persona.TryGetComp<CompPersonaFrame>());
            }

            Faction playerFaction = Faction.OfPlayerSilentFail;
            if (playerFaction != null && persona.Faction == playerFaction && persona.playerSettings != null)
            {
                persona.playerSettings.selfTend = true;
            }

            return persona;
        }

        public static List<Pawn> SpawnAssembledPersonae(
            PawnKindDef pawnKindDef,
            int spawnCount,
            int wastepacksProduced,
            Pawn worker,
            List<Thing> ingredients,
            Thing benchThing,
            bool useGestationMessage = false,
            int forcedCoreTier = 0)
        {
            var spawned = new List<Pawn>();
            if (pawnKindDef == null)
            {
                return spawned;
            }

            Map map = benchThing?.Map ?? worker?.Map;
            if (map == null)
            {
                return spawned;
            }

            IntVec3 spawnCell = (benchThing != null && benchThing.def.hasInteractionCell && benchThing.InteractionCell.InBounds(map))
                ? benchThing.InteractionCell
                : (benchThing?.Position ?? worker.Position);

            List<CompPersonaIdentity> storedIdentities = FindStoredIdentities(ingredients);
            Faction targetFaction = worker?.Faction ?? benchThing?.Faction ?? Faction.OfPlayer;
            worker?.TryGetComp<PeskyPersonae.Needs.CompPersonaFrame>()?.TryAddFieldTelemetryBurst(TelemetryBurstKind.TechnicalOperation);
            int defaultChassisTier = PersonaUtility.TryGetTierExtension(pawnKindDef.race, out PersonaTierExtension raceExt)
                ? (int)raceExt.TierKind
                : 1;
            int installedCoreTier = DetectInstalledCoreTier(ingredients, forcedCoreTier, defaultChassisTier);

            int count = spawnCount < 1 ? 1 : spawnCount;
            for (int i = 0; i < count; i++)
            {
                CompPersonaIdentity identity = i < storedIdentities.Count ? storedIdentities[i] : null;
                Pawn persona = GenerateFreshPersonaPawn(pawnKindDef, installedCoreTier, targetFaction, identity);
                if (persona == null)
                {
                    continue;
                }

                IntVec3 cell = CellFinder.StandableCellNear(spawnCell, map, 3f);
                if (!cell.IsValid)
                {
                    cell = spawnCell;
                }

                GenSpawn.Spawn(persona, cell, map, WipeMode.VanishOrMoveAside);
                spawned.Add(persona);
            }

            if (benchThing != null && wastepacksProduced > 0)
            {
                PersonaWasteUtility.EmitWastepacks(benchThing, wastepacksProduced);
            }

            if (spawned.Count == 1)
            {
                bool restored = storedIdentities.Count > 0 && storedIdentities[0].HasIdentity;
                string msgKey;
                if (useGestationMessage)
                {
                    msgKey = restored
                        ? "PP_GestationRestoredCore"
                        : "PP_GestationCompleted";
                }
                else
                {
                    msgKey = restored
                        ? "PP_AssemblyRestoredCore"
                        : "PP_AssemblyCompletedSingle";
                }
                Messages.Message(msgKey.Translate(spawned[0].LabelShortCap), spawned[0], MessageTypeDefOf.PositiveEvent);
            }
            else if (spawned.Count > 1)
            {
                string batchKey = useGestationMessage ? "PP_GestationCompletedBatch" : "PP_AssemblyCompletedBatch";
                Messages.Message(
                    batchKey.Translate(spawned.Count, pawnKindDef.label),
                    spawned[0],
                    MessageTypeDefOf.PositiveEvent);
            }

            return spawned;
        }

        public static List<CompPersonaIdentity> FindStoredIdentities(List<Thing> ingredients)
        {
            var result = new List<CompPersonaIdentity>();
            if (ingredients == null)
            {
                return result;
            }

            for (int i = 0; i < ingredients.Count; i++)
            {
                CompPersonaIdentity comp = ingredients[i]?.TryGetComp<CompPersonaIdentity>();
                if (comp != null && comp.HasIdentity)
                {
                    result.Add(comp);
                }
            }

            return result;
        }
    }

    public class RecipeWorker_ExtractPersonaCore : Recipe_Surgery
    {
        public override bool AvailableOnNow(Thing thing, BodyPartRecord part = null)
        {
            if (!(thing is Pawn pawn) || pawn.Dead)
            {
                return false;
            }

            if (!PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension coreExt) || !coreExt.preserveCoreOnDeath)
            {
                return false;
            }

            CompPersonaFrame frameComp = pawn.TryGetComp<CompPersonaFrame>();
            if (frameComp != null && frameComp.coreExtracted)
            {
                return false;
            }

            BodyPartRecord brain = pawn.health?.hediffSet?.GetBrain();
            return brain != null;
        }

        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            if (pawn == null || !PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension coreExt))
            {
                return;
            }

            CompPersonaFrame frameComp = pawn.TryGetComp<CompPersonaFrame>();
            bool isForeign = PersonaNpcCoreSalvageUtility.IsForeignNpcCore(pawn, frameComp);

            List<Thing> spawnedItems;
            bool recoveredIntact;
            if (isForeign)
            {
                spawnedItems = PersonaNpcCoreSalvageUtility.ResolveSurgicalNpcCoreExtraction(pawn, billDoer, out recoveredIntact);
            }
            else
            {
                ThingDef coreDef = PersonaUtility.GetCoreDefForTier(coreExt.TierKind);
                if (coreDef == null)
                {
                    return;
                }

                Thing coreItem = ThingMaker.MakeThing(coreDef);
                CompPersonaIdentity identityComp = coreItem.TryGetComp<CompPersonaIdentity>();
                identityComp?.CaptureFrom(pawn);
                spawnedItems = new List<Thing> { coreItem };
                recoveredIntact = true;
            }

            if (frameComp != null)
            {
                frameComp.coreExtracted = true;
            }

            Map map = pawn.MapHeld;
            IntVec3 pos = pawn.PositionHeld;
            Thing primaryDrop = null;
            if (map != null && spawnedItems != null)
            {
                for (int i = 0; i < spawnedItems.Count; i++)
                {
                    if (spawnedItems[i] == null) continue;
                    GenPlace.TryPlaceThing(spawnedItems[i], pos, map, ThingPlaceMode.Near);
                    primaryDrop ??= spawnedItems[i];
                }
            }

            string name = pawn.LabelShortCap;
            pawn.Kill(null);

            if (isForeign)
            {
                if (recoveredIntact && primaryDrop != null)
                {
                    string doerName = billDoer != null ? billDoer.LabelShortCap : "Colony";
                    Messages.Message(
                        "PP_NpcCoreExtractedIntact".Translate(doerName, name, primaryDrop.LabelCap),
                        primaryDrop,
                        MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    Messages.Message(
                        "PP_NpcCoreExtractedSlagged".Translate(name),
                        primaryDrop,
                        MessageTypeDefOf.NeutralEvent);
                }
            }
            else if (primaryDrop != null)
            {
                Messages.Message("PP_CoreExtractedSurgery".Translate(name, primaryDrop.LabelCap), primaryDrop, MessageTypeDefOf.NeutralEvent);
            }
        }
    }
}
