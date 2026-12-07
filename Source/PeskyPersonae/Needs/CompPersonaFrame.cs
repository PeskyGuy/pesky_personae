using System.Collections.Generic;
using PeskyPersonae.Core;
using PeskyPersonae.Health;
using PeskyPersonae.Production;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace PeskyPersonae.Needs
{
    public class CompProperties_PersonaFrame : CompProperties
    {
        public CompProperties_PersonaFrame()
        {
            compClass = typeof(CompPersonaFrame);
        }
    }

    public class CompPersonaFrame : ThingComp
    {
        private const int FrameColorGizmoGroupKey = 749182311;
        private const int StandbyGizmoGroupKey = 749182312;
        private const int ExportTelemetryGizmoGroupKey = 749182313;
        private const int AutoExportTelemetryGizmoGroupKey = 749182316;

        public int nextWorkScanTick;
        public int nextApparelCheckTick;
        public int nextPowerCellPackTick;
        public bool isInStandby;
        public bool manualStandby;
        public bool isPowerDormant;
        public bool coreExtracted;
        public bool isForeignCore;
        public bool commandFeedbackTriggered;
        // 0 = chassis tier fallback (legacy saves).
        public int installedCoreTier;
        public float repairMaterialCredit;
        public float fieldTelemetryProgress;
        public bool telemetryReadyNotified;
        public bool autoExportTelemetry;
        public int lastCombatActivityTick;
        private int[] lastTelemetryBurstTicks;
        public Color? accentColor;
        public HeadTypeDef pendingRefitHead;
        public BodyTypeDef pendingRefitBody;

        public Pawn PawnOwner => parent as Pawn;

        public override void PostPostMake()
        {
            base.PostPostMake();
            EnsureMechanicalHeadAndStyle();
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            EnsureNativePersonaGenes();
            PersonaDorsalRenderUtility.MigrateLegacyDorsalImplants(PawnOwner);
        }

        public void EnsureNativePersonaGenes()
        {
            Pawn pawn = PawnOwner;
            if (pawn?.genes == null || !ModsConfig.BiotechActive || !PersonaUtility.TryGetTierExtension(pawn, out PersonaTierExtension chassisExt))
            {
                return;
            }

            GeneDef mechPhys = PersonaDefOf.PP_Gene_MechanicalPhysiology
                ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_MechanicalPhysiology");
            if (mechPhys != null && pawn.genes.GetGene(mechPhys) == null)
            {
                pawn.genes.AddGene(mechPhys, xenogene: false);
            }

            int coreTier = installedCoreTier >= 1 && installedCoreTier <= 4
                ? installedCoreTier
                : (int)chassisExt.TierKind;
            GeneDef coreGene = PersonaUtility.GetCoreGeneForTier(coreTier);
            if (coreGene != null && pawn.genes.GetGene(coreGene) == null)
            {
                pawn.genes.AddGene(coreGene, xenogene: false);
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref nextWorkScanTick, "nextWorkScanTick", 0);
            Scribe_Values.Look(ref nextApparelCheckTick, "nextApparelCheckTick", 0);
            Scribe_Values.Look(ref isInStandby, "isInStandby", false);
            Scribe_Values.Look(ref manualStandby, "manualStandby", false);
            Scribe_Values.Look(ref isPowerDormant, "isPowerDormant", false);
            Scribe_Values.Look(ref coreExtracted, "coreExtracted", false);
            Scribe_Values.Look(ref isForeignCore, "isForeignCore", false);
            Scribe_Values.Look(ref commandFeedbackTriggered, "commandFeedbackTriggered", false);
            Scribe_Values.Look(ref installedCoreTier, "installedCoreTier", 0);
            Scribe_Values.Look(ref repairMaterialCredit, "repairMaterialCredit", 0f);
            Scribe_Values.Look(ref fieldTelemetryProgress, "fieldTelemetryProgress", 0f);
            Scribe_Values.Look(ref telemetryReadyNotified, "telemetryReadyNotified", false);
            Scribe_Values.Look(ref autoExportTelemetry, "autoExportTelemetry", false);
            Scribe_Values.Look(ref lastCombatActivityTick, "lastCombatActivityTick", 0);
            Scribe_Values.Look(ref accentColor, "accentColor");
            Scribe_Defs.Look(ref pendingRefitHead, "pendingRefitHead");
            Scribe_Defs.Look(ref pendingRefitBody, "pendingRefitBody");

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                PersonaDorsalRenderUtility.MigrateLegacyDorsalImplants(PawnOwner);
            }
        }

        public void SetManualStandby(bool enabled)
        {
            manualStandby = enabled;
            if (!enabled)
            {
                isInStandby = false;
            }

            Pawn pawn = PawnOwner;
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.Drafted || pawn.jobs == null)
            {
                return;
            }

            if (enabled)
            {
                pawn.jobs.CheckForJobOverride();
            }
            else if (pawn.CurJobDef == PersonaDefOf.PP_Standby)
            {
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            Pawn pawn = PawnOwner;
            if (pawn == null || pawn.Dead || pawn.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            Texture2D paintIcon = ContentFinder<Texture2D>.Get("UI/Designators/Paint", reportFailure: false)
                ?? BaseContent.WhiteTex;

            yield return new Command_Action
            {
                defaultLabel = "PP_FrameColorGizmo".Translate(),
                defaultDesc = "PP_FrameColorGizmoDesc".Translate(),
                icon = paintIcon,
                defaultIconColor = PersonaUtility.GetPersonaAccentColor(pawn),
                groupKey = FrameColorGizmoGroupKey,
                action = () => OpenFrameColorDialog(pawn)
            };

            yield return new Command_Toggle
            {
                defaultLabel = "PP_StandbyGizmo".Translate(),
                defaultDesc = "PP_StandbyGizmoDesc".Translate(),
                icon = TexCommand.DesirePower ?? BaseContent.WhiteTex,
                groupKey = StandbyGizmoGroupKey,
                isActive = () => manualStandby,
                toggleAction = () => SetManualStandby(!manualStandby)
            };

            if (PersonaUtility.TryGetCoreTier(pawn, out int coreTier)
                && PersonaTelemetryUtility.IsTelemetryNeededForTier(coreTier))
            {
                ThingDef telemetryDef = PersonaTelemetryUtility.GetTelemetryThingDef(coreTier);
                if (telemetryDef != null)
                {
                    if (Find.Selector?.SingleSelectedThing == pawn)
                    {
                        yield return new Gizmo_PersonaTelemetryProgress(this, coreTier, telemetryDef);

                        if (DebugSettings.ShowDevGizmos && fieldTelemetryProgress < 1f)
                        {
                            yield return new Command_Action
                            {
                                defaultLabel = "DEV: Telemetry +25%",
                                action = () =>
                                {
                                    fieldTelemetryProgress = Mathf.Min(1f, fieldTelemetryProgress + 0.25f);
                                    if (fieldTelemetryProgress >= 1f)
                                    {
                                        telemetryReadyNotified = true;
                                    }
                                }
                            };
                        }
                    }

                    if (PersonaTelemetryUtility.IsArchiviumTelemetryFuelUnlocked())
                    {
                        Texture2D autoIcon = telemetryDef.uiIcon
                            ?? ContentFinder<Texture2D>.Get("UI/Icons/Study", reportFailure: false)
                            ?? BaseContent.WhiteTex;

                        yield return new Command_Toggle
                        {
                            defaultLabel = "PP_AutoExportTelemetryGizmo".Translate(),
                            defaultDesc = "PP_AutoExportTelemetryGizmoDesc".Translate(telemetryDef.label),
                            icon = autoIcon,
                            groupKey = AutoExportTelemetryGizmoGroupKey,
                            isActive = () => autoExportTelemetry,
                            toggleAction = () =>
                            {
                                autoExportTelemetry = !autoExportTelemetry;
                                if (autoExportTelemetry && fieldTelemetryProgress >= 1f)
                                {
                                    ExportFieldTelemetry();
                                }
                            }
                        };
                    }

                    if (fieldTelemetryProgress >= 1f)
                    {
                        Texture2D studyIcon = telemetryDef.uiIcon
                            ?? ContentFinder<Texture2D>.Get("UI/Icons/Study", reportFailure: false)
                            ?? BaseContent.WhiteTex;

                        yield return new Command_Action
                        {
                            defaultLabel = "PP_ExportTelemetryGizmo".Translate(telemetryDef.label),
                            defaultDesc = "PP_ExportTelemetryGizmoDesc".Translate(telemetryDef.label),
                            icon = studyIcon,
                            groupKey = ExportTelemetryGizmoGroupKey,
                            action = () => ExportFieldTelemetry()
                        };
                    }
                }
            }
        }

        public void ResetFieldTelemetry()
        {
            fieldTelemetryProgress = 0f;
            telemetryReadyNotified = false;
        }

        public bool AccumulateFieldTelemetry(float intervalTicks, bool inStandby, bool isDormant)
        {
            Pawn pawn = PawnOwner;
            if (pawn == null || fieldTelemetryProgress >= 1f)
            {
                if (pawn != null && fieldTelemetryProgress >= 1f && autoExportTelemetry && pawn.Spawned && !pawn.Dead)
                {
                    ExportFieldTelemetry();
                }
                return false;
            }

            if (!PersonaUtility.TryGetCoreTier(pawn, out int coreTier)
                || !PersonaTelemetryUtility.IsTelemetryNeededForTier(coreTier))
            {
                return false;
            }

            int nowTick = Current.Game != null && Find.TickManager != null ? Find.TickManager.TicksGame : 0;
            bool activelyEngaged = !pawn.Drafted
                || Current.Game == null
                || PersonaTelemetryUtility.IsActivelyEngagedInCombat(pawn, lastCombatActivityTick, nowTick);
            float weight = PersonaTelemetryUtility.ComputeActivityWeight(
                pawn.CurJobDef,
                pawn.Drafted,
                inStandby,
                isDormant,
                activelyEngaged) * PersonaTelemetryUtility.GetPawnTelemetryMultiplier(pawn);
            float delta = PersonaTelemetryUtility.ComputeProgressDelta(coreTier, intervalTicks, weight, pawn);
            if (delta <= 0f)
            {
                return false;
            }

            return ApplyTelemetryDelta(pawn, coreTier, delta);
        }

        public void RecordCombatActivity(int currentTick = -1)
        {
            int tick = currentTick >= 0
                ? currentTick
                : (Current.Game != null && Find.TickManager != null ? Find.TickManager.TicksGame : 0);
            if (tick > lastCombatActivityTick)
            {
                lastCombatActivityTick = tick;
            }
        }

        public bool TryAddFieldTelemetryBurst(TelemetryBurstKind kind, int currentTick = -1)
        {
            Pawn pawn = PawnOwner;
            if (pawn == null || pawn.Dead || pawn.Faction != Faction.OfPlayer || fieldTelemetryProgress >= 1f)
            {
                return false;
            }

            if (manualStandby || isInStandby || isPowerDormant)
            {
                return false;
            }

            if (!PersonaUtility.TryGetCoreTier(pawn, out int coreTier)
                || !PersonaTelemetryUtility.IsTelemetryNeededForTier(coreTier))
            {
                return false;
            }

            float slowdown = PersonaTelemetryUtility.GetEffectiveRepeatSlowdownFactor(coreTier, pawn);
            float gain = (PersonaTelemetryUtility.GetBurstProgressGain(kind, coreTier) / slowdown)
                * PersonaTelemetryUtility.GetPawnTelemetryMultiplier(pawn);
            if (gain <= 0f)
            {
                return false;
            }

            int tick = currentTick >= 0
                ? currentTick
                : (Current.Game != null && Find.TickManager != null ? Find.TickManager.TicksGame : 0);
            int cooldown = PersonaTelemetryUtility.GetBurstCooldownTicks(kind);
            lastTelemetryBurstTicks ??= new int[8];
            int idx = (int)kind;
            if (idx >= 0 && idx < lastTelemetryBurstTicks.Length && cooldown > 0 && lastTelemetryBurstTicks[idx] > 0)
            {
                if (tick >= lastTelemetryBurstTicks[idx] && (tick - lastTelemetryBurstTicks[idx]) < cooldown)
                {
                    return false;
                }
            }

            if (idx >= 0 && idx < lastTelemetryBurstTicks.Length && tick > 0)
            {
                lastTelemetryBurstTicks[idx] = tick;
            }

            if (Current.Game != null && pawn.Spawned && pawn.Map != null)
            {
                int pct = Mathf.Max(1, Mathf.RoundToInt(gain * 100f));
                MoteMaker.ThrowText(
                    pawn.DrawPos + new Vector3(0f, 0f, 0.45f),
                    pawn.Map,
                    "PP_TelemetryBurstMote".Translate(pct),
                    new Color(0.55f, 0.92f, 0.98f),
                    2.1f);
            }

            return ApplyTelemetryDelta(pawn, coreTier, gain);
        }

        private bool ApplyTelemetryDelta(Pawn pawn, int coreTier, float delta)
        {
            fieldTelemetryProgress = Mathf.Min(1f, fieldTelemetryProgress + delta);
            if (fieldTelemetryProgress >= 1f && autoExportTelemetry && pawn.Spawned && !pawn.Dead)
            {
                ExportFieldTelemetry();
                return true;
            }

            if (fieldTelemetryProgress >= 1f && !telemetryReadyNotified)
            {
                telemetryReadyNotified = true;
                ThingDef telemetryDef = PersonaTelemetryUtility.GetTelemetryThingDef(coreTier);
                if (telemetryDef != null && Current.Game != null)
                {
                    Messages.Message(
                        "PP_TelemetryReadyMsg".Translate(pawn.LabelShortCap, telemetryDef.label),
                        pawn,
                        MessageTypeDefOf.PositiveEvent);
                }
            }

            return true;
        }

        public Thing ExportFieldTelemetry()
        {
            Pawn pawn = PawnOwner;
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Map == null || fieldTelemetryProgress < 1f)
            {
                return null;
            }

            if (!PersonaUtility.TryGetCoreTier(pawn, out int coreTier)
                || !PersonaTelemetryUtility.IsTelemetryNeededForTier(coreTier))
            {
                return null;
            }

            ThingDef telemetryDef = PersonaTelemetryUtility.GetTelemetryThingDef(coreTier);
            if (telemetryDef == null)
            {
                return null;
            }

            Thing drive = ThingMaker.MakeThing(telemetryDef);
            GenPlace.TryPlaceThing(drive, pawn.Position, pawn.Map, ThingPlaceMode.Near);
            ResetFieldTelemetry();

            if (SoundDefOf.MechChargerStart != null)
            {
                SoundDefOf.MechChargerStart.PlayOneShot(pawn);
            }

            Messages.Message(
                "PP_TelemetryExportedMsg".Translate(pawn.LabelShortCap, drive.LabelCap),
                drive,
                MessageTypeDefOf.PositiveEvent);

            return drive;
        }

        private static void OpenFrameColorDialog(Pawn fallbackPawn)
        {
            var targets = new List<Pawn>();
            List<object> selected = Find.Selector?.SelectedObjectsListForReading;
            if (selected != null)
            {
                for (int i = 0; i < selected.Count; i++)
                {
                    if (selected[i] is Pawn p
                        && !p.Dead
                        && p.Faction == Faction.OfPlayer
                        && p.TryGetComp<CompPersonaFrame>() != null)
                    {
                        targets.Add(p);
                    }
                }
            }

            if (targets.Count == 0 && fallbackPawn != null)
            {
                targets.Add(fallbackPawn);
            }

            if (targets.Count > 0)
            {
                Find.WindowStack?.Add(new Dialog_PersonaColor(targets));
            }
        }

        public void WakeFromStandby()
        {
            isInStandby = false;
            nextWorkScanTick = 0;
        }

        public override string CompInspectStringExtra()
        {
            Pawn pawn = PawnOwner;
            if (pawn == null)
            {
                return null;
            }

            string coreLine = null;
            if (installedCoreTier >= 1
                && installedCoreTier <= 4
                && (!PersonaUtility.TryGetTierExtension(pawn, out PersonaTierExtension chassisExt)
                    || (int)chassisExt.TierKind != installedCoreTier))
            {
                coreLine = "PP_InstalledCoreInspect".Translate(PersonaTierMetrics.GetCoreDisplayName(installedCoreTier));
            }

            string standbyLine = (isInStandby || manualStandby) ? "PP_StandbyActive".Translate().ToString() : null;

            string telemetryLine = null;
            if (pawn.Faction == Faction.OfPlayer
                && !pawn.Dead
                && PersonaUtility.TryGetCoreTier(pawn, out int telemetryTier)
                && PersonaTelemetryUtility.IsTelemetryNeededForTier(telemetryTier))
            {
                ThingDef telemetryDef = PersonaTelemetryUtility.GetTelemetryThingDef(telemetryTier);
                if (telemetryDef != null)
                {
                    if (fieldTelemetryProgress >= 1f)
                    {
                        telemetryLine = "PP_TelemetryItemInspectReady".Translate(telemetryDef.LabelCap).ToString();
                    }
                    else
                    {
                        bool inStandbyNow = isInStandby || manualStandby;
                        float weight = PersonaTelemetryUtility.ComputeActivityWeight(pawn.CurJobDef, pawn.Drafted, inStandbyNow, isPowerDormant);
                        string stateLabel;
                        if (weight >= PersonaTelemetryUtility.DraftedActivityWeight)
                        {
                            stateLabel = "PP_TelemetryStateCombat".Translate();
                        }
                        else if (weight > 0f)
                        {
                            stateLabel = "PP_TelemetryStateLogging".Translate();
                        }
                        else
                        {
                            stateLabel = "PP_TelemetryStatePaused".Translate();
                        }

                        telemetryLine = "PP_TelemetryItemInspectProgress".Translate(
                            telemetryDef.LabelCap,
                            fieldTelemetryProgress.ToStringPercent(),
                            stateLabel).ToString();
                    }
                }
                else
                {
                    telemetryLine = fieldTelemetryProgress >= 1f
                        ? "PP_TelemetryInspectReady".Translate().ToString()
                        : "PP_TelemetryInspectProgress".Translate(fieldTelemetryProgress.ToStringPercent()).ToString();
                }
            }

            string result = null;
            if (coreLine != null)
            {
                result = coreLine;
            }
            if (standbyLine != null)
            {
                result = result == null ? standbyLine : result + "\n" + standbyLine;
            }
            if (telemetryLine != null)
            {
                result = result == null ? telemetryLine : result + "\n" + telemetryLine;
            }

            return result;
        }

        public override IEnumerable<StatDrawEntry> SpecialDisplayStats()
        {
            Pawn pawn = PawnOwner;
            if (pawn == null
                || pawn.Dead
                || pawn.Faction != Faction.OfPlayer
                || !PersonaUtility.TryGetCoreTier(pawn, out int coreTier)
                || !PersonaTelemetryUtility.IsTelemetryNeededForTier(coreTier))
            {
                yield break;
            }

            ThingDef telemetryDef = PersonaTelemetryUtility.GetTelemetryThingDef(coreTier);
            if (telemetryDef == null)
            {
                yield break;
            }

            float clamped = Mathf.Clamp01(fieldTelemetryProgress);
            bool inStandbyNow = isInStandby || manualStandby;
            float weight = PersonaTelemetryUtility.ComputeActivityWeight(pawn.CurJobDef, pawn.Drafted, inStandbyNow, isPowerDormant)
                * PersonaTelemetryUtility.GetPawnTelemetryMultiplier(pawn);
            float requiredDays = PersonaTelemetryUtility.GetEffectiveRequiredActiveWorkTicks(coreTier, pawn) / PersonaTelemetryUtility.TicksPerDay;
            float remDays = PersonaTelemetryUtility.ComputeRemainingActiveWorkDays(coreTier, clamped, weight, pawn);
            string remText = clamped >= 1f
                ? "0h"
                : Mathf.CeilToInt(remDays * PersonaTelemetryUtility.TicksPerDay).ToStringTicksToPeriod(allowSeconds: false, shortForm: true);

            var hyperlinks = new List<Dialog_InfoCard.Hyperlink> { new Dialog_InfoCard.Hyperlink(telemetryDef) };
            List<ResearchProjectDef> deps = PersonaTelemetryUtility.GetDependentProjectsForTier(coreTier);
            for (int i = 0; i < deps.Count; i++)
            {
                if (deps[i] != null)
                {
                    hyperlinks.Add(new Dialog_InfoCard.Hyperlink(deps[i]));
                }
            }

            yield return new StatDrawEntry(
                StatCategoryDefOf.BasicsPawn,
                telemetryDef.LabelCap,
                clamped.ToStringPercent(),
                "PP_TelemetryPawnStatDesc".Translate(telemetryDef.label, requiredDays.ToString("0.#"), remText),
                4050,
                hyperlinks: hyperlinks);
        }

        public override void PostPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
        {
            base.PostPostApplyDamage(dinfo, totalDamageDealt);

            Pawn pawn = PawnOwner;
            if (pawn != null && !pawn.Dead && pawn.Faction == Faction.OfPlayer)
            {
                RecordCombatActivity();
                if (dinfo.Def == DamageDefOf.EMP)
                {
                    TryAddFieldTelemetryBurst(TelemetryBurstKind.EmpSurvived);
                }
                else if (totalDamageDealt >= 10f && (dinfo.Instigator != null || (dinfo.Def != null && dinfo.Def.isExplosive)))
                {
                    TryAddFieldTelemetryBurst(TelemetryBurstKind.CombatDamageTaken);
                }
            }

            if (pawn != null && (pawn.Downed || pawn.Dead) && pawn.MapHeld != null)
            {
                PeskyPersonae.FactionOps.PersonaOverseerUtility.TryTriggerOverseerCommandFeedback(pawn, pawn.MapHeld);
            }
        }

        public override void Notify_Killed(Map prevMap, DamageInfo? dinfo = null)
        {
            base.Notify_Killed(prevMap, dinfo);

            Pawn pawn = PawnOwner;
            if (pawn == null || prevMap == null)
            {
                return;
            }

            PeskyPersonae.FactionOps.PersonaOverseerUtility.TryTriggerOverseerCommandFeedback(pawn, prevMap);

            if (coreExtracted || PersonaNpcCoreSalvageUtility.IsForeignNpcCore(pawn, this))
            {
                return;
            }

            if (!PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension coreExt) || !coreExt.preserveCoreOnDeath)
            {
                return;
            }

            BodyPartRecord brain = pawn.health?.hediffSet?.GetBrain();
            if (brain == null)
            {
                return;
            }

            ThingDef coreDef = PersonaUtility.GetCoreDefForTier(coreExt.TierKind);
            if (coreDef == null)
            {
                return;
            }

            coreExtracted = true;
            Thing coreItem = ThingMaker.MakeThing(coreDef);
            CompPersonaIdentity identityComp = coreItem.TryGetComp<CompPersonaIdentity>();
            identityComp?.CaptureFrom(pawn);

            IntVec3 dropPos = pawn.PositionHeld.InBounds(prevMap) ? pawn.PositionHeld : prevMap.Center;
            GenPlace.TryPlaceThing(coreItem, dropPos, prevMap, ThingPlaceMode.Near);

            if (pawn.Faction == Faction.OfPlayer)
            {
                Messages.Message(
                    "PP_CoreRecoveredOnDeath".Translate(pawn.LabelShortCap, coreItem.LabelCap),
                    coreItem,
                    MessageTypeDefOf.NeutralEvent);
            }
        }

        public void EnsureMechanicalHeadAndStyle()
        {
            Pawn pawn = PawnOwner;
            if (pawn?.story == null || !PersonaUtility.TryGetTierExtension(pawn, out PersonaTierExtension chassisExt))
            {
                return;
            }

            if (!PersonaUtility.IsUniversalPersonaHead(pawn.story.headType))
            {
                HeadTypeDef cosmeticHead = PersonaUtility.PickRandomUniversalHead();
                if (cosmeticHead != null)
                {
                    pawn.story.headType = cosmeticHead;
                }
            }

            PersonaTierKind effectiveCore = PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension coreExt)
                ? coreExt.TierKind
                : chassisExt.TierKind;
            if (effectiveCore <= PersonaTierKind.Classifier)
            {
                if (PersonaDefOf.Bald != null)
                {
                    pawn.story.hairDef = PersonaDefOf.Bald;
                }
                if (pawn.style != null && PersonaDefOf.NoBeard != null)
                {
                    pawn.style.beardDef = PersonaDefOf.NoBeard;
                }
            }

            EnsureMechanicalBodyGene();
        }

        public void EnsureMechanicalBodyGene()
        {
            Pawn pawn = PawnOwner;
            if (pawn?.genes == null || pawn.story == null || !PersonaUtility.IsPersonaPawn(pawn) || !ModsConfig.BiotechActive)
            {
                return;
            }

            Gene_PersonaBodyFrame existing = pawn.genes.GetFirstGeneOfType<Gene_PersonaBodyFrame>();
            if (existing != null)
            {
                existing.ApplyBodyType();
                return;
            }

            GeneDef matchingGene = PersonaUtility.GetBodyFrameGeneFor(pawn.story.bodyType);
            if (matchingGene != null && pawn.genes.GetGene(matchingGene) == null)
            {
                pawn.genes.AddGene(matchingGene, xenogene: false);
            }
        }
    }
}
