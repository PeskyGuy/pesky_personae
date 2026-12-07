using System.Collections.Generic;
using PeskyPersonae.Needs;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Production
{
    [StaticConstructorOnStartup]
    internal static class TelemetryGizmoTextures
    {
        private static Texture2D fullBarTex;
        private static Texture2D readyBarTex;
        private static Texture2D emptyBarTex;

        public static Texture2D FullBarTex =>
            fullBarTex ??= SolidColorMaterials.NewSolidColorTexture(new Color(0.24f, 0.52f, 0.68f));

        public static Texture2D ReadyBarTex =>
            readyBarTex ??= SolidColorMaterials.NewSolidColorTexture(new Color(0.28f, 0.62f, 0.36f));

        public static Texture2D EmptyBarTex =>
            emptyBarTex ??= SolidColorMaterials.NewSolidColorTexture(new Color(0.08f, 0.10f, 0.12f));
    }

    public class Gizmo_PersonaTelemetryProgress : Gizmo
    {
        private readonly CompPersonaFrame frameComp;
        private readonly int coreTier;
        private readonly ThingDef telemetryDef;

        public Gizmo_PersonaTelemetryProgress(CompPersonaFrame frameComp, int coreTier, ThingDef telemetryDef)
        {
            this.frameComp = frameComp;
            this.coreTier = coreTier;
            this.telemetryDef = telemetryDef;
            Order = -95f;
        }

        public override float GetWidth(float maxWidth) => 170f;

        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            Rect overRect = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), 75f);
            Widgets.DrawWindowBackground(overRect);

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            bool prevWordWrap = Text.WordWrap;
            try
            {
                Rect inner = overRect.ContractedBy(6f);
                Pawn pawn = frameComp?.PawnOwner;
                float progress = Mathf.Clamp01(frameComp?.fieldTelemetryProgress ?? 0f);
                bool ready = progress >= 1f;

                bool inStandby = frameComp != null && (frameComp.isInStandby || frameComp.manualStandby);
                bool isDormant = frameComp != null && frameComp.isPowerDormant;
                int nowTick = Current.Game != null && Find.TickManager != null ? Find.TickManager.TicksGame : 0;
                bool activelyEngaged = pawn == null
                    || !pawn.Drafted
                    || Current.Game == null
                    || PersonaTelemetryUtility.IsActivelyEngagedInCombat(pawn, frameComp?.lastCombatActivityTick ?? 0, nowTick);
                float baseWeight = pawn != null
                    ? PersonaTelemetryUtility.ComputeActivityWeight(pawn.CurJobDef, pawn.Drafted, inStandby, isDormant, activelyEngaged)
                    : 0f;
                float weight = baseWeight * PersonaTelemetryUtility.GetPawnTelemetryMultiplier(pawn);

                Rect headerRect = new Rect(inner.x, inner.y, inner.width, 28f);
                Texture2D icon = (telemetryDef?.uiIcon != null && telemetryDef.uiIcon != BaseContent.BadTex)
                    ? telemetryDef.uiIcon
                    : (ContentFinder<Texture2D>.Get("UI/Icons/Study", reportFailure: false) ?? BaseContent.WhiteTex);
                Rect iconRect = new Rect(headerRect.x, headerRect.y + 2f, 22f, 22f);
                GUI.DrawTexture(iconRect, icon);

                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleLeft;
                Text.WordWrap = false;
                Rect titleRect = new Rect(iconRect.xMax + 5f, headerRect.y, headerRect.width - 27f, headerRect.height);
                string title = telemetryDef != null ? telemetryDef.LabelCap.ToString() : "Telemetry";
                Widgets.Label(titleRect, title.Truncate(titleRect.width));

                Rect barRect = new Rect(inner.x, inner.yMax - 28f, inner.width, 24f);
                Widgets.FillableBar(
                    barRect,
                    progress,
                    ready ? TelemetryGizmoTextures.ReadyBarTex : TelemetryGizmoTextures.FullBarTex,
                    TelemetryGizmoTextures.EmptyBarTex,
                    doBorder: true);

                string stateShort;
                if (ready)
                {
                    stateShort = "PP_TelemetryStateReady".Translate();
                }
                else if (weight >= PersonaTelemetryUtility.DraftedActivityWeight)
                {
                    stateShort = "PP_TelemetryStateCombat".Translate();
                }
                else if (weight > 0f)
                {
                    stateShort = "PP_TelemetryStateLogging".Translate();
                }
                else
                {
                    stateShort = "PP_TelemetryStatePaused".Translate();
                }

                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(barRect, $"{progress.ToStringPercent()} ({stateShort})");

                if (Mouse.IsOver(overRect))
                {
                    Widgets.DrawHighlight(overRect);
                    float remDays = PersonaTelemetryUtility.ComputeRemainingActiveWorkDays(coreTier, progress, weight, pawn);
                    string remText = ready
                        ? "0h"
                        : Mathf.CeilToInt(remDays * PersonaTelemetryUtility.TicksPerDay).ToStringTicksToPeriod(allowSeconds: false, shortForm: true);
                    string rateText = weight > 0f ? $"{weight:0.#}x" : "0x (" + "PP_TelemetryStatePaused".Translate() + ")";

                    List<ResearchProjectDef> deps = PersonaTelemetryUtility.GetDependentProjectsForTier(coreTier);
                    string depsSummary = PersonaTelemetryUtility.FormatDependentProjectsList(deps);
                    string unlocksBlock = !string.IsNullOrEmpty(depsSummary)
                        ? "\n" + "PP_TelemetryUnlocksLine".Translate(depsSummary)
                        : string.Empty;
                    string clickHint = ready && telemetryDef != null
                        ? "PP_TelemetryGizmoReadyClick".Translate(telemetryDef.label).ToString()
                        : string.Empty;

                    TooltipHandler.TipRegion(
                        overRect,
                        "PP_TelemetryGizmoTip".Translate(title, progress.ToStringPercent(), remText, rateText, unlocksBlock + clickHint).ToString());
                }

                if (ready && Widgets.ButtonInvisible(overRect))
                {
                    frameComp?.ExportFieldTelemetry();
                    return new GizmoResult(GizmoState.Interacted, Event.current);
                }

                return new GizmoResult(GizmoState.Clear);
            }
            finally
            {
                Text.Font = prevFont;
                Text.Anchor = prevAnchor;
                Text.WordWrap = prevWordWrap;
            }
        }
    }
}
