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

            Gizmo uplink = ArchiviumHubUiUtility.TryMakeUplinkGizmo(this, IsPowered);
            if (uplink != null)
            {
                yield return uplink;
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
}
