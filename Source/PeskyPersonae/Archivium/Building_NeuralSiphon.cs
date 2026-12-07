using System.Collections.Generic;
using System.Text;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using PeskyPersonae.Production;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace PeskyPersonae.Archivium
{
    [StaticConstructorOnStartup]
    public class Building_NeuralSiphon : Building_Enterable, IThingHolderWithDrawnPawn
    {
        private const float HeldPawnAltitudeOffset = 0.015f;
        private const float GlassAltitudeOffset = 0.04f;
        private const float CapAltitudeOffset = 0.08f;

        private static Material barFilledMat;
        private static Material barUnfilledMat;

        private CompPowerTrader powerComp;
        private CompAffectedByFacilities facilitiesComp;

        [Unsaved(false)]
        private Graphic cachedCylinderGraphic;

        [Unsaved(false)]
        private Graphic cachedTopGraphic;

        public int siphonTicksDone;

        public Pawn Subject => innerContainer != null && innerContainer.Count > 0 ? innerContainer[0] as Pawn : null;

        public bool HasAnyContents => innerContainer != null && innerContainer.Count > 0;

        public bool IsPowered => powerComp == null || powerComp.PowerOn;

        public float HeldPawnDrawPos_Y => DrawPos.y + HeldPawnAltitudeOffset;

        public float HeldPawnBodyAngle => GetPawnBodyAngle(Rotation);

        public PawnPosture HeldPawnPosture => PawnPosture.LayingOnGroundFaceUp;

        public override Vector3 PawnDrawOffset => GetPawnDrawOffset(Rotation);

        private Graphic CylinderGraphic => cachedCylinderGraphic ??= def?.building?.mechGestatorCylinderGraphic?.Graphic;

        private Graphic TopGraphic => cachedTopGraphic ??= def?.building?.mechGestatorTopGraphic?.Graphic;

        public static float GetPawnBodyAngle(Rot4 rot) => 0f;

        public static Vector3 GetPawnDrawOffset(Rot4 rot) => new Vector3(0f, 0f, 0.08f);

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            facilitiesComp = GetComp<CompAffectedByFacilities>();
            UpdatePowerDraw();
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            startTick = -1;
            selectedPawn = null;
            siphonTicksDone = 0;
            base.DeSpawn(mode);
        }

        public override AcceptanceReport CanAcceptPawn(Pawn p)
        {
            if (p == null
                || p.Dead
                || p.RaceProps == null
                || !p.RaceProps.Humanlike
                || PersonaUtility.HasMechanicalPhysiology(p))
            {
                return false;
            }

            if (HasAnyContents)
            {
                return "Occupied".Translate();
            }

            if (selectedPawn != null && selectedPawn != p)
            {
                return false;
            }

            if (Spawned)
            {
                if (!IsPowered)
                {
                    return "NoPower".Translate().CapitalizeFirst();
                }

                if (GameComponent_Archivium.Current?.HasActiveCore != true)
                {
                    return "PP_ArchiviumNoCore".Translate();
                }
            }

            return true;
        }

        public override void TryAcceptPawn(Pawn p)
        {
            if (!CanAcceptPawn(p))
            {
                return;
            }

            bool wasSelected = p.DeSpawnOrDeselect();
            if (p.holdingOwner != null)
            {
                p.holdingOwner.TryTransferToContainer(p, innerContainer);
            }
            else
            {
                innerContainer.TryAdd(p);
            }

            if (wasSelected)
            {
                Find.Selector?.Select(this, playSound: false, forceDesignatorDeselect: false);
            }

            selectedPawn = null;
            startTick = Find.TickManager?.TicksGame ?? 0;
            siphonTicksDone = 0;
            UpdatePowerDraw();
        }

        public void EjectContents()
        {
            siphonTicksDone = 0;
            startTick = -1;
            selectedPawn = null;
            if (Spawned && Map != null)
            {
                innerContainer.TryDropAll(def.hasInteractionCell ? InteractionCell : Position, Map, ThingPlaceMode.Near);
            }
            else
            {
                innerContainer.Clear();
            }

            UpdatePowerDraw();
        }

        public void CancelLoad()
        {
            if (selectedPawn != null && selectedPawn.CurJobDef == JobDefOf.EnterBuilding && selectedPawn.CurJob?.targetA.Thing == this)
            {
                selectedPawn.jobs?.EndCurrentJob(JobCondition.InterruptForced);
            }

            selectedPawn = null;
        }

        public void GetLinkedFacilityCounts(out int amplifiers, out int cryoStabilizers, out bool hasMultiAnalyzer)
        {
            amplifiers = 0;
            cryoStabilizers = 0;
            hasMultiAnalyzer = false;

            List<Thing> linked = facilitiesComp?.LinkedFacilitiesListForReading;
            if (linked == null)
            {
                return;
            }

            ThingDef ampDef = PersonaDefOf.PP_SynapticAmplifier;
            ThingDef cryoDef = PersonaDefOf.PP_CryoStabilizer;
            for (int i = 0; i < linked.Count; i++)
            {
                Thing fac = linked[i];
                if (fac == null || !fac.Spawned)
                {
                    continue;
                }

                CompPowerTrader facPower = fac.TryGetComp<CompPowerTrader>();
                if (facPower != null && !facPower.PowerOn)
                {
                    continue;
                }

                if ((ampDef != null && fac.def == ampDef) || fac.def?.defName == "PP_SynapticAmplifier")
                {
                    amplifiers++;
                }
                else if ((cryoDef != null && fac.def == cryoDef) || fac.def?.defName == "PP_CryoStabilizer")
                {
                    cryoStabilizers++;
                }
                else if (fac.def?.defName == "MultiAnalyzer")
                {
                    hasMultiAnalyzer = true;
                }
            }
        }

        public float GetCurrentEfficiency()
        {
            GetLinkedFacilityCounts(out int amps, out int cryos, out bool hasMulti);
            return ArchiviumMath.ComputeSiphonEfficiency(amps, cryos, hasMulti);
        }

        protected override void Tick()
        {
            base.Tick();

            Pawn subject = Subject;
            if (subject == null || !IsPowered)
            {
                return;
            }

            GameComponent_Archivium arch = GameComponent_Archivium.Current;
            if (arch == null || !arch.HasActiveCore)
            {
                return;
            }

            siphonTicksDone++;
            ArchiviumNetworkConfigExtension cfg = ArchiviumMath.GetConfig();
            if (siphonTicksDone % 60 == 0 && Spawned && Map != null)
            {
                GenTemperature.PushHeat(Position, Map, cfg.siphonHeatPerSecond);
            }

            int duration = cfg.siphonDurationTicks > 0 ? cfg.siphonDurationTicks : ArchiviumMath.SiphonDurationTicks;
            if (siphonTicksDone >= duration)
            {
                CompleteSiphon(subject, arch);
            }
        }

        private void CompleteSiphon(Pawn subject, GameComponent_Archivium arch)
        {
            GetLinkedFacilityCounts(out int amps, out int cryos, out bool hasMulti);
            float efficiency = ArchiviumMath.ComputeSiphonEfficiency(amps, cryos, hasMulti);
            float yieldSp = ArchiviumMath.ComputeHumanSacrificeSkillPoints(subject, efficiency);
            string victimName = subject.LabelShortCap;

            float added = arch.AddSkillPoints(yieldSp);
            ApplyHarvestMoodThoughts(subject);

            if (Spawned && Map != null)
            {
                GenTemperature.PushHeat(Position, Map, ArchiviumMath.ComputeSiphonHeatBurst(cryos));
                PersonaWasteUtility.EmitWastepacks(this, ArchiviumMath.GetConfig().siphonWastepacksEmitted);
                if (SoundDefOf.MechChargerStart != null)
                {
                    SoundDefOf.MechChargerStart.PlayOneShot(this);
                }
            }

            EjectContents();

            if (!subject.Dead)
            {
                BodyPartRecord brain = subject.health?.hediffSet?.GetBrain();
                var dinfo = new DamageInfo(DamageDefOf.Burn, 9999f, 999f, -1f, this, brain);
                subject.Kill(dinfo);
            }

            Messages.Message(
                "PP_ArchiviumSiphonComplete".Translate(victimName, added.ToString("0.0"), efficiency.ToStringPercent()),
                this,
                MessageTypeDefOf.NeutralEvent);
        }

        public static ThoughtDef ResolveSiphonHarvestThoughtForPawn(Pawn colonist)
        {
            if (colonist == null)
            {
                return null;
            }

            if (ModsConfig.IdeologyActive && colonist.Ideo != null)
            {
                List<Precept> precepts = colonist.Ideo.PreceptsListForReading;
                if (precepts != null)
                {
                    for (int i = 0; i < precepts.Count; i++)
                    {
                        string pDefName = precepts[i]?.def?.defName;
                        if (pDefName == "PP_NeuralSiphoning_Accepted")
                        {
                            return null;
                        }

                        if (pDefName == "PP_NeuralSiphoning_Abhorrent")
                        {
                            return DefDatabase<ThoughtDef>.GetNamedSilentFail("PP_ArchiviumHarvestedHuman_Abhorrent")
                                ?? PersonaDefOf.PP_ArchiviumHarvestedHuman
                                ?? DefDatabase<ThoughtDef>.GetNamedSilentFail("PP_ArchiviumHarvestedHuman");
                        }

                        if (pDefName == "PP_NeuralSiphoning_Horrible")
                        {
                            return PersonaDefOf.PP_ArchiviumHarvestedHuman
                                ?? DefDatabase<ThoughtDef>.GetNamedSilentFail("PP_ArchiviumHarvestedHuman");
                        }
                    }
                }
            }

            return PersonaDefOf.PP_ArchiviumHarvestedHuman
                ?? DefDatabase<ThoughtDef>.GetNamedSilentFail("PP_ArchiviumHarvestedHuman");
        }

        private void ApplyHarvestMoodThoughts(Pawn victim)
        {
            if (Map?.mapPawns == null)
            {
                return;
            }

            List<Pawn> colonists = Map.mapPawns.FreeColonistsSpawned;
            for (int i = 0; i < colonists.Count; i++)
            {
                Pawn c = colonists[i];
                if (c == null || c == victim || c.needs?.mood?.thoughts?.memories == null)
                {
                    continue;
                }

                ThoughtDef thought = ResolveSiphonHarvestThoughtForPawn(c);
                if (thought != null)
                {
                    c.needs.mood.thoughts.memories.TryGainMemory(thought);
                }
            }
        }

        private void UpdatePowerDraw()
        {
            if (powerComp?.Props != null)
            {
                powerComp.PowerOutput = HasAnyContents
                    ? -powerComp.Props.PowerConsumption
                    : -powerComp.Props.idlePowerDraw;
            }
        }

        public override void DynamicDrawPhaseAt(DrawPhase phase, Vector3 drawLoc, bool flip = false)
        {
            base.DynamicDrawPhaseAt(phase, drawLoc, flip);
            Vector3 pawnBase = Spawned ? Position.ToVector3Shifted() : drawLoc;
            Vector3 pawnPos = new Vector3(pawnBase.x, HeldPawnDrawPos_Y, pawnBase.z) + PawnDrawOffset;
            Subject?.Drawer?.renderer?.DynamicDrawPhaseAt(phase, pawnPos, null, neverAimWeapon: true);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);

            Vector3 basePos = Spawned ? Position.ToVector3Shifted() : drawLoc;
            CylinderGraphic?.Draw(new Vector3(basePos.x, drawLoc.y + GlassAltitudeOffset, basePos.z), Rotation, this);
            TopGraphic?.Draw(new Vector3(basePos.x, drawLoc.y + CapAltitudeOffset, basePos.z), Rotation, this);

            if (!HasAnyContents)
            {
                return;
            }

            barFilledMat ??= SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.95f, 0.20f, 0.18f));
            barUnfilledMat ??= SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.16f, 0.16f, 0.18f));
            GenDraw.DrawFillableBar(new GenDraw.FillableBarRequest
            {
                center = drawLoc + Vector3.up * 0.1f + new Vector3(0f, 0f, -0.78f),
                size = new Vector2(1.15f, 0.12f),
                fillPercent = Mathf.Clamp01((float)siphonTicksDone / ArchiviumMath.SiphonDurationTicks),
                filledMat = barFilledMat,
                unfilledMat = barUnfilledMat,
                margin = 0.02f,
                rotation = Rot4.North
            });
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
            {
                yield return g;
            }

            if (Faction != Faction.OfPlayer)
            {
                yield break;
            }

            Gizmo uplink = ArchiviumHubUiUtility.TryMakeUplinkGizmo(this, IsPowered);
            if (uplink != null)
            {
                yield return uplink;
            }

            if (HasAnyContents)
            {
                yield return new Command_Action
                {
                    defaultLabel = "PP_SiphonAbort".Translate(),
                    defaultDesc = "PP_SiphonAbortDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/PodEject", reportFailure: false) ?? BaseContent.WhiteTex,
                    action = EjectContents
                };
                yield break;
            }

            if (selectedPawn != null)
            {
                yield return new Command_Action
                {
                    defaultLabel = "CommandCancelLoad".Translate(),
                    defaultDesc = "CommandCancelLoadDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel", reportFailure: false) ?? BaseContent.WhiteTex,
                    action = CancelLoad
                };
                yield break;
            }

            var loadCmd = new Command_Action
            {
                defaultLabel = "PP_SiphonLoadGizmo".Translate(),
                defaultDesc = "PP_SiphonLoadGizmoDesc".Translate(GetCurrentEfficiency().ToStringPercent()),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/LoadTransporter", reportFailure: false) ?? BaseContent.WhiteTex,
                action = () => OpenSubjectSelectionMenu(forcedHauler: null)
            };

            if (!IsPowered)
            {
                loadCmd.Disable("NoPower".Translate());
            }
            else if (GameComponent_Archivium.Current?.HasActiveCore != true)
            {
                loadCmd.Disable("PP_ArchiviumNoCore".Translate());
            }

            yield return loadCmd;
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(selPawn))
            {
                yield return opt;
            }

            if (selPawn == null || selPawn.Dead || selPawn.Downed || selPawn.Faction != Faction.OfPlayer || HasAnyContents)
            {
                yield break;
            }

            if (!IsPowered || GameComponent_Archivium.Current?.HasActiveCore != true)
            {
                yield break;
            }

            if (!selPawn.CanReach(this, PathEndMode.InteractionCell, Danger.Deadly))
            {
                yield break;
            }

            yield return new FloatMenuOption(
                "PP_SiphonLoadFloatMenu".Translate(),
                () => OpenSubjectSelectionMenu(forcedHauler: selPawn));
        }

        private void OpenSubjectSelectionMenu(Pawn forcedHauler)
        {
            if (Map?.mapPawns == null)
            {
                return;
            }

            float eff = GetCurrentEfficiency();
            var options = new List<FloatMenuOption>();
            IReadOnlyList<Pawn> candidates = Map.mapPawns.AllPawnsSpawned;

            for (int i = 0; i < candidates.Count; i++)
            {
                Pawn candidate = candidates[i];
                if (candidate == null || !CanAcceptPawn(candidate).Accepted)
                {
                    continue;
                }

                bool isPrisoner = candidate.IsPrisonerOfColony;
                bool isColonist = candidate.IsColonist && !candidate.IsSlaveOfColony;
                bool isSlave = candidate.IsSlaveOfColony;
                if (!isPrisoner && !isColonist && !isSlave)
                {
                    continue;
                }

                if (forcedHauler != null && candidate == forcedHauler)
                {
                    continue;
                }

                float estSp = ArchiviumMath.ComputeHumanSacrificeSkillPoints(candidate, eff);
                string tag = isPrisoner ? "Prisoner" : (isSlave ? "Slave" : "Colonist");
                string label = $"{candidate.LabelShortCap} ({tag}, +{estSp:0.0} Engrams)";
                Pawn captured = candidate;
                options.Add(new FloatMenuOption(label, () =>
                {
                    if (isColonist)
                    {
                        Find.WindowStack?.Add(Dialog_MessageBox.CreateConfirmation(
                            "PP_SiphonConfirmColonist".Translate(captured.LabelShortCap, estSp.ToString("0.0")),
                            () => AssignSubject(captured, forcedHauler),
                            destructive: true));
                    }
                    else
                    {
                        AssignSubject(captured, forcedHauler);
                    }
                }));
            }

            if (options.Count == 0)
            {
                options.Add(new FloatMenuOption("PP_SiphonNoSubjects".Translate(), null));
            }

            Find.WindowStack?.Add(new FloatMenu(options));
        }

        private void AssignSubject(Pawn subject, Pawn forcedHauler)
        {
            if (subject == null || !Spawned || Map == null || !CanAcceptPawn(subject).Accepted)
            {
                return;
            }

            bool needsCarry = subject.IsPrisonerOfColony
                || subject.Downed
                || !(subject.health?.capacities?.CapableOf(PawnCapacityDefOf.Moving) ?? true);

            if (forcedHauler != null && needsCarry)
            {
                selectedPawn = subject;
                Job carryJob = JobMaker.MakeJob(JobDefOf.CarryToBuilding, this, subject);
                carryJob.count = 1;
                forcedHauler.jobs?.TryTakeOrderedJob(carryJob, JobTag.Misc);
                return;
            }

            SelectPawn(subject);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref siphonTicksDone, "siphonTicksDone", 0);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder();
            string baseStr = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseStr))
            {
                sb.AppendLine(baseStr);
            }

            GetLinkedFacilityCounts(out int amps, out int cryos, out bool hasMulti);
            float eff = ArchiviumMath.ComputeSiphonEfficiency(amps, cryos, hasMulti);
            sb.AppendLine("PP_SiphonEfficiencyInspect".Translate(eff.ToStringPercent(), amps, cryos));

            Pawn subject = Subject;
            if (subject != null)
            {
                float pct = Mathf.Clamp01((float)siphonTicksDone / ArchiviumMath.SiphonDurationTicks);
                float estSp = ArchiviumMath.ComputeHumanSacrificeSkillPoints(subject, eff);
                sb.Append("PP_SiphonProgressInspect".Translate(subject.LabelShortCap, pct.ToStringPercent(), estSp.ToString("0.0")));
            }
            else if (GameComponent_Archivium.Current?.HasActiveCore != true)
            {
                sb.Append("PP_ArchiviumNoCore".Translate());
            }

            return sb.ToString().TrimEndNewlines();
        }
    }
}
