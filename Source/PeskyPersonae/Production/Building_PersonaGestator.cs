using System;
using System.Collections.Generic;
using System.Text;
using System.Xml;
using PeskyPersonae.Core;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace PeskyPersonae.Production
{
    public class PersonaGestationExtension : DefModExtension
    {
        public PawnKindDef pawnKindDef;
        public int cycles = 4;
        public int ticksPerCycle = 30000;
        public int wastepacksPerCycle = 1;
        public int spawnCount = 1;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
            {
                yield return err;
            }

            if (pawnKindDef == null)
            {
                yield return "PersonaGestationExtension requires a valid pawnKindDef.";
            }

            if (cycles < 1)
            {
                yield return $"PersonaGestationExtension cycles ({cycles}) must be at least 1.";
            }

            if (ticksPerCycle < 1)
            {
                yield return $"PersonaGestationExtension ticksPerCycle ({ticksPerCycle}) must be positive.";
            }

            if (wastepacksPerCycle < 0)
            {
                yield return $"PersonaGestationExtension wastepacksPerCycle ({wastepacksPerCycle}) cannot be negative.";
            }

            if (spawnCount < 1)
            {
                yield return $"PersonaGestationExtension spawnCount ({spawnCount}) must be at least 1.";
            }
        }
    }

    public static class PersonaGestationMath
    {
        public const int DefaultCycles = 4;
        public const int DefaultTicksPerCycle = 30000;

        public static int ComputeTotalTicks(int cycles, int ticksPerCycle)
        {
            int c = cycles < 1 ? 1 : cycles;
            int t = ticksPerCycle < 1 ? 1 : ticksPerCycle;
            return c * t;
        }

        public static int ComputeTotalRemainingTicks(int cyclesCompleted, int totalCycles, float remainingTicksInCycle, int ticksPerCycle)
        {
            int total = totalCycles < 1 ? 1 : totalCycles;
            int done = cyclesCompleted < 0 ? 0 : cyclesCompleted;
            if (done >= total)
            {
                return 0;
            }

            int fullCyclesLeft = total - done - 1;
            int current = remainingTicksInCycle > 0f ? (int)Math.Ceiling(remainingTicksInCycle) : 0;
            int perCycle = ticksPerCycle < 1 ? 1 : ticksPerCycle;
            return (fullCyclesLeft * perCycle) + current;
        }

        public static float ComputeOverallProgress(int cyclesCompleted, int totalCycles, float remainingTicksInCycle, int ticksPerCycle)
        {
            int totalTicks = ComputeTotalTicks(totalCycles, ticksPerCycle);
            int remaining = ComputeTotalRemainingTicks(cyclesCompleted, totalCycles, remainingTicksInCycle, ticksPerCycle);
            float pct = 1f - ((float)remaining / totalTicks);
            if (pct < 0f)
            {
                return 0f;
            }
            return pct > 1f ? 1f : pct;
        }

        public static bool AdvanceTick(
            ref float remainingTicksInCycle,
            ref int cyclesCompleted,
            int totalCycles,
            int ticksPerCycle,
            out bool cycleCompleted,
            out bool allCyclesCompleted)
        {
            cycleCompleted = false;
            allCyclesCompleted = false;

            int total = totalCycles < 1 ? 1 : totalCycles;
            int perCycle = ticksPerCycle < 1 ? 1 : ticksPerCycle;

            if (cyclesCompleted >= total)
            {
                allCyclesCompleted = true;
                return false;
            }

            remainingTicksInCycle -= 1f;
            if (remainingTicksInCycle > 0f)
            {
                return true;
            }

            cyclesCompleted++;
            cycleCompleted = true;

            if (cyclesCompleted >= total)
            {
                remainingTicksInCycle = 0f;
                allCyclesCompleted = true;
            }
            else
            {
                remainingTicksInCycle = perCycle;
            }

            return true;
        }
    }

    public class Bill_PersonaGestator : Bill_Autonomous
    {
        private int cyclesCompleted;

        public Building_WorkTableAutonomous Gestator => billStack?.billGiver as Building_WorkTableAutonomous;

        public PersonaGestationExtension GestationExt => recipe?.GetModExtension<PersonaGestationExtension>();

        public int TotalCycles => GestationExt != null && GestationExt.cycles > 0
            ? GestationExt.cycles
            : PersonaGestationMath.DefaultCycles;

        public int TicksPerCycle => GestationExt != null && GestationExt.ticksPerCycle > 0
            ? GestationExt.ticksPerCycle
            : (recipe != null && recipe.formingTicks > 0 ? recipe.formingTicks : PersonaGestationMath.DefaultTicksPerCycle);

        public int CyclesCompleted => cyclesCompleted;

        public int CurrentCycleDisplay => Math.Min(cyclesCompleted + 1, TotalCycles);

        public int TotalRemainingTicks => state == FormingState.Forming
            ? PersonaGestationMath.ComputeTotalRemainingTicks(cyclesCompleted, TotalCycles, formingTicks, TicksPerCycle)
            : 0;

        public float OverallProgress => state == FormingState.Forming
            ? PersonaGestationMath.ComputeOverallProgress(cyclesCompleted, TotalCycles, formingTicks, TicksPerCycle)
            : (state == FormingState.Formed ? 1f : 0f);

        public Bill_PersonaGestator()
        {
        }

        public Bill_PersonaGestator(RecipeDef recipe, Precept_ThingStyle precept = null)
            : base(recipe, precept)
        {
        }

        public override bool ShouldDoNow()
        {
            Building_WorkTableAutonomous gestator = Gestator;
            if (gestator != null && gestator.ActiveBill != null && gestator.ActiveBill != this)
            {
                return false;
            }

            if (state == FormingState.Forming || state == FormingState.Formed)
            {
                return false;
            }

            return base.ShouldDoNow();
        }

        public override void Notify_BillWorkFinished(Pawn billDoer)
        {
            base.Notify_BillWorkFinished(billDoer);
            if (state == FormingState.Forming)
            {
                formingTicks = TicksPerCycle;
            }
        }

        public override void BillTick()
        {
            if (suspended || state != FormingState.Forming)
            {
                return;
            }

            PersonaGestationMath.AdvanceTick(
                ref formingTicks,
                ref cyclesCompleted,
                TotalCycles,
                TicksPerCycle,
                out bool cycleCompleted,
                out bool allCyclesCompleted);

            if (!cycleCompleted)
            {
                return;
            }

            PersonaGestationExtension ext = GestationExt;
            Building_WorkTableAutonomous gestator = Gestator;
            if (gestator != null && ext != null && ext.wastepacksPerCycle > 0)
            {
                PersonaWasteUtility.EmitWastepacks(gestator, ext.wastepacksPerCycle);
            }

            if (allCyclesCompleted)
            {
                state = FormingState.Formed;
                gestator?.Notify_FormingCompleted();
            }
        }

        public void ForceFinishCurrentCycle()
        {
            if (state != FormingState.Forming)
            {
                return;
            }

            formingTicks = 1f;
            BillTick();
        }

        public void ForceCompleteAllCycles()
        {
            if (state != FormingState.Forming)
            {
                return;
            }

            int remainingCycles = Math.Max(1, TotalCycles - cyclesCompleted);
            for (int i = 0; i < remainingCycles && state == FormingState.Forming; i++)
            {
                ForceFinishCurrentCycle();
            }
        }

        public override void Reset()
        {
            base.Reset();
            cyclesCompleted = 0;
        }

        public override void AppendInspectionData(StringBuilder sb)
        {
            if (state == FormingState.Gathering)
            {
                AppendCurrentIngredientCount(sb);
                return;
            }

            if (state == FormingState.Forming)
            {
                string targetLabel = GestationExt?.pawnKindDef?.LabelCap.ToString() ?? recipe.LabelCap.ToString();
                sb.AppendLine("PP_GestatorActive".Translate(targetLabel));
                sb.AppendLine("PP_GestatorCycleProgress".Translate(CurrentCycleDisplay, TotalCycles));
                sb.AppendLine("PP_GestatorCycleTime".Translate(((int)Math.Ceiling(formingTicks)).ToStringTicksToPeriod()));
                sb.AppendLine("PP_GestatorTotalTime".Translate(TotalRemainingTicks.ToStringTicksToPeriod()));
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref cyclesCompleted, "cyclesCompleted", 0);
        }
    }

    [StaticConstructorOnStartup]
    public class Building_PersonaGestator : Building_WorkTableAutonomous
    {
        private static Material filledBarMat;
        private static Material unfilledBarMat;

        private CompPowerTrader cachedPower;
        private Sustainer workingSound;
        private Graphic formingGraphic;
        private Graphic cylinderGraphic;
        private Graphic topGraphic;

        public CompPowerTrader Power => cachedPower ?? (cachedPower = GetComp<CompPowerTrader>());

        public Bill_PersonaGestator ActivePersonaBill => activeBill as Bill_PersonaGestator;

        public override bool CanWork()
        {
            CompPowerTrader power = Power;
            return power == null || power.PowerOn;
        }

        protected override void Tick()
        {
            base.Tick();

            Bill_PersonaGestator bill = ActivePersonaBill;
            bool forming = bill != null && bill.State == FormingState.Forming && !bill.suspended;
            if (!forming && workingSound == null && !this.IsHashIntervalTick(60))
            {
                return;
            }

            CompPowerTrader power = Power;

            if (power != null)
            {
                power.PowerOutput = forming
                    ? -power.Props.PowerConsumption
                    : -power.Props.idlePowerDraw;
            }

            if (forming && CanWork() && Spawned)
            {
                if (workingSound == null || workingSound.Ended)
                {
                    SoundDef ambience = SoundDefOf.MechGestator_Ambience;
                    if (ambience != null)
                    {
                        workingSound = ambience.TrySpawnSustainer(SoundInfo.InMap(this, MaintenanceType.PerTick));
                    }
                }
                workingSound?.Maintain();
            }
            else if (workingSound != null)
            {
                workingSound.End();
                workingSound = null;
            }
        }

        public static readonly Color ProgressBarFilledColor = new Color(0.9f, 0.85f, 0.2f);
        public static readonly Color ProgressBarUnfilledColor = new Color(0.22f, 0.22f, 0.23f, 1f);

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);

            Bill_PersonaGestator bill = ActivePersonaBill;
            if (bill != null && bill.State == FormingState.Forming)
            {
                if (filledBarMat == null)
                {
                    filledBarMat = SolidColorMaterials.SimpleSolidColorMaterial(ProgressBarFilledColor);
                }
                if (unfilledBarMat == null)
                {
                    unfilledBarMat = SolidColorMaterials.SimpleSolidColorMaterial(ProgressBarUnfilledColor);
                }

                GenDraw.FillableBarRequest bar = BarDrawData;
                bar.center = drawLoc + Vector3.up * 0.05f;
                bar.fillPercent = bill.OverallProgress;
                bar.filledMat = filledBarMat;
                bar.unfilledMat = unfilledBarMat;
                bar.rotation = Rotation;
                GenDraw.DrawFillableBar(bar);

                if (def?.building?.formingGraphicData != null)
                {
                    if (formingGraphic == null)
                    {
                        formingGraphic = def.building.formingGraphicData.Graphic;
                    }

                    Vector3 formingLoc = new Vector3(drawLoc.x, AltitudeLayer.BuildingBelowTop.AltitudeFor(), drawLoc.z);
                    List<Vector3> offsets = def.building.formingMechPerRotationOffset;
                    if (offsets != null && Rotation.AsInt >= 0 && Rotation.AsInt < offsets.Count)
                    {
                        formingLoc += offsets[Rotation.AsInt];
                    }
                    if (Find.TickManager != null && def.building.formingMechBobSpeed > 0f)
                    {
                        formingLoc.z += Mathf.Sin(Find.TickManager.TicksGame * def.building.formingMechBobSpeed) * def.building.formingMechYBobDistance;
                    }
                    formingGraphic.Draw(formingLoc, Rot4.North, this);
                }
            }

            if (def?.building?.mechGestatorCylinderGraphic != null)
            {
                if (cylinderGraphic == null)
                {
                    cylinderGraphic = def.building.mechGestatorCylinderGraphic.GraphicColoredFor(this);
                }
                var cylLoc = new Vector3(drawLoc.x, AltitudeLayer.BuildingBelowTop.AltitudeFor() + 0.015f, drawLoc.z);
                cylinderGraphic.Draw(cylLoc, Rotation, this);
            }

            if (def?.building?.mechGestatorTopGraphic != null)
            {
                if (topGraphic == null)
                {
                    topGraphic = def.building.mechGestatorTopGraphic.GraphicColoredFor(this);
                }
                var topLoc = new Vector3(drawLoc.x, AltitudeLayer.BuildingOnTop.AltitudeFor(), drawLoc.z);
                topGraphic.Draw(topLoc, Rotation, this);
            }
        }

        public override void Notify_StartForming(Pawn billDoer)
        {
            base.Notify_StartForming(billDoer);
            if (Spawned && SoundDefOf.MechGestatorCycle_Started != null)
            {
                SoundDefOf.MechGestatorCycle_Started.PlayOneShot(this);
            }
        }

        public override void Notify_FormingCompleted()
        {
            Bill_PersonaGestator bill = ActivePersonaBill;
            if (bill == null)
            {
                return;
            }

            PersonaGestationExtension ext = bill.GestationExt;
            var loadedIngredients = new List<Thing>();
            if (innerContainer != null)
            {
                for (int i = 0; i < innerContainer.Count; i++)
                {
                    loadedIngredients.Add(innerContainer[i]);
                }
            }

            if (ext != null && ext.pawnKindDef != null)
            {
                RecipeWorker_AssemblePersona.SpawnAssembledPersonae(
                    ext.pawnKindDef,
                    ext.spawnCount,
                    wastepacksProduced: 0,
                    worker: null,
                    ingredients: loadedIngredients,
                    benchThing: this,
                    useGestationMessage: true);
            }

            innerContainer?.ClearAndDestroyContents();

            if (Spawned && SoundDefOf.MechGestatorBill_Completed != null)
            {
                SoundDefOf.MechGestatorBill_Completed.PlayOneShot(this);
            }

            bill.Notify_IterationCompleted(null, null);
        }

        protected override string GetInspectStringExtra()
        {
            Bill_PersonaGestator bill = ActivePersonaBill;
            if (bill != null && bill.State == FormingState.Forming && !CanWork())
            {
                return "PP_GestatorUnpowered".Translate();
            }
            return null;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            Bill_PersonaGestator bill = ActivePersonaBill;
            if (DebugSettings.ShowDevGizmos && bill != null && bill.State == FormingState.Forming)
            {
                yield return new Command_Action
                {
                    defaultLabel = "DEV: Complete gestation",
                    action = () => bill.ForceCompleteAllCycles()
                };
            }
        }

        public override void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars && Scribe.loader?.curXmlParent != null)
            {
                DeduplicateLegacyInnerContainers(Scribe.loader.curXmlParent);
            }

            base.ExposeData();
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            EjectLegacyWastepacks();
        }

        public static int DeduplicateLegacyInnerContainers(XmlNode thingNode)
        {
            if (thingNode == null)
            {
                return 0;
            }

            var containerNodes = new List<XmlNode>();
            foreach (XmlNode child in thingNode.ChildNodes)
            {
                if (string.Equals(child.Name, "innerContainer", StringComparison.Ordinal))
                {
                    containerNodes.Add(child);
                }
            }

            if (containerNodes.Count <= 1)
            {
                return 0;
            }

            // Older saves wrote CompThingContainer's empty <innerContainer> before
            // Building_WorkTableAutonomous's populated <innerContainer>. Keep the last
            // non-empty node (or the last node if all are empty) so Scribe loads bill ingredients.
            XmlNode keepNode = containerNodes[containerNodes.Count - 1];
            for (int i = containerNodes.Count - 1; i >= 0; i--)
            {
                XmlNode innerList = containerNodes[i]["innerList"];
                if (innerList != null && innerList.HasChildNodes)
                {
                    keepNode = containerNodes[i];
                    break;
                }
            }

            int removed = 0;
            for (int i = 0; i < containerNodes.Count; i++)
            {
                if (!ReferenceEquals(containerNodes[i], keepNode))
                {
                    thingNode.RemoveChild(containerNodes[i]);
                    removed++;
                }
            }

            return removed;
        }

        public static int ExtractLegacyWastepacks(ThingOwner container, List<Thing> extracted)
        {
            if (container == null || container.Count == 0)
            {
                return 0;
            }

            int removed = 0;
            for (int i = container.Count - 1; i >= 0; i--)
            {
                Thing item = container[i];
                if (!IsWastepack(item))
                {
                    continue;
                }

                container.Remove(item);
                extracted?.Add(item);
                removed++;
            }

            return removed;
        }

        private static bool IsWastepack(Thing thing)
        {
            if (thing?.def == null)
            {
                return false;
            }

            ThingDef wasteDef = ThingDefOf.Wastepack ?? PersonaDefOf.Wastepack;
            return thing.def == wasteDef || string.Equals(thing.def.defName, "Wastepack", StringComparison.Ordinal);
        }

        private void EjectLegacyWastepacks()
        {
            if (!Spawned || Map == null || innerContainer == null || innerContainer.Count == 0)
            {
                return;
            }

            var extracted = new List<Thing>();
            if (ExtractLegacyWastepacks(innerContainer, extracted) <= 0)
            {
                return;
            }

            IntVec3 dropCell = def != null && def.hasInteractionCell ? InteractionCell : Position;
            if (!dropCell.InBounds(Map))
            {
                dropCell = Position;
            }

            for (int i = 0; i < extracted.Count; i++)
            {
                Thing waste = extracted[i];
                if (!GenPlace.TryPlaceThing(waste, dropCell, Map, ThingPlaceMode.Near) && dropCell != Position)
                {
                    GenPlace.TryPlaceThing(waste, Position, Map, ThingPlaceMode.Near);
                }
            }
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            if (workingSound != null)
            {
                workingSound.End();
                workingSound = null;
            }
            base.DeSpawn(mode);
        }
    }
}
