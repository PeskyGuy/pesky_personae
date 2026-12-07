using System.Collections.Generic;
using System.Text;
using PeskyPersonae.Core;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Production
{
    public class AmalgamatorTargetOption
    {
        public ThingDef thingDef;
        public int yieldCount = 15;
        public int cellsRequired = 8;
        public int wastepacksProduced = 0;
        public ResearchProjectDef requiredResearch;

        public bool IsUnlocked => requiredResearch == null || requiredResearch.IsFinished;

        public static bool IsAllowedInorganicThingDef(ThingDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (def.IsIngestible
                || def.IsMeat
                || def.IsLeather
                || def.IsCorpse
                || def.IsDrug
                || def.IsMedicine
                || def.plant != null
                || def.race != null)
            {
                return false;
            }

            return true;
        }

        public bool IsValidConfig()
        {
            return IsAllowedInorganicThingDef(thingDef) && yieldCount > 0 && cellsRequired > 0;
        }
    }

    public class CompProperties_Amalgamator : CompProperties
    {
        public float radius = 7.9f;
        public float daysToRadius = 10f;
        public TerrainDef substrateTerrainDef;
        public ThingDef substrateRockDef;
        public ThingDef wasteChunkDef;
        public int cellsPerWasteChunk = 6;
        public int wastepacksPerBatch = 2;
        public int exhaustedReactorWastepackIntervalTicks = 30000;
        public int rareTickInterval = 250;
        public Color progressRingColor = new Color(0.95f, 0.62f, 0.25f);
        public Color exhaustedOverlayColor = new Color(0.92f, 0.28f, 0.16f);
        public float exhaustedOverlayOpacity = 0.42f;
        public List<AmalgamatorTargetOption> targets = new List<AmalgamatorTargetOption>();

        public CompProperties_Amalgamator()
        {
            compClass = typeof(CompAmalgamator);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string err in base.ConfigErrors(parentDef))
            {
                yield return err;
            }

            if (radius <= 0f)
            {
                yield return $"{parentDef?.defName}: CompProperties_Amalgamator radius must be > 0.";
            }

            if (daysToRadius <= 0f)
            {
                yield return $"{parentDef?.defName}: CompProperties_Amalgamator daysToRadius must be > 0.";
            }

            if (substrateTerrainDef == null)
            {
                yield return $"{parentDef?.defName}: CompProperties_Amalgamator requires substrateTerrainDef.";
            }

            if (cellsPerWasteChunk < 1)
            {
                yield return $"{parentDef?.defName}: CompProperties_Amalgamator cellsPerWasteChunk must be >= 1.";
            }

            if (wastepacksPerBatch < 0)
            {
                yield return $"{parentDef?.defName}: CompProperties_Amalgamator wastepacksPerBatch must be >= 0.";
            }

            if (exhaustedReactorWastepackIntervalTicks < 0)
            {
                yield return $"{parentDef?.defName}: CompProperties_Amalgamator exhaustedReactorWastepackIntervalTicks must be >= 0.";
            }

            if (targets == null || targets.Count == 0)
            {
                yield return $"{parentDef?.defName}: CompProperties_Amalgamator must define at least one inorganic target.";
            }
            else
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    AmalgamatorTargetOption opt = targets[i];
                    if (opt == null || !opt.IsValidConfig())
                    {
                        yield return $"{parentDef?.defName}: CompProperties_Amalgamator target #{i} ({opt?.thingDef?.defName ?? "null"}) is invalid or organic.";
                    }
                }
            }
        }
    }

    public class PlaceWorker_ShowAmalgamatorRadius : PlaceWorker
    {
        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            CompProperties_Amalgamator props = def?.GetCompProperties<CompProperties_Amalgamator>();
            if (props != null && props.radius > 0f)
            {
                GenDraw.DrawRadiusRing(center, props.radius);
            }

            Find.CurrentMap?.GetComponent<MapComponent_AmalgamatorOverlay>()?.MarkForDraw();
        }
    }

    public class CompAmalgamator : ThingComp, IThingGlower
    {
        private const float TicksPerDay = 60000f;
        private const int RareTickInterval = 250;
        private const int TuneGizmoGroupKey = 749182501;

        private CompPowerTrader powerComp;
        private CompFlickable flickableComp;
        private CompBreakdownable breakdownableComp;
        private CompStunnable stunnableComp;
        private CompGlower glowerComp;
        private bool lastLitState;

        public int progressTicks;
        public ThingDef selectedTargetDef;
        public float batchProgress;
        public int chunkCellCounter;
        public int totalCellsAmalgamated;
        public int exhaustedWasteTicks;
        public bool areaExhausted;
        public bool exhaustedNotified;

        public CompProperties_Amalgamator Props => (CompProperties_Amalgamator)props;

        public bool IsSelfPowered => powerComp is CompPowerPlant
            || (powerComp?.Props != null && powerComp.Props.PowerConsumption < 0f);

        public bool IsStunned => stunnableComp?.StunHandler != null && stunnableComp.StunHandler.Stunned;

        public bool ShouldBeLitNow() => IsPowered;

        public bool IsPowered
        {
            get
            {
                if (flickableComp != null && !flickableComp.SwitchIsOn)
                {
                    return false;
                }

                if (breakdownableComp != null && breakdownableComp.BrokenDown)
                {
                    return false;
                }

                if (IsStunned)
                {
                    return false;
                }

                return IsSelfPowered || powerComp == null || powerComp.PowerOn;
            }
        }

        public int TotalTicksToMaxRadius => Mathf.Max(RareTickInterval, Mathf.RoundToInt(Props.daysToRadius * TicksPerDay));

        public float CurrentRadius => ComputeCurrentRadius(progressTicks, Props.radius, Props.daysToRadius);

        public TerrainDef SubstrateDef => Props.substrateTerrainDef
            ?? PersonaDefOf.PP_MechanoidSubstrate
            ?? DefDatabase<TerrainDef>.GetNamedSilentFail("PP_MechanoidSubstrate");

        public ThingDef WasteChunkDef => Props.wasteChunkDef
            ?? PersonaDefOf.PP_Chunk_MechanoidSubstrate
            ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Chunk_MechanoidSubstrate");

        public static float ComputeCurrentRadius(int ticks, float maxRadius, float daysToRadius)
        {
            if (maxRadius <= 0f || daysToRadius <= 0f || ticks <= 0)
            {
                return 0f;
            }

            float total = daysToRadius * TicksPerDay;
            float frac = Mathf.Clamp01(ticks / total);
            return maxRadius * frac;
        }

        public static float ComputeProgressDeltaPerCell(int cellsRequired)
        {
            return cellsRequired > 0 ? 1f / cellsRequired : 0f;
        }

        public static int ResolveBatchWastepacks(AmalgamatorTargetOption target, CompProperties_Amalgamator props)
        {
            if (target != null && target.wastepacksProduced > 0)
            {
                return target.wastepacksProduced;
            }

            return props != null && props.wastepacksPerBatch > 0 ? props.wastepacksPerBatch : 0;
        }

        public static bool IsTerrainEligibleForAmalgamation(TerrainDef terrain, TerrainDef substrateDef)
        {
            if (terrain == null || terrain == substrateDef)
            {
                return false;
            }

            if (!terrain.natural
                || terrain.IsWater
                || terrain.IsRiver
                || terrain.bridge
                || terrain.passability == Traversability.Impassable)
            {
                return false;
            }

            return true;
        }

        public ThingDef SubstrateRockDef => PersonaDefOf.PP_MechanoidSubstrateRock
            ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_MechanoidSubstrateRock");

        /// <summary>
        /// True for raw natural mountain rock that may be fused into mechanoid substrate rock.
        /// Never converts smoothed walls, ore/resource veins, or rock that is already substrate.
        /// </summary>
        public static bool IsNaturalRockConvertible(ThingDef rockDef, ThingDef substrateRockDef)
        {
            if (rockDef == null || substrateRockDef == null || rockDef == substrateRockDef)
            {
                return false;
            }

            BuildingProperties b = rockDef.building;
            if (b == null || !b.isNaturalRock || b.isResourceRock)
            {
                return false;
            }

            if (b.unsmoothedThing != null
                || (rockDef.defName != null && rockDef.defName.StartsWith("Smoothed", System.StringComparison.Ordinal)))
            {
                return false;
            }

            return true;
        }

        public static bool CanAmalgamateCell(Map map, IntVec3 cell, TerrainDef substrateDef)
        {
            return CanAmalgamateCell(map, cell, substrateDef, null);
        }

        public static bool CanAmalgamateCell(Map map, IntVec3 cell, TerrainDef substrateDef, ThingDef substrateRockDef)
        {
            if (map == null || !cell.InBounds(map))
            {
                return false;
            }

            Building edifice = cell.GetEdifice(map);
            if (edifice?.def != null && IsNaturalRockConvertible(edifice.def, substrateRockDef))
            {
                return true;
            }

            TerrainDef terrain = map.terrainGrid?.TerrainAt(cell);
            if (!IsTerrainEligibleForAmalgamation(terrain, substrateDef))
            {
                return false;
            }

            if (edifice != null && edifice.def != null && edifice.def.passability == Traversability.Impassable)
            {
                return false;
            }

            return true;
        }

        public AmalgamatorTargetOption GetActiveTarget()
        {
            List<AmalgamatorTargetOption> list = Props?.targets;
            if (list == null || list.Count == 0)
            {
                return null;
            }

            if (selectedTargetDef != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    AmalgamatorTargetOption opt = list[i];
                    if (opt != null && opt.thingDef == selectedTargetDef && opt.IsValidConfig() && opt.IsUnlocked)
                    {
                        return opt;
                    }
                }
            }

            for (int i = 0; i < list.Count; i++)
            {
                AmalgamatorTargetOption opt = list[i];
                if (opt != null && opt.IsValidConfig() && opt.IsUnlocked)
                {
                    selectedTargetDef = opt.thingDef;
                    return opt;
                }
            }

            return null;
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            powerComp = parent.GetComp<CompPowerTrader>();
            flickableComp = parent.GetComp<CompFlickable>();
            breakdownableComp = parent.GetComp<CompBreakdownable>();
            stunnableComp = parent.GetComp<CompStunnable>();
            glowerComp = parent.GetComp<CompGlower>();
            GetActiveTarget();
            if (!respawningAfterLoad)
            {
                areaExhausted = false;
                exhaustedNotified = false;
                exhaustedWasteTicks = 0;
            }
            UpdatePowerDraw();
            lastLitState = IsPowered;
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
            // Reset expanding radius when uninstalled/moved so relocating starts fresh on new ground.
            progressTicks = 0;
            areaExhausted = false;
            exhaustedNotified = false;
            exhaustedWasteTicks = 0;
        }

        public override void CompTick()
        {
            base.CompTick();
            if (parent?.Map != null && glowerComp != null)
            {
                bool litNow = IsPowered;
                if (litNow != lastLitState)
                {
                    lastLitState = litNow;
                    glowerComp.UpdateLit(parent.Map);
                }
            }

            if (parent != null && parent.IsHashIntervalTick(RareTickInterval))
            {
                RunAmalgamationStep();
            }
        }

        public override void CompTickRare()
        {
            base.CompTickRare();
            RunAmalgamationStep();
        }

        private void RunAmalgamationStep()
        {
            if (!parent.Spawned || parent.Map == null)
            {
                return;
            }

            if (!IsPowered)
            {
                UpdatePowerDraw();
                return;
            }

            if (areaExhausted)
            {
                if (Props.exhaustedReactorWastepackIntervalTicks > 0)
                {
                    exhaustedWasteTicks += RareTickInterval;
                    while (exhaustedWasteTicks >= Props.exhaustedReactorWastepackIntervalTicks)
                    {
                        exhaustedWasteTicks -= Props.exhaustedReactorWastepackIntervalTicks;
                        PersonaWasteUtility.EmitWastepacks(parent, 1);
                    }
                }

                UpdatePowerDraw();
                return;
            }

            AmalgamatorTargetOption target = GetActiveTarget();
            if (target == null)
            {
                UpdatePowerDraw();
                return;
            }

            int totalTicks = TotalTicksToMaxRadius;
            progressTicks = Mathf.Min(totalTicks, progressTicks + RareTickInterval);

            int convertedNow = ProcessCellsInCurrentRadius(parent.Map, target);
            if (convertedNow > 0 && Props.radius > 0f)
            {
                FleckMaker.ThrowMicroSparks(parent.DrawPos, parent.Map);
            }

            if (progressTicks >= totalTicks && !HasAnyEligibleCellInMaxRadius(parent.Map))
            {
                areaExhausted = true;
                if (!exhaustedNotified && parent.Faction == Faction.OfPlayer)
                {
                    exhaustedNotified = true;
                    Messages.Message("PP_AmalgamatorExhaustedMsg".Translate(), parent, MessageTypeDefOf.NeutralEvent);
                }
            }

            UpdatePowerDraw();
        }

        private int ProcessCellsInCurrentRadius(Map map, AmalgamatorTargetOption target)
        {
            TerrainDef substrate = SubstrateDef;
            if (substrate == null)
            {
                return 0;
            }

            float radiusNow = CurrentRadius;
            if (radiusNow < 0.5f)
            {
                return 0;
            }

            int cellCount = GenRadial.NumCellsInRadius(radiusNow);
            CellRect buildingRect = parent.OccupiedRect();
            int converted = 0;
            float deltaPerCell = ComputeProgressDeltaPerCell(target.cellsRequired);
            ThingDef substrateRock = SubstrateRockDef;

            for (int i = 0; i < cellCount; i++)
            {
                IntVec3 cell = parent.Position + GenRadial.RadialPattern[i];
                if (!CanAmalgamateCell(map, cell, substrate, substrateRock))
                {
                    continue;
                }

                ConvertCell(map, cell, substrate, substrateRock, buildingRect);
                converted++;
                totalCellsAmalgamated++;
                batchProgress += deltaPerCell;

                while (batchProgress >= 1f)
                {
                    batchProgress -= 1f;
                    SpawnSynthesizedResource(map, target);
                }
            }

            return converted;
        }

        private void ConvertCell(Map map, IntVec3 cell, TerrainDef substrate, ThingDef substrateRock, CellRect buildingRect)
        {
            Building edifice = cell.GetEdifice(map);
            bool convertingRock = edifice?.def != null && IsNaturalRockConvertible(edifice.def, substrateRock);
            if (convertingRock)
            {
                // Swap raw mountain rock for fused substrate rock in place; Vanish so no stone chunks drop and the mountain roof stays.
                edifice.Destroy(DestroyMode.Vanish);
                GenSpawn.Spawn(ThingMaker.MakeThing(substrateRock), cell, map, WipeMode.Vanish);
            }

            if (map.terrainGrid.TerrainAt(cell) != substrate)
            {
                map.terrainGrid.SetTerrain(cell, substrate);
            }
            map.GetComponent<MapComponent_AmalgamatorOverlay>()?.NotifyTerrainChanged();

            if (convertingRock)
            {
                FleckMaker.ThrowDustPuff(cell.ToVector3Shifted(), map, 0.85f);
                return;
            }

            Plant plant = cell.GetPlant(map);
            if (plant != null && !plant.Destroyed)
            {
                plant.Destroy(DestroyMode.Vanish);
            }

            Vector3 drawVec = cell.ToVector3Shifted();
            FleckMaker.ThrowDustPuff(drawVec, map, 0.85f);
            FleckMaker.ThrowMicroSparks(drawVec, map);

            if (!buildingRect.Contains(cell) && Props.cellsPerWasteChunk > 0)
            {
                chunkCellCounter++;
                if (chunkCellCounter >= Props.cellsPerWasteChunk)
                {
                    chunkCellCounter = 0;
                    TrySpawnWasteChunk(map, cell);
                }
            }
        }

        private void TrySpawnWasteChunk(Map map, IntVec3 cell)
        {
            ThingDef chunkDef = WasteChunkDef;
            if (chunkDef == null || !cell.Standable(map) || cell.GetFirstItem(map) != null || cell.GetEdifice(map) != null)
            {
                return;
            }

            Thing chunk = ThingMaker.MakeThing(chunkDef);
            GenPlace.TryPlaceThing(chunk, cell, map, ThingPlaceMode.Direct);
        }

        private void SpawnSynthesizedResource(Map map, AmalgamatorTargetOption target)
        {
            if (target?.thingDef == null || target.yieldCount <= 0)
            {
                return;
            }

            int remaining = target.yieldCount;
            int stackLimit = target.thingDef.stackLimit > 0 ? target.thingDef.stackLimit : 75;
            while (remaining > 0)
            {
                int batch = remaining > stackLimit ? stackLimit : remaining;
                Thing product = ThingMaker.MakeThing(target.thingDef);
                product.stackCount = batch;
                GenPlace.TryPlaceThing(product, parent.Position, map, ThingPlaceMode.Near);
                remaining -= batch;
            }

            int wastepacks = ResolveBatchWastepacks(target, Props);
            if (wastepacks > 0)
            {
                PersonaWasteUtility.EmitWastepacks(parent, wastepacks);
            }
        }

        private bool HasAnyEligibleCellInMaxRadius(Map map)
        {
            TerrainDef substrate = SubstrateDef;
            if (map == null || substrate == null)
            {
                return false;
            }

            ThingDef substrateRock = SubstrateRockDef;
            int cellCount = GenRadial.NumCellsInRadius(Props.radius);
            for (int i = 0; i < cellCount; i++)
            {
                IntVec3 cell = parent.Position + GenRadial.RadialPattern[i];
                if (CanAmalgamateCell(map, cell, substrate, substrateRock))
                {
                    return true;
                }
            }

            return false;
        }

        private void UpdatePowerDraw()
        {
            if (powerComp?.Props == null)
            {
                return;
            }

            if (IsSelfPowered)
            {
                bool shouldPowerOn = (flickableComp == null || flickableComp.SwitchIsOn)
                    && (breakdownableComp == null || !breakdownableComp.BrokenDown);
                if (powerComp.PowerOn != shouldPowerOn)
                {
                    powerComp.PowerOn = shouldPowerOn;
                }

                if (powerComp is CompPowerPlant plant)
                {
                    plant.UpdateDesiredPowerOutput();
                }

                if (parent.Spawned && parent.Map != null)
                {
                    glowerComp?.UpdateLit(parent.Map);
                }
                return;
            }

            powerComp.PowerOutput = areaExhausted
                ? -powerComp.Props.idlePowerDraw
                : -powerComp.Props.PowerConsumption;
        }

        public override void PostDrawExtraSelectionOverlays()
        {
            base.PostDrawExtraSelectionOverlays();
            parent?.Map?.GetComponent<MapComponent_AmalgamatorOverlay>()?.MarkForDraw();
            if (Props.radius > 0f)
            {
                GenDraw.DrawRadiusRing(parent.Position, Props.radius);
                float cur = CurrentRadius;
                if (cur > 0.5f && cur < Props.radius - 0.1f)
                {
                    GenDraw.DrawRadiusRing(parent.Position, cur, Props.progressRingColor);
                }
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (parent.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            AmalgamatorTargetOption active = GetActiveTarget();
            string targetLabel = active?.thingDef?.LabelCap.ToString() ?? "None".Translate().ToString();
            Texture2D iconTex = active?.thingDef?.uiIcon ?? BaseContent.WhiteTex;

            yield return new Command_Action
            {
                defaultLabel = "PP_AmalgamatorTuneGizmo".Translate(targetLabel),
                defaultDesc = "PP_AmalgamatorTuneGizmoDesc".Translate(),
                icon = iconTex,
                groupKey = TuneGizmoGroupKey,
                action = OpenTargetMenu
            };

            if (Prefs.DevMode && !areaExhausted)
            {
                yield return new Command_Action
                {
                    defaultLabel = "DEV: Expand +1 day",
                    action = () =>
                    {
                        progressTicks = Mathf.Min(TotalTicksToMaxRadius, progressTicks + (int)TicksPerDay);
                        CompTickRare();
                    }
                };
            }
        }

        private void OpenTargetMenu()
        {
            var options = new List<FloatMenuOption>();
            List<AmalgamatorTargetOption> list = Props?.targets;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    AmalgamatorTargetOption opt = list[i];
                    if (opt == null || !opt.IsValidConfig())
                    {
                        continue;
                    }

                    if (!opt.IsUnlocked)
                    {
                        string lockedLabel = "PP_AmalgamatorTargetLocked".Translate(
                            opt.thingDef.LabelCap,
                            opt.requiredResearch.LabelCap);
                        options.Add(new FloatMenuOption(lockedLabel, null));
                        continue;
                    }

                    ThingDef captured = opt.thingDef;
                    int batchWaste = ResolveBatchWastepacks(opt, Props);
                    string label = (batchWaste > 0 && PersonaWasteUtility.ShouldGenerateWastepacks())
                        ? "PP_AmalgamatorTargetEntryWaste".Translate(
                            opt.thingDef.LabelCap,
                            opt.yieldCount,
                            opt.cellsRequired,
                            batchWaste).ToString()
                        : "PP_AmalgamatorTargetEntry".Translate(
                            opt.thingDef.LabelCap,
                            opt.yieldCount,
                            opt.cellsRequired).ToString();
                    options.Add(new FloatMenuOption(label, () => selectedTargetDef = captured, opt.thingDef));
                }
            }

            if (options.Count > 0)
            {
                Find.WindowStack?.Add(new FloatMenu(options));
            }
        }

        public override string CompInspectStringExtra()
        {
            var sb = new StringBuilder();
            AmalgamatorTargetOption active = GetActiveTarget();
            if (active != null)
            {
                sb.AppendLine("PP_AmalgamatorTargetInspect".Translate(
                    active.thingDef.LabelCap,
                    Mathf.Clamp01(batchProgress).ToStringPercent()));
            }

            if (areaExhausted)
            {
                sb.Append("PP_AmalgamatorExhaustedInspect".Translate());
            }
            else
            {
                sb.Append("PP_AmalgamatorRadiusInspect".Translate(
                    CurrentRadius.ToString("0.0"),
                    Props.radius.ToString("0.0")));
            }

            return sb.ToString().TrimEndNewlines();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref progressTicks, "progressTicks", 0);
            Scribe_Defs.Look(ref selectedTargetDef, "selectedTargetDef");
            Scribe_Values.Look(ref batchProgress, "batchProgress", 0f);
            Scribe_Values.Look(ref chunkCellCounter, "chunkCellCounter", 0);
            Scribe_Values.Look(ref totalCellsAmalgamated, "totalCellsAmalgamated", 0);
            Scribe_Values.Look(ref exhaustedWasteTicks, "exhaustedWasteTicks", 0);
            Scribe_Values.Look(ref areaExhausted, "areaExhausted", false);
            Scribe_Values.Look(ref exhaustedNotified, "exhaustedNotified", false);
        }
    }
}
