using System.Collections.Generic;
using PeskyPersonae.Needs;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace PeskyPersonae.Core
{
    public class CompProperties_PersonaRefitStation : CompProperties
    {
        public int refitDurationTicks = 180;

        public CompProperties_PersonaRefitStation()
        {
            compClass = typeof(CompPersonaRefitStation);
        }
    }

    public class CompPersonaRefitStation : ThingComp
    {
        public bool IsPoweredAndUsable(out string reason)
        {
            CompPowerTrader power = parent.TryGetComp<CompPowerTrader>();
            if (power != null && !power.PowerOn)
            {
                reason = "NoPower".Translate();
                return false;
            }

            CompFlickable flick = parent.TryGetComp<CompFlickable>();
            if (flick != null && !flick.SwitchIsOn)
            {
                reason = "CommandTogglePowerLabel".Translate();
                return false;
            }

            reason = null;
            return true;
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            if (selPawn == null
                || selPawn.Dead
                || selPawn.Downed
                || selPawn.Faction != Faction.OfPlayer
                || !PersonaUtility.IsPersonaPawn(selPawn)
                || PersonaDefOf.PP_RefitAtAssemblyBay == null)
            {
                yield break;
            }

            if (!IsPoweredAndUsable(out string reason))
            {
                yield return new FloatMenuOption("PP_RefitFloatMenuDisabled".Translate(reason), null);
                yield break;
            }

            if (!selPawn.CanReach(parent, PathEndMode.InteractionCell, Danger.Deadly))
            {
                yield return new FloatMenuOption("PP_RefitFloatMenuDisabled".Translate("NoPath".Translate()), null);
                yield break;
            }

            if (!selPawn.CanReserve(parent))
            {
                yield return new FloatMenuOption("PP_RefitFloatMenuDisabled".Translate("Reserved".Translate()), null);
                yield break;
            }

            yield return new FloatMenuOption(
                "PP_RefitFloatMenu".Translate(),
                () => Find.WindowStack?.Add(new Dialog_PersonaRefit(selPawn, parent)));
        }
    }

    public class Dialog_PersonaRefit : Window
    {
        private readonly Pawn pawn;
        private readonly Thing assemblyBay;
        private readonly List<HeadTypeDef> heads = new List<HeadTypeDef>();
        private readonly List<BodyTypeDef> bodies = new List<BodyTypeDef>();
        private HeadTypeDef selectedHead;
        private BodyTypeDef selectedBody;
        private Vector2 headScrollPos;

        public override Vector2 InitialSize => new Vector2(620f, 520f);

        public Dialog_PersonaRefit(Pawn pawn, Thing assemblyBay)
        {
            this.pawn = pawn;
            this.assemblyBay = assemblyBay;
            selectedHead = pawn?.story?.headType;
            selectedBody = pawn?.story?.bodyType;

            HeadTypeDef[] allHeads = PersonaUtility.GetUniversalHeadTypes();
            for (int i = 0; i < allHeads.Length; i++)
            {
                if (allHeads[i] != null)
                {
                    heads.Add(allHeads[i]);
                }
            }

            BodyTypeDef[] allBodies = PersonaUtility.GetRefitBodyTypes();
            for (int i = 0; i < allBodies.Length; i++)
            {
                if (allBodies[i] != null)
                {
                    bodies.Add(allBodies[i]);
                }
            }

            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 34f), "PP_RefitDialogTitle".Translate(pawn?.LabelShortCap ?? string.Empty));
            Text.Font = GameFont.Small;

            float y = inRect.y + 40f;
            Widgets.Label(new Rect(inRect.x, y, inRect.width, 24f), "PP_RefitHeadSection".Translate());
            y += 26f;

            float headAreaH = 228f;
            Rect headOutRect = new Rect(inRect.x, y, inRect.width, headAreaH);
            const int headCols = 5;
            const float pad = 6f;
            float tileW = (headOutRect.width - 16f - pad * (headCols - 1)) / headCols;
            float tileH = 104f;
            int headRows = Mathf.CeilToInt((float)heads.Count / headCols);
            Rect headViewRect = new Rect(0f, 0f, headOutRect.width - 16f, Mathf.Max(headAreaH, headRows * (tileH + pad)));

            Widgets.BeginScrollView(headOutRect, ref headScrollPos, headViewRect);
            for (int i = 0; i < heads.Count; i++)
            {
                HeadTypeDef head = heads[i];
                int col = i % headCols;
                int row = i / headCols;
                Rect tile = new Rect(col * (tileW + pad), row * (tileH + pad), tileW, tileH);
                bool isSelected = head == selectedHead;
                DrawChoiceTile(
                    tile,
                    GetHeadPreviewTexture(head),
                    head.LabelCap,
                    isSelected,
                    () => selectedHead = head);
            }
            Widgets.EndScrollView();

            y += headAreaH + 12f;
            Widgets.Label(new Rect(inRect.x, y, inRect.width, 24f), "PP_RefitBodySection".Translate());
            y += 26f;

            float bodyTileW = (inRect.width - pad * (Mathf.Max(1, bodies.Count) - 1)) / Mathf.Max(1, bodies.Count);
            float bodyTileH = 104f;
            for (int i = 0; i < bodies.Count; i++)
            {
                BodyTypeDef body = bodies[i];
                Rect tile = new Rect(inRect.x + i * (bodyTileW + pad), y, bodyTileW, bodyTileH);
                bool isSelected = body == selectedBody;
                DrawChoiceTile(
                    tile,
                    GetBodyPreviewTexture(body),
                    PersonaUtility.GetBodyFormLabel(body),
                    isSelected,
                    () => selectedBody = body);
            }

            Rect cancelRect = new Rect(inRect.x, inRect.yMax - CloseButSize.y, CloseButSize.x, CloseButSize.y);
            if (Widgets.ButtonText(cancelRect, "Cancel".Translate()))
            {
                Close();
            }

            Rect confirmRect = new Rect(inRect.xMax - CloseButSize.x, inRect.yMax - CloseButSize.y, CloseButSize.x, CloseButSize.y);
            if (Widgets.ButtonText(confirmRect, "Confirm".Translate()))
            {
                QueueRefitJob();
                Close();
            }
        }

        private void QueueRefitJob()
        {
            if (pawn == null || assemblyBay == null || !assemblyBay.Spawned || PersonaDefOf.PP_RefitAtAssemblyBay == null)
            {
                return;
            }

            bool changed = selectedHead != pawn.story?.headType || selectedBody != pawn.story?.bodyType;
            if (!changed)
            {
                return;
            }

            CompPersonaFrame comp = pawn.TryGetComp<CompPersonaFrame>();
            if (comp != null)
            {
                comp.pendingRefitHead = selectedHead;
                comp.pendingRefitBody = selectedBody;
            }

            Job job = JobMaker.MakeJob(PersonaDefOf.PP_RefitAtAssemblyBay, assemblyBay);
            pawn.jobs?.TryTakeOrderedJob(job, JobTag.Misc);
        }

        private static void DrawChoiceTile(Rect rect, Texture2D tex, string label, bool selected, System.Action onClick)
        {
            Widgets.DrawMenuSection(rect);
            if (selected)
            {
                Widgets.DrawBoxSolid(rect, new Color(0.25f, 0.55f, 0.72f, 0.28f));
                GUI.color = new Color(0.45f, 0.85f, 1f, 1f);
                Widgets.DrawBox(rect, 2);
                GUI.color = Color.white;
            }
            else if (Mouse.IsOver(rect))
            {
                Widgets.DrawHighlight(rect);
            }

            if (tex != null)
            {
                Rect iconRect = new Rect(rect.x + 8f, rect.y + 6f, rect.width - 16f, rect.height - 30f);
                GUI.DrawTexture(iconRect, tex, ScaleMode.ScaleToFit);
            }

            Text.Anchor = TextAnchor.LowerCenter;
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(rect.x + 2f, rect.yMax - 22f, rect.width - 4f, 20f), label);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;

            if (Widgets.ButtonInvisible(rect))
            {
                onClick?.Invoke();
            }
        }

        private static Texture2D GetHeadPreviewTexture(HeadTypeDef head)
        {
            if (head == null || string.IsNullOrEmpty(head.graphicPath))
            {
                return BaseContent.WhiteTex;
            }

            return ContentFinder<Texture2D>.Get(head.graphicPath + "_south", reportFailure: false)
                ?? ContentFinder<Texture2D>.Get(head.graphicPath, reportFailure: false)
                ?? BaseContent.WhiteTex;
        }

        private static Texture2D GetBodyPreviewTexture(BodyTypeDef body)
        {
            GeneDef gene = PersonaUtility.GetBodyFrameGeneFor(body);
            if (gene != null && !string.IsNullOrEmpty(gene.iconPath))
            {
                Texture2D icon = ContentFinder<Texture2D>.Get(gene.iconPath, reportFailure: false);
                if (icon != null)
                {
                    return icon;
                }
            }

            return BaseContent.WhiteTex;
        }
    }

    public class JobDriver_RefitPersonaFrame : JobDriver
    {
        private const TargetIndex BayInd = TargetIndex.A;
        private const int DefaultRefitDurationTicks = 180;

        private int ResolveRefitDurationTicks()
        {
            Thing bay = job?.GetTarget(BayInd).Thing;
            CompProperties_PersonaRefitStation props = bay?.def?.GetCompProperties<CompProperties_PersonaRefitStation>();
            return props != null && props.refitDurationTicks > 0 ? props.refitDurationTicks : DefaultRefitDurationTicks;
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.GetTarget(BayInd), job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(BayInd);
            this.FailOn(() =>
            {
                Thing bay = job.GetTarget(BayInd).Thing;
                CompPowerTrader power = bay?.TryGetComp<CompPowerTrader>();
                return power != null && !power.PowerOn;
            });

            yield return Toils_Goto.GotoThing(BayInd, PathEndMode.InteractionCell);

            Toil refit = Toils_General.Wait(ResolveRefitDurationTicks(), BayInd)
                .FailOnCannotTouch(BayInd, PathEndMode.InteractionCell)
                .WithProgressBarToilDelay(BayInd)
                .WithEffect(EffecterDefOf.MechRepairing, BayInd);
            yield return refit;

            Toil apply = ToilMaker.MakeToil("ApplyPersonaRefit");
            apply.initAction = () =>
            {
                CompPersonaFrame comp = pawn.TryGetComp<CompPersonaFrame>();
                if (comp == null)
                {
                    return;
                }

                PersonaUtility.ApplyPersonaAppearanceRefit(pawn, comp.pendingRefitHead, comp.pendingRefitBody);
                comp.pendingRefitHead = null;
                comp.pendingRefitBody = null;

                if (pawn.Spawned && SoundDefOf.MechChargerStart != null)
                {
                    SoundDefOf.MechChargerStart.PlayOneShot(pawn);
                }
            };
            apply.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return apply;
        }
    }
}
