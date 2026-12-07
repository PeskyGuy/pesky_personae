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

        public static Gizmo TryMakeUplinkGizmo(Building building, bool isPowered, string localContribution = null)
        {
            if (building == null || building.Faction != Faction.OfPlayer || !building.Spawned || building.Map == null)
            {
                return null;
            }

            return new Gizmo_ArchiviumUplink(building, isPowered, localContribution);
        }

        public static IEnumerable<Gizmo> GetHubSharedGizmos(Building hub, bool isCore, bool isPowered)
        {
            if (hub == null || hub.Faction != Faction.OfPlayer || !hub.Spawned || hub.Map == null)
            {
                yield break;
            }

            int relays = hub is Building_ArchiviumCore c
                ? c.CountPoweredLinkedRelays()
                : (hub is Building_ProtoArchivium p ? p.CountPoweredLinkedRelays() : 0);
            int boosters = (isPowered && hub.Map != null)
                ? Mathf.Min(GameComponent_Archivium.CountPoweredUplinkBoostersOnMap(hub.Map, hub.Faction), ArchiviumMath.GetConfig().maxUplinkBoosters)
                : 0;
            int localCap = ArchiviumMath.ComputeHubNodeCapacity(
                hasArchiviumCore: isCore && isPowered,
                hasProtoArchivium: !isCore && isPowered,
                hasScriptorium: false,
                poweredLinkedRelays: relays,
                poweredBoosters: boosters);
            string contrib = isPowered
                ? $"+{localCap} ({relays} spires, {boosters} boosters)"
                : "0 (" + "PP_ArchiviumCoreOffline".Translate() + ")";
            yield return new Gizmo_ArchiviumUplink(hub, isPowered, contrib);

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
                icon = LoadGizmoIcon("ArchiviumDirective", "UI/Commands/Link", "UI/Icons/Study"),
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
                icon = LoadGizmoIcon("CounterEmpPulse", "UI/Commands/ReleaseAnimals", "UI/Commands/Halt"),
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
                    icon = LoadGizmoIcon("BarrierSurge", "UI/Icons/Gizmos/AegisBarrierSurge", "UI/Commands/Draft"),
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
                icon = LoadGizmoIcon("AssimilateTelemetry", "UI/Icons/Study"),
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

        private static Texture2D LoadGizmoIcon(string customName, params string[] fallbacks)
        {
            Texture2D tex = ContentFinder<Texture2D>.Get($"UI/Icons/Gizmos/{customName}", reportFailure: false)
                ?? ContentFinder<Texture2D>.Get($"UI/Icons/Gizmos/{customName}/{customName}", reportFailure: false);
            if (tex != null)
            {
                return tex;
            }

            if (fallbacks != null)
            {
                for (int i = 0; i < fallbacks.Length; i++)
                {
                    tex = ContentFinder<Texture2D>.Get(fallbacks[i], reportFailure: false);
                    if (tex != null)
                    {
                        return tex;
                    }
                }
            }

            return BaseContent.WhiteTex;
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

    [StaticConstructorOnStartup]
    internal static class ArchiviumUplinkGizmoTextures
    {
        private static Color cachedColor = new Color(-1f, -1f, -1f);
        private static Texture2D crimsonBarTex;
        private static Texture2D offlineBarTex;
        private static Texture2D emptyBarTex;

        public static Texture2D GetBarTex(bool isPowered)
        {
            Color cfgColor = ArchiviumMath.GetConfig().uplinkBarColor;
            if (crimsonBarTex == null || offlineBarTex == null || cfgColor != cachedColor)
            {
                cachedColor = cfgColor;
                crimsonBarTex = SolidColorMaterials.NewSolidColorTexture(cfgColor);
                offlineBarTex = SolidColorMaterials.NewSolidColorTexture(
                    new Color(cfgColor.r * 0.45f, cfgColor.g * 0.45f, cfgColor.b * 0.45f, 1f));
            }

            return isPowered ? crimsonBarTex : offlineBarTex;
        }

        public static Texture2D EmptyBarTex =>
            emptyBarTex ??= SolidColorMaterials.NewSolidColorTexture(new Color(0.10f, 0.09f, 0.09f, 1f));
    }

    public class Gizmo_ArchiviumUplink : Gizmo
    {
        private readonly Building building;
        private readonly bool isPowered;
        private readonly string localContribution;

        public Gizmo_ArchiviumUplink(Building building, bool isPowered, string localContribution = null)
        {
            this.building = building;
            this.isPowered = isPowered;
            this.localContribution = localContribution;
            Order = -98f;
        }

        public override bool GroupsWith(Gizmo other) => other is Gizmo_ArchiviumUplink;

        public override float GetWidth(float maxWidth) => 152f;

        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            Rect overRect = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), 75f);
            Widgets.DrawWindowBackground(overRect);

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            bool prevWordWrap = Text.WordWrap;
            Color prevColor = GUI.color;
            try
            {
                GameComponent_Archivium arch = GameComponent_Archivium.Current;
                int used = arch != null ? arch.UsedNodeCapacity : 0;
                int total = arch != null ? arch.TotalNodeCapacity : 0;
                float fillPct = ArchiviumMath.ComputeUplinkBarFill(used, total);

                Rect inner = overRect.ContractedBy(6f);
                Rect headerRect = new Rect(inner.x, inner.y, inner.width, 26f);

                Text.Font = GameFont.Small;
                Text.WordWrap = false;

                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(headerRect, "PP_UplinkGizmoTitle".Translate());

                Text.Anchor = TextAnchor.MiddleRight;
                if (!isPowered || total <= 0)
                {
                    GUI.color = new Color(0.72f, 0.70f, 0.70f);
                }
                Widgets.Label(headerRect, $"{used} / {total}");
                GUI.color = prevColor;

                Rect barRect = new Rect(inner.x, inner.yMax - 26f, inner.width, 22f);
                Widgets.FillableBar(
                    barRect,
                    fillPct,
                    ArchiviumUplinkGizmoTextures.GetBarTex(isPowered),
                    ArchiviumUplinkGizmoTextures.EmptyBarTex,
                    doBorder: true);

                if (!isPowered)
                {
                    Text.Font = GameFont.Tiny;
                    Text.Anchor = TextAnchor.MiddleCenter;
                    GUI.color = new Color(0.85f, 0.82f, 0.82f);
                    Widgets.Label(barRect, "NoPower".Translate().CapitalizeFirst());
                    GUI.color = prevColor;
                }

                if (Mouse.IsOver(overRect))
                {
                    Widgets.DrawHighlight(overRect);
                    string sourceExtra = !string.IsNullOrEmpty(localContribution)
                        ? "\n" + "PP_UplinkGizmoSourceLine".Translate(localContribution)
                        : string.Empty;
                    TooltipHandler.TipRegion(
                        overRect,
                        "PP_UplinkGizmoTip".Translate(used, total, sourceExtra).ToString());
                }

                return new GizmoResult(GizmoState.Clear);
            }
            finally
            {
                GUI.color = prevColor;
                Text.Font = prevFont;
                Text.Anchor = prevAnchor;
                Text.WordWrap = prevWordWrap;
            }
        }
    }
}
