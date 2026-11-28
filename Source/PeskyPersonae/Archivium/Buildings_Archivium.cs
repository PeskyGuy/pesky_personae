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
    public class Building_ArchiviumCore : Building
    {
        public const float PitCenterZ = 0.328125f;
        public const float RestingHoverZ = 0.14f;
        public const float ActiveBaseHoverZ = 0.46f;
        public const float BobAmplitudeZ = 0.28f;
        public const float BobPeriodTicks = 280f;
        public const float SwayPeriodTicks = 560f;
        public const float MaxSwayDegrees = 1.8f;

        private static readonly Vector2 CoreDrawSize = new Vector2(4.0f, 4.0f);
        private const float BaseShadowSize = 3.4f;

        [Unsaved(false)]
        private Graphic cachedCoreGraphic;

        [Unsaved(false)]
        private Graphic cachedShadowGraphic;

        private CompPowerTrader powerComp;
        private CompAffectedByFacilities facilitiesComp;
        private float hoverPowerFactor = 1f;

        public bool IsPowered => powerComp == null || powerComp.PowerOn;

        public float HoverPowerFactor => hoverPowerFactor;

        public List<Thing> LinkedFacilities => facilitiesComp?.LinkedFacilitiesListForReading;

        private Graphic CoreGraphic => cachedCoreGraphic ??= GraphicDatabase.Get<Graphic_Single>(
            "Things/Buildings/Archivium/ArchiviumCore/ArchiviumCore_Core",
            ShaderDatabase.Cutout,
            CoreDrawSize,
            Color.white);

        private Graphic CoreShadowGraphic => cachedShadowGraphic ??= GraphicDatabase.Get<Graphic_Single>(
            "Things/Buildings/Archivium/ArchiviumCore/ArchiviumCore_CoreShadow",
            ShaderDatabase.Transparent,
            Vector2.one,
            Color.white);

        public static void ComputeCoreHoverState(
            int ticksGame,
            int phaseOffsetTicks,
            float powerFactor,
            out float zHover,
            out float swayDegrees,
            out float shadowScale)
        {
            float clampedPower = Mathf.Clamp01(powerFactor);
            float phaseTicks = ticksGame + phaseOffsetTicks;
            float bobWave = 0.5f * (1f + Mathf.Sin((Mathf.PI * 2f * phaseTicks) / BobPeriodTicks));
            float activeZ = ActiveBaseHoverZ + (bobWave * BobAmplitudeZ);

            zHover = Mathf.Lerp(RestingHoverZ, activeZ, clampedPower);
            swayDegrees = Mathf.Sin((Mathf.PI * 2f * phaseTicks) / SwayPeriodTicks) * MaxSwayDegrees * clampedPower;
            shadowScale = Mathf.Lerp(1.0f, Mathf.Lerp(0.88f, 0.72f, bobWave), clampedPower);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            facilitiesComp = GetComp<CompAffectedByFacilities>();
            hoverPowerFactor = IsPowered ? 1f : 0f;
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        protected override void Tick()
        {
            base.Tick();
            if ((hoverPowerFactor <= 0f || hoverPowerFactor >= 1f) && !this.IsHashIntervalTick(15))
            {
                return;
            }

            float target = IsPowered ? 1f : 0f;
            if (hoverPowerFactor != target)
            {
                hoverPowerFactor = Mathf.MoveTowards(hoverPowerFactor, target, 1f / 90f);
            }
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);

            int ticks = Find.TickManager?.TicksGame ?? 0;
            float effectivePower = Spawned ? hoverPowerFactor : 1f;
            ComputeCoreHoverState(
                ticks,
                thingIDNumber * 37,
                effectivePower,
                out float zHover,
                out float swayDegrees,
                out float shadowScale);

            bool drawNow = !Spawned;
            float shSize = BaseShadowSize * shadowScale;
            Vector3 shadowPos = drawLoc + new Vector3(0f, 0.015f, PitCenterZ - 0.12f);
            Matrix4x4 shadowMatrix = Matrix4x4.TRS(
                shadowPos,
                Quaternion.identity,
                new Vector3(shSize, 1f, shSize));
            GenDraw.DrawMeshNowOrLater(
                CoreShadowGraphic.MeshAt(Rot4.South),
                shadowMatrix,
                CoreShadowGraphic.MatSouth,
                drawNow);

            Vector3 corePos = drawLoc + new Vector3(0f, 0.35f, PitCenterZ + zHover);
            Matrix4x4 coreMatrix = Matrix4x4.TRS(
                corePos,
                Quaternion.AngleAxis(swayDegrees, Vector3.up),
                Vector3.one);
            GenDraw.DrawMeshNowOrLater(
                CoreGraphic.MeshAt(Rot4.South),
                coreMatrix,
                CoreGraphic.MatSouth,
                drawNow);
        }

        public int CountPoweredLinkedRelays()
        {
            if (!Spawned || Map == null)
            {
                return 0;
            }

            int count = GameComponent_Archivium.CountPoweredConduitSpiresOnMap(Map, Faction);
            return Mathf.Min(count, ArchiviumMath.ArchiviumCoreMaxRelays);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder();
            string baseStr = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseStr))
            {
                sb.AppendLine(baseStr);
            }

            ArchiviumHubUiUtility.AppendHubInspectLines(
                sb,
                isCore: true,
                isPowered: IsPowered,
                localRelays: CountPoweredLinkedRelays());

            return sb.ToString().TrimEndNewlines();
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
            {
                yield return g;
            }

            foreach (Gizmo g in ArchiviumHubUiUtility.GetHubSharedGizmos(this, isCore: true, isPowered: IsPowered))
            {
                yield return g;
            }
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(selPawn))
            {
                yield return opt;
            }

            foreach (FloatMenuOption opt in ArchiviumHubUiUtility.GetHubFloatMenuOptions(this, IsPowered, selPawn))
            {
                yield return opt;
            }
        }
    }

    public class Building_CogitatorRack : Building
    {
        private CompPowerTrader powerComp;
        private CompFacility facilityComp;

        public float maintenance = 1f;
        public int cachedRankIndex = -1;
        public float cachedSpPerDay;

        public bool IsPowered => powerComp == null || powerComp.PowerOn;

        public bool IsOverheated => Spawned && AmbientTemperature > ArchiviumMath.RackOverheatTempC;

        public bool NeedsMaintenance => maintenance < ArchiviumMath.RackMaintenanceWorkThreshold;

        public float EffectiveBaseWeight => ArchiviumMath.ComputeRackMaintenanceFactor(maintenance)
            * (IsOverheated ? ArchiviumMath.RackOverheatFactor : 1f);

        public bool IsLinkedToActiveCore
        {
            get
            {
                if (facilityComp == null)
                {
                    return GameComponent_Archivium.Current?.HasActiveCore == true;
                }

                List<Thing> linked = facilityComp.LinkedBuildings;
                if (linked == null)
                {
                    return false;
                }

                for (int i = 0; i < linked.Count; i++)
                {
                    if (linked[i] is Building_ArchiviumCore core && core.Spawned && core.IsPowered)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            facilityComp = GetComp<CompFacility>();
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public void ApplyMaintenanceDecay(float delta)
        {
            if (delta <= 0f)
            {
                return;
            }

            maintenance = Mathf.Clamp01(maintenance - delta);
        }

        public void RestoreMaintenance()
        {
            maintenance = 1f;
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public void UpdateCachedTelemetry(int rankIndex, float dailyRate)
        {
            cachedRankIndex = rankIndex;
            cachedSpPerDay = dailyRate;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref maintenance, "maintenance", 1f);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder();
            string baseStr = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseStr))
            {
                sb.AppendLine(baseStr);
            }

            sb.AppendLine("PP_CogitatorMaintenanceInspect".Translate(maintenance.ToStringPercent()));
            if (!IsPowered)
            {
                sb.Append("PP_ArchiviumCoreOffline".Translate());
            }
            else if (!IsLinkedToActiveCore)
            {
                sb.Append("PP_CogitatorNoCoreLinked".Translate());
            }
            else
            {
                sb.Append("PP_CogitatorOutputInspect".Translate(
                    cachedSpPerDay.ToString("0.00"),
                    (cachedRankIndex >= 0 ? cachedRankIndex + 1 : 1)));
                if (IsOverheated)
                {
                    sb.AppendLine();
                    sb.Append("PP_CogitatorOverheating".Translate(ArchiviumMath.RackOverheatTempC.ToString("0")));
                }
            }

            return sb.ToString().TrimEndNewlines();
        }
    }

    [StaticConstructorOnStartup]
    public class Building_ArchiviumUploadPod : Building_Enterable, IThingHolderWithDrawnPawn
    {
        private const int UploadTickStep = 10;
        private const float HeldPawnAltitudeOffset = 0.03658537f;

        private static Material barFilledMat;
        private static Material barUnfilledMat;

        private CompPowerTrader powerComp;

        public SkillDef targetSkill;
        public int decryptionTicksProgress;

        public static bool HasCollectiveEncryption(Pawn pawn)
        {
            HediffSet hs = pawn?.health?.hediffSet;
            if (hs == null)
            {
                return false;
            }

            HediffDef encDef = PersonaDefOf.PP_CollectiveEncryption
                ?? DefDatabase<HediffDef>.GetNamedSilentFail("PP_CollectiveEncryption");
            return encDef != null && hs.GetFirstHediffOfDef(encDef) != null;
        }

        public Pawn Occupant => innerContainer != null && innerContainer.Count > 0 ? innerContainer[0] as Pawn : null;

        public bool HasAnyContents => innerContainer != null && innerContainer.Count > 0;

        public bool IsPowered => powerComp == null || powerComp.PowerOn;

        public float HeldPawnDrawPos_Y => DrawPos.y + HeldPawnAltitudeOffset;

        public float HeldPawnBodyAngle => GetPawnBodyAngle(Rotation);

        public PawnPosture HeldPawnPosture => PawnPosture.LayingOnGroundFaceUp;

        public override Vector3 PawnDrawOffset => GetPawnDrawOffset(Rotation);

        public static float GetPawnBodyAngle(Rot4 rot) => rot.AsAngle;

        public static Vector3 GetPawnDrawOffset(Rot4 rot)
        {
            switch (rot.AsInt)
            {
                case 0: // North: cradle pad centered at (0.00, +0.35)
                    return new Vector3(0f, 0f, 0.31f);
                case 1: // East: cradle pad centered at (+0.33, +0.05)
                    return new Vector3(0.29f, 0f, 0.05f);
                case 2: // South: cradle pad centered at (0.00, -0.30)
                    return new Vector3(0f, 0f, -0.26f);
                case 3: // West (horizontally flipped _east): cradle pad centered at (-0.33, +0.05)
                    return new Vector3(-0.29f, 0f, 0.05f);
                default:
                    return Vector3.zero;
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            UpdatePowerDraw();
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            startTick = -1;
            selectedPawn = null;
            base.DeSpawn(mode);
        }

        public override AcceptanceReport CanAcceptPawn(Pawn p)
        {
            if (p == null || p.Dead || !PersonaUtility.IsPersonaPawn(p))
            {
                return false;
            }

            if (HasAnyContents)
            {
                return "PP_UploadPodOccupied".Translate();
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

                if (GameComponent_Archivium.Current?.HasAnyActiveHub != true)
                {
                    return "PP_ArchiviumNoCore".Translate();
                }

                if (!HasCollectiveEncryption(p) && GetTrainableSkills(p).Count == 0)
                {
                    return "PP_UploadPodNoSkills".Translate();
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
            startTick = Current.Game != null && Find.TickManager != null ? Find.TickManager.TicksGame : 0;
            decryptionTicksProgress = 0;
            EnsureValidTargetSkill(p);
            UpdatePowerDraw();
        }

        public void EjectContents()
        {
            startTick = -1;
            selectedPawn = null;
            decryptionTicksProgress = 0;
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

        public static int GetPersonaSkillCap(Pawn pawn)
        {
            return PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext)
                ? ext.maxSkillLevel
                : 20;
        }

        public static List<SkillRecord> GetTrainableSkills(Pawn pawn)
        {
            var result = new List<SkillRecord>();
            List<SkillRecord> skills = pawn?.skills?.skills;
            if (skills == null)
            {
                return result;
            }

            int cap = GetPersonaSkillCap(pawn);
            for (int i = 0; i < skills.Count; i++)
            {
                SkillRecord rec = skills[i];
                if (rec != null && !rec.TotallyDisabled && rec.GetLevel(includeAptitudes: false) < cap)
                {
                    result.Add(rec);
                }
            }

            return result;
        }

        public void EnsureValidTargetSkill(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            int cap = GetPersonaSkillCap(pawn);
            if (targetSkill != null)
            {
                SkillRecord current = pawn.skills?.GetSkill(targetSkill);
                if (current != null && !current.TotallyDisabled && current.GetLevel(includeAptitudes: false) < cap)
                {
                    return;
                }
            }

            List<SkillRecord> trainable = GetTrainableSkills(pawn);
            targetSkill = trainable.Count > 0 ? trainable[0].def : null;
        }

        protected override void Tick()
        {
            base.Tick();

            Pawn occupant = Occupant;
            if (occupant == null || !IsPowered)
            {
                return;
            }

            if ((Find.TickManager?.TicksGame ?? 0) % UploadTickStep != 0)
            {
                return;
            }

            Need_PersonaPower power = occupant.needs?.TryGetNeed<Need_PersonaPower>();
            if (power != null && power.CurLevelPercentage < 0.50f)
            {
                power.CurLevelPercentage = Mathf.Min(0.50f, power.CurLevelPercentage + 0.001f);
            }

            GameComponent_Archivium arch = GameComponent_Archivium.Current;
            if (arch == null || !arch.HasAnyActiveHub)
            {
                return;
            }

            if (HasCollectiveEncryption(occupant))
            {
                decryptionTicksProgress += UploadTickStep;
                if (decryptionTicksProgress >= ArchiviumMath.DecryptDurationTicks)
                {
                    HediffDef encDef = PersonaDefOf.PP_CollectiveEncryption
                        ?? DefDatabase<HediffDef>.GetNamedSilentFail("PP_CollectiveEncryption");
                    Hediff encHediff = encDef != null ? occupant.health?.hediffSet?.GetFirstHediffOfDef(encDef) : null;
                    if (encHediff != null)
                    {
                        occupant.health.RemoveHediff(encHediff);
                    }

                    int coreTier = PersonaUtility.TryGetCoreTier(occupant, out int t) ? t : 2;
                    float bonus = ArchiviumMath.GetDecryptBonusEngrams(coreTier);
                    float added = arch.AddSkillPoints(bonus);
                    string name = occupant.LabelShortCap;
                    EjectContents();
                    Messages.Message(
                        "PP_ArchiviumDecryptComplete".Translate(name, added.ToString("0")),
                        this,
                        MessageTypeDefOf.PositiveEvent);
                }

                return;
            }

            EnsureValidTargetSkill(occupant);
            if (targetSkill == null)
            {
                string name = occupant.LabelShortCap;
                EjectContents();
                Messages.Message("PP_ArchiviumUploadAllMaxed".Translate(name), this, MessageTypeDefOf.PositiveEvent);
                return;
            }

            SkillRecord rec = occupant.skills?.GetSkill(targetSkill);
            int cap = GetPersonaSkillCap(occupant);
            if (rec == null || rec.TotallyDisabled || rec.GetLevel(includeAptitudes: false) >= cap)
            {
                string name = occupant.LabelShortCap;
                string skillLabel = targetSkill.skillLabel;
                EjectContents();
                Messages.Message("PP_ArchiviumUploadComplete".Translate(name, skillLabel, cap), this, MessageTypeDefOf.PositiveEvent);
                return;
            }

            float dailyRate = ArchiviumMath.GetUploadPodSpPerDay(arch.HasActiveCore);
            float spStep = (dailyRate / ArchiviumMath.TicksPerDay) * UploadTickStep;
            float consumed = arch.TryConsumeSkillPoints(spStep);
            if (consumed <= 0f)
            {
                return;
            }

            float xp = ArchiviumMath.ComputeXpFromSkillPoints(rec.levelInt, rec.XpRequiredForLevelUp, consumed);
            if (xp > 0f)
            {
                rec.Learn(xp, direct: true);
            }

            if (rec.GetLevel(includeAptitudes: false) >= cap)
            {
                string name = occupant.LabelShortCap;
                string skillLabel = targetSkill.skillLabel;
                EjectContents();
                Messages.Message("PP_ArchiviumUploadComplete".Translate(name, skillLabel, cap), this, MessageTypeDefOf.PositiveEvent);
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
            Occupant?.Drawer?.renderer?.DynamicDrawPhaseAt(phase, drawLoc + PawnDrawOffset, null, neverAimWeapon: true);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            Pawn occupant = Occupant;
            if (occupant == null)
            {
                return;
            }

            float fillPct;
            if (HasCollectiveEncryption(occupant))
            {
                fillPct = Mathf.Clamp01((float)decryptionTicksProgress / ArchiviumMath.DecryptDurationTicks);
            }
            else
            {
                if (targetSkill == null)
                {
                    return;
                }

                SkillRecord rec = occupant.skills?.GetSkill(targetSkill);
                if (rec == null)
                {
                    return;
                }

                fillPct = Mathf.Clamp01(rec.XpProgressPercent);
            }

            barFilledMat ??= SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.90f, 0.28f, 0.22f));
            barUnfilledMat ??= SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.16f, 0.16f, 0.18f));
            GenDraw.DrawFillableBar(new GenDraw.FillableBarRequest
            {
                center = drawLoc + Vector3.up * 0.1f + new Vector3(0f, 0f, -0.58f),
                size = new Vector2(0.75f, 0.10f),
                fillPercent = fillPct,
                filledMat = barFilledMat,
                unfilledMat = barUnfilledMat,
                margin = 0.02f,
                rotation = Rot4.North
            });
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(selPawn))
            {
                yield return opt;
            }

            if (selPawn == null || selPawn.Dead || selPawn.Downed || !PersonaUtility.IsPersonaPawn(selPawn))
            {
                yield break;
            }

            if (!selPawn.CanReach(this, PathEndMode.InteractionCell, Danger.Deadly))
            {
                yield return new FloatMenuOption("PP_UploadPodDisabled".Translate("NoPath".Translate()), null);
                yield break;
            }

            AcceptanceReport report = CanAcceptPawn(selPawn);
            if (!report.Accepted)
            {
                if (!report.Reason.NullOrEmpty())
                {
                    yield return new FloatMenuOption(
                        HasAnyContents ? report.Reason : "PP_UploadPodDisabled".Translate(report.Reason).ToString(),
                        null);
                }

                yield break;
            }

            yield return FloatMenuUtility.DecoratePrioritizedTask(
                new FloatMenuOption("PP_UploadPodEnter".Translate(), () => SelectPawn(selPawn)),
                selPawn,
                this);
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

            Pawn occupant = Occupant;
            if (occupant != null)
            {
                yield return new Command_Action
                {
                    defaultLabel = "PP_UploadPodEject".Translate(),
                    defaultDesc = "PP_UploadPodEjectDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/PodEject", reportFailure: false) ?? BaseContent.WhiteTex,
                    action = EjectContents
                };
            }
            else if (selectedPawn != null)
            {
                yield return new Command_Action
                {
                    defaultLabel = "CommandCancelLoad".Translate(),
                    defaultDesc = "CommandCancelLoadDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel", reportFailure: false) ?? BaseContent.WhiteTex,
                    action = CancelLoad
                };
            }

            string skillName = targetSkill != null ? targetSkill.LabelCap.ToString() : "None".Translate().ToString();
            yield return new Command_Action
            {
                defaultLabel = "PP_UploadPodSelectSkill".Translate(skillName),
                defaultDesc = "PP_UploadPodSelectSkillDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/AssignOwner", reportFailure: false) ?? BaseContent.WhiteTex,
                action = () => OpenSkillSelector(occupant)
            };
        }

        private void OpenSkillSelector(Pawn occupant)
        {
            var options = new List<FloatMenuOption>();
            if (occupant != null)
            {
                int cap = GetPersonaSkillCap(occupant);
                List<SkillRecord> trainable = GetTrainableSkills(occupant);
                for (int i = 0; i < trainable.Count; i++)
                {
                    SkillRecord rec = trainable[i];
                    SkillDef def = rec.def;
                    float spCost = ArchiviumMath.ComputeSpCostForNextLevel(rec.levelInt);
                    options.Add(new FloatMenuOption(
                        $"{def.LabelCap} ({rec.levelInt} / {cap} - {spCost:0} Engrams)",
                        () => targetSkill = def));
                }
            }
            else
            {
                List<SkillDef> allSkills = DefDatabase<SkillDef>.AllDefsListForReading;
                for (int i = 0; i < allSkills.Count; i++)
                {
                    SkillDef def = allSkills[i];
                    options.Add(new FloatMenuOption(def.LabelCap, () => targetSkill = def));
                }
            }

            if (options.Count == 0)
            {
                options.Add(new FloatMenuOption("PP_UploadPodNoSkills".Translate(), null));
            }

            Find.WindowStack?.Add(new FloatMenu(options));
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref targetSkill, "targetSkill");
            Scribe_Values.Look(ref decryptionTicksProgress, "decryptionTicksProgress", 0);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder();
            string baseStr = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseStr))
            {
                sb.AppendLine(baseStr);
            }

            GameComponent_Archivium arch = GameComponent_Archivium.Current;
            Pawn occupant = Occupant;
            if (occupant != null)
            {
                bool decrypting = HasCollectiveEncryption(occupant);
                if (decrypting)
                {
                    float pct = Mathf.Clamp01((float)decryptionTicksProgress / ArchiviumMath.DecryptDurationTicks);
                    int tier = PersonaUtility.TryGetCoreTier(occupant, out int t) ? t : 2;
                    sb.AppendLine("PP_UploadPodDecryptInspect".Translate(
                        pct.ToStringPercent(),
                        ArchiviumMath.GetDecryptBonusEngrams(tier).ToString("0")));
                }
                else
                {
                    SkillRecord rec = targetSkill != null ? occupant.skills?.GetSkill(targetSkill) : null;
                    int cap = GetPersonaSkillCap(occupant);
                    if (rec != null)
                    {
                        float nextCost = ArchiviumMath.ComputeSpCostForNextLevel(rec.levelInt);
                        sb.AppendLine("PP_UploadPodProgressInspect".Translate(
                            targetSkill.LabelCap,
                            rec.levelInt,
                            cap,
                            rec.XpProgressPercent.ToStringPercent(),
                            nextCost.ToString("0")));
                    }
                }

                if (!IsPowered)
                {
                    sb.Append("PP_ArchiviumCoreOffline".Translate());
                }
                else if (arch == null || !arch.HasAnyActiveHub)
                {
                    sb.Append("PP_ArchiviumNoCore".Translate());
                }
                else if (!decrypting && arch.storedSkillPoints <= 0.001f)
                {
                    sb.Append("PP_UploadPodPoolEmpty".Translate());
                }
                else
                {
                    sb.Append("PP_ArchiviumPoolInspect".Translate(
                        arch.storedSkillPoints.ToString("0.0"),
                        arch.MaxCapacity.ToString("0")));
                }
            }
            else if (targetSkill != null)
            {
                sb.Append("PP_UploadPodTargetInspect".Translate(targetSkill.LabelCap));
            }

            return sb.ToString().TrimEndNewlines();
        }
    }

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
            if (siphonTicksDone % 60 == 0 && Spawned && Map != null)
            {
                GenTemperature.PushHeat(Position, Map, 18f);
            }

            if (siphonTicksDone >= ArchiviumMath.SiphonDurationTicks)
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
                PersonaWasteUtility.EmitWastepacks(this, 2);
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

    public class Building_ProtoArchivium : Building
    {
        private CompPowerTrader powerComp;
        private CompAffectedByFacilities facilitiesComp;

        public bool IsPowered => powerComp == null || powerComp.PowerOn;

        public List<Thing> LinkedFacilities => facilitiesComp?.LinkedFacilitiesListForReading;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            facilitiesComp = GetComp<CompAffectedByFacilities>();
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public int CountPoweredLinkedRelays()
        {
            if (!Spawned || Map == null)
            {
                return 0;
            }

            int count = GameComponent_Archivium.CountPoweredConduitSpiresOnMap(Map, Faction);
            return Mathf.Min(count, ArchiviumMath.ProtoArchiviumMaxRelays);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder();
            string baseStr = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseStr))
            {
                sb.AppendLine(baseStr);
            }

            ArchiviumHubUiUtility.AppendHubInspectLines(
                sb,
                isCore: false,
                isPowered: IsPowered,
                localRelays: CountPoweredLinkedRelays());

            return sb.ToString().TrimEndNewlines();
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
            {
                yield return g;
            }

            if (Faction != Faction.OfPlayer || !Spawned || Map == null)
            {
                yield break;
            }

            foreach (Gizmo g in ArchiviumHubUiUtility.GetHubSharedGizmos(this, isCore: false, isPowered: IsPowered))
            {
                yield return g;
            }
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(selPawn))
            {
                yield return opt;
            }

            foreach (FloatMenuOption opt in ArchiviumHubUiUtility.GetHubFloatMenuOptions(this, IsPowered, selPawn))
            {
                yield return opt;
            }
        }
    }

    public class Building_ConduitSpire : Building
    {
        private CompPowerTrader powerComp;

        public bool IsPowered => powerComp == null || powerComp.PowerOn;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder();
            string baseStr = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseStr))
            {
                sb.AppendLine(baseStr);
            }

            if (!IsPowered)
            {
                sb.Append("PP_ArchiviumCoreOffline".Translate());
                return sb.ToString().TrimEndNewlines();
            }

            if (!Spawned || Map?.listerThings == null)
            {
                return sb.ToString().TrimEndNewlines();
            }

            bool hasCore = false;
            bool hasProto = false;
            ThingDef coreDef = PersonaDefOf.PP_ArchiviumCore ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_ArchiviumCore");
            if (coreDef != null)
            {
                List<Thing> cores = Map.listerThings.ThingsOfDef(coreDef);
                for (int i = 0; i < cores.Count; i++)
                {
                    if (cores[i] is Building_ArchiviumCore c && c.Spawned && c.Faction == Faction && c.IsPowered)
                    {
                        hasCore = true;
                        break;
                    }
                }
            }

            if (!hasCore)
            {
                ThingDef protoDef = PersonaDefOf.PP_ProtoArchivium ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_ProtoArchivium");
                if (protoDef != null)
                {
                    List<Thing> protos = Map.listerThings.ThingsOfDef(protoDef);
                    for (int i = 0; i < protos.Count; i++)
                    {
                        if (protos[i] is Building_ProtoArchivium p && p.Spawned && p.Faction == Faction && p.IsPowered)
                        {
                            hasProto = true;
                            break;
                        }
                    }
                }
            }

            if (!hasCore && !hasProto)
            {
                sb.Append("PP_ConduitSpireNoHubInspect".Translate());
                return sb.ToString().TrimEndNewlines();
            }

            int maxSpires = hasCore ? ArchiviumMath.ArchiviumCoreMaxRelays : ArchiviumMath.ProtoArchiviumMaxRelays;
            int poweredSpires = GameComponent_Archivium.CountPoweredConduitSpiresOnMap(Map, Faction);
            int usedSpires = Mathf.Min(poweredSpires, maxSpires);
            if (poweredSpires > maxSpires)
            {
                sb.Append("PP_ConduitSpireCapReachedInspect".Translate(usedSpires, maxSpires));
            }
            else
            {
                sb.Append("PP_ConduitSpireActiveInspect".Translate(usedSpires, maxSpires));
            }

            return sb.ToString().TrimEndNewlines();
        }
    }

    public class PlaceWorker_SingleArchiviumHubOnMap : PlaceWorker
    {
        public static bool IsHubEntityDef(BuildableDef def)
        {
            string dn = def?.defName;
            return dn == "PP_ProtoArchivium" || dn == "PP_ArchiviumCore";
        }

        public static bool IsUpgradePlacementOverProto(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Thing existingThing)
        {
            if (checkingDef?.defName != "PP_ArchiviumCore"
                || existingThing == null
                || existingThing.def?.defName != "PP_ProtoArchivium")
            {
                return false;
            }

            CellRect targetRect = GenAdj.OccupiedRect(loc, rot, checkingDef.Size);
            CellRect protoRect = existingThing.OccupiedRect();
            return targetRect.Contains(protoRect.Min) && targetRect.Contains(protoRect.Max);
        }

        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            if (map?.listerThings == null || !IsHubHubCheckNeeded(checkingDef))
            {
                return true;
            }

            List<Thing> allBuildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < allBuildings.Count; i++)
            {
                Thing b = allBuildings[i];
                if (b == null || b == thingToIgnore || b == thing || b.Faction != Faction.OfPlayer)
                {
                    continue;
                }

                BuildableDef entityDef = b.def.entityDefToBuild ?? b.def;
                if (!IsHubEntityDef(entityDef))
                {
                    continue;
                }

                return "PP_OnlyOneArchiviumHubPerMap".Translate();
            }

            List<Thing> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint);
            for (int i = 0; i < blueprints.Count; i++)
            {
                Thing bp = blueprints[i];
                if (bp == null || bp == thingToIgnore || bp == thing || bp.Faction != Faction.OfPlayer)
                {
                    continue;
                }

                if (IsHubEntityDef(bp.def.entityDefToBuild))
                {
                    return "PP_OnlyOneArchiviumHubPerMap".Translate();
                }
            }

            return true;
        }

        private static bool IsHubHubCheckNeeded(BuildableDef def)
        {
            return IsHubEntityDef(def);
        }
    }

    public static class ArchiviumHubUiUtility
    {
        public static string GetDirectiveLabel(ArchiviumDirectiveMode mode)
        {
            switch (mode)
            {
                case ArchiviumDirectiveMode.LaborOverclock:
                    return "PP_DirectiveLaborLabel".Translate();
                case ArchiviumDirectiveMode.CombatAegis:
                    return "PP_DirectiveAegisLabel".Translate();
                default:
                    return "PP_DirectiveIdleLabel".Translate();
            }
        }

        public static void AppendHubInspectLines(StringBuilder sb, bool isCore, bool isPowered, int localRelays)
        {
            GameComponent_Archivium arch = GameComponent_Archivium.Current;
            if (arch == null)
            {
                int localCap = ArchiviumMath.ComputeHubNodeCapacity(
                    hasArchiviumCore: isCore && isPowered,
                    hasProtoArchivium: !isCore && isPowered,
                    localRelays);
                sb.Append("PP_ArchiviumUplinkInspect".Translate(0, localCap, localRelays));
                return;
            }

            int spiresShown = isCore ? arch.ActiveRelayCount : localRelays;
            sb.AppendLine("PP_ArchiviumUplinkInspect".Translate(arch.UsedNodeCapacity, arch.TotalNodeCapacity, spiresShown));
            sb.AppendLine("PP_ArchiviumPoolInspect".Translate(arch.storedSkillPoints.ToString("0.0"), arch.MaxCapacity.ToString("0")));

            if (!isPowered)
            {
                sb.Append("PP_ArchiviumCoreOffline".Translate());
                return;
            }

            if (isCore)
            {
                sb.AppendLine("PP_ArchiviumRateInspect".Translate(
                    arch.LastDailyGenerationRate.ToString("0.00"),
                    arch.ActiveRackCount));
            }
            else
            {
                sb.AppendLine("PP_ProtoRateInspect".Translate(arch.LastDailyGenerationRate.ToString("0.00")));
            }

            float drain = arch.LastDailyDrainRate;
            string modeLabel = GetDirectiveLabel(arch.activeDirective);
            if (drain > 0f)
            {
                string netSign = arch.LastNetDailyRate >= 0f ? "+" : string.Empty;
                sb.Append("PP_ArchiviumDirectiveActiveInspect".Translate(
                    modeLabel,
                    drain.ToString("0.0"),
                    $"{netSign}{arch.LastNetDailyRate:0.00}"));
            }
            else
            {
                sb.Append("PP_ArchiviumDirectiveIdleInspect".Translate(modeLabel));
            }
        }

        public static IEnumerable<Gizmo> GetHubSharedGizmos(Building hub, bool isCore, bool isPowered)
        {
            if (hub == null || hub.Faction != Faction.OfPlayer || !hub.Spawned || hub.Map == null)
            {
                yield break;
            }

            GameComponent_Archivium arch = GameComponent_Archivium.Current;
            if (arch == null)
            {
                yield break;
            }

            bool hasCoreTier = arch.HasActiveCore || isCore;
            string curModeLabel = GetDirectiveLabel(arch.activeDirective);
            var directiveCmd = new Command_Action
            {
                defaultLabel = "PP_ArchiviumDirectiveGizmo".Translate(curModeLabel),
                defaultDesc = (hasCoreTier ? "PP_ArchiviumDirectiveGizmoCoreDesc" : "PP_ArchiviumDirectiveGizmoProtoDesc").Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Link", reportFailure: false)
                    ?? ContentFinder<Texture2D>.Get("UI/Icons/Study", reportFailure: false)
                    ?? BaseContent.WhiteTex,
                action = () => OpenDirectiveMenu(arch, hasCoreTier)
            };
            if (!isPowered)
            {
                directiveCmd.Disable("PP_ArchiviumCoreOffline".Translate());
            }
            yield return directiveCmd;

            float counterCost = isCore ? ArchiviumMath.CounterPulseCoreCost : ArchiviumMath.CounterPulseProtoCost;
            var counterCmd = new Command_Action
            {
                defaultLabel = "PP_CounterPulseGizmo".Translate(counterCost.ToString("0")),
                defaultDesc = (isCore ? "PP_CounterPulseCoreDesc" : "PP_CounterPulseProtoDesc").Translate(counterCost.ToString("0")),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/ReleaseAnimals", reportFailure: false)
                    ?? ContentFinder<Texture2D>.Get("UI/Commands/Halt", reportFailure: false)
                    ?? BaseContent.WhiteTex,
                action = () => arch.TryFireCounterPulse(hub, isCore)
            };
            int counterRem = arch.GetCounterPulseRemainingTicks();
            if (!isPowered)
            {
                counterCmd.Disable("PP_ArchiviumCoreOffline".Translate());
            }
            else if (counterRem > 0)
            {
                counterCmd.Disable("PP_PulseCooldownReason".Translate(counterRem.ToStringTicksToPeriod()));
            }
            else if (arch.storedSkillPoints + 0.001f < counterCost)
            {
                counterCmd.Disable("PP_NotEnoughEngramsReason".Translate(counterCost.ToString("0")));
            }
            yield return counterCmd;

            if (isCore && hub is Building_ArchiviumCore coreHub)
            {
                var surgeCmd = new Command_Action
                {
                    defaultLabel = "PP_AegisSurgeGizmo".Translate(ArchiviumMath.AegisSurgeCost.ToString("0")),
                    defaultDesc = "PP_AegisSurgeDesc".Translate(ArchiviumMath.AegisSurgeCost.ToString("0")),
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/Draft", reportFailure: false) ?? BaseContent.WhiteTex,
                    action = () => arch.TryFireAegisSurge(coreHub)
                };
                int surgeRem = arch.GetAegisSurgeRemainingTicks();
                if (!isPowered)
                {
                    surgeCmd.Disable("PP_ArchiviumCoreOffline".Translate());
                }
                else if (surgeRem > 0)
                {
                    surgeCmd.Disable("PP_PulseCooldownReason".Translate(surgeRem.ToStringTicksToPeriod()));
                }
                else if (arch.storedSkillPoints + 0.001f < ArchiviumMath.AegisSurgeCost)
                {
                    surgeCmd.Disable("PP_NotEnoughEngramsReason".Translate(ArchiviumMath.AegisSurgeCost.ToString("0")));
                }
                yield return surgeCmd;
            }

            var assimCmd = new Command_Action
            {
                defaultLabel = "PP_AssimilateTelemetryGizmo".Translate(),
                defaultDesc = "PP_AssimilateTelemetryGizmoDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Icons/Study", reportFailure: false) ?? BaseContent.WhiteTex,
                action = () => OpenAssimilatePawnMenu(hub)
            };
            if (!isPowered)
            {
                assimCmd.Disable("PP_ArchiviumCoreOffline".Translate());
            }
            else if (arch.MaxCapacity > 0f && arch.storedSkillPoints >= arch.MaxCapacity - 0.01f)
            {
                assimCmd.Disable("PP_ArchiviumPoolFullReason".Translate());
            }
            else if (!ArchiviumTelemetryUtility.HasAnyTelemetryOnMap(hub.Map))
            {
                assimCmd.Disable("PP_NoTelemetryOnMapReason".Translate());
            }
            yield return assimCmd;

            if (Prefs.DevMode)
            {
                yield return new Command_Action
                {
                    defaultLabel = "DEV: +25 Engrams",
                    action = () => arch.AddSkillPoints(25f)
                };
                yield return new Command_Action
                {
                    defaultLabel = "DEV: Reset pulse cooldowns",
                    action = () =>
                    {
                        arch.nextCounterPulseTick = 0;
                        arch.nextAegisSurgeTick = 0;
                    }
                };
            }
        }

        private static void OpenDirectiveMenu(GameComponent_Archivium arch, bool hasCore)
        {
            float laborDrain = ArchiviumMath.GetDirectiveDrainPerDay(ArchiviumDirectiveMode.LaborOverclock, hasCore);
            float aegisDrain = ArchiviumMath.GetDirectiveDrainPerDay(ArchiviumDirectiveMode.CombatAegis, hasCore);
            bool hasEngrams = arch.storedSkillPoints > 0.01f;

            var options = new List<FloatMenuOption>
            {
                new FloatMenuOption(
                    "PP_DirectiveMenuIdle".Translate(),
                    () => arch.SetDirective(ArchiviumDirectiveMode.Idle))
            };

            string laborText = (hasCore ? "PP_DirectiveMenuLaborCore" : "PP_DirectiveMenuLaborProto")
                .Translate(laborDrain.ToString("0.0"));
            string aegisText = (hasCore ? "PP_DirectiveMenuAegisCore" : "PP_DirectiveMenuAegisProto")
                .Translate(aegisDrain.ToString("0.0"));

            if (hasEngrams)
            {
                options.Add(new FloatMenuOption(laborText, () => arch.SetDirective(ArchiviumDirectiveMode.LaborOverclock)));
                options.Add(new FloatMenuOption(aegisText, () => arch.SetDirective(ArchiviumDirectiveMode.CombatAegis)));
            }
            else
            {
                options.Add(new FloatMenuOption(laborText + " (" + "PP_UploadPodPoolEmpty".Translate() + ")", null));
                options.Add(new FloatMenuOption(aegisText + " (" + "PP_UploadPodPoolEmpty".Translate() + ")", null));
            }

            Find.WindowStack?.Add(new FloatMenu(options));
        }

        private static void OpenAssimilatePawnMenu(Building hub)
        {
            List<Pawn> colonists = hub?.Map?.mapPawns?.FreeColonistsSpawned;
            var options = new List<FloatMenuOption>();
            JobDef jobDef = PersonaDefOf.PP_AssimilateTelemetry ?? DefDatabase<JobDef>.GetNamedSilentFail("PP_AssimilateTelemetry");

            if (colonists != null && jobDef != null)
            {
                for (int i = 0; i < colonists.Count; i++)
                {
                    Pawn p = colonists[i];
                    if (p == null || p.Dead || p.Downed || !p.CanReserveAndReach(hub, PathEndMode.Touch, Danger.Deadly))
                    {
                        continue;
                    }

                    Thing drive = ArchiviumTelemetryUtility.FindBestTelemetryForPawn(p);
                    if (drive == null)
                    {
                        continue;
                    }

                    float engrams = ArchiviumMath.GetHubAssimilateEngrams(drive.def);
                    Pawn worker = p;
                    Thing targetDrive = drive;
                    options.Add(new FloatMenuOption(
                        "PP_AssimilateMenuWorkerEntry".Translate(worker.LabelShortCap, targetDrive.LabelNoCount, engrams.ToString("0")),
                        () =>
                        {
                            Job job = JobMaker.MakeJob(jobDef, hub, targetDrive);
                            job.count = 1;
                            worker.jobs?.TryTakeOrderedJob(job, JobTag.Misc);
                        }));
                }
            }

            if (options.Count == 0)
            {
                options.Add(new FloatMenuOption("PP_NoTelemetryOnMapReason".Translate(), null));
            }

            Find.WindowStack?.Add(new FloatMenu(options));
        }

        public static IEnumerable<FloatMenuOption> GetHubFloatMenuOptions(Building hub, bool isPowered, Pawn selPawn)
        {
            if (selPawn == null || hub == null || hub.Faction != Faction.OfPlayer || !isPowered)
            {
                yield break;
            }

            GameComponent_Archivium arch = GameComponent_Archivium.Current;
            if (arch == null || (arch.MaxCapacity > 0f && arch.storedSkillPoints >= arch.MaxCapacity - 0.01f))
            {
                yield break;
            }

            JobDef jobDef = PersonaDefOf.PP_AssimilateTelemetry ?? DefDatabase<JobDef>.GetNamedSilentFail("PP_AssimilateTelemetry");
            if (jobDef == null || !selPawn.CanReserveAndReach(hub, PathEndMode.Touch, Danger.Deadly))
            {
                yield break;
            }

            Thing drive = ArchiviumTelemetryUtility.FindBestTelemetryForPawn(selPawn);
            if (drive == null)
            {
                yield break;
            }

            float engrams = ArchiviumMath.GetHubAssimilateEngrams(drive.def);
            yield return new FloatMenuOption(
                "PP_AssimilateFloatMenu".Translate(drive.LabelNoCount, engrams.ToString("0")),
                () =>
                {
                    Job job = JobMaker.MakeJob(jobDef, hub, drive);
                    job.count = 1;
                    selPawn.jobs?.TryTakeOrderedJob(job, JobTag.Misc);
                });
        }
    }
}
