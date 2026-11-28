using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Core
{
    public class Dialog_PersonaColor : Window
    {
        private readonly List<Pawn> targets;
        private readonly Pawn primaryPawn;
        private readonly List<Color> colors;
        private Color selectedColor;
        private bool resetToDefault;
        private Vector2 scrollPosition;

        public override Vector2 InitialSize => new Vector2(540f, 380f);

        public Dialog_PersonaColor(List<Pawn> targets)
        {
            this.targets = targets ?? new List<Pawn>();
            primaryPawn = this.targets.Count > 0 ? this.targets[0] : null;
            selectedColor = PersonaUtility.GetPersonaAccentColor(primaryPawn);
            colors = PersonaUtility.BuildPersonaColorPalette(primaryPawn);
            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 35f), "PP_ChooseFrameColor".Translate());
            Text.Font = GameFont.Small;

            float topY = inRect.y + 45f;
            Rect previewRect = new Rect(inRect.x, topY, 92f, 92f).ContractedBy(2f);
            Widgets.ColorSelectorIcon(previewRect, null, selectedColor, drawColor: true);

            float presetY = topY + 100f;
            float presetW = 92f;
            float presetH = 28f;

            if (PersonaUtility.TryGetIdeologyAccentColor(primaryPawn, out Color ideoColor))
            {
                if (Widgets.ButtonText(new Rect(inRect.x, presetY, presetW, presetH), "PP_UseIdeologyColor".Translate()))
                {
                    selectedColor = ideoColor;
                    resetToDefault = false;
                }
                presetY += presetH + 6f;
            }

            if (PersonaUtility.TryGetFavoriteAccentColor(primaryPawn, out Color favColor))
            {
                if (Widgets.ButtonText(new Rect(inRect.x, presetY, presetW, presetH), "PP_UseFavoriteColor".Translate()))
                {
                    selectedColor = favColor;
                    resetToDefault = false;
                }
                presetY += presetH + 6f;
            }

            if (Widgets.ButtonText(new Rect(inRect.x, presetY, presetW, presetH), "PP_ResetFrameColor".Translate()))
            {
                selectedColor = PersonaUtility.GetDefaultPersonaAccentColor(primaryPawn);
                resetToDefault = true;
            }

            Rect listRect = new Rect(
                inRect.x + 108f,
                topY,
                inRect.width - 108f,
                inRect.height - 45f - CloseButSize.y - 12f);

            int perRow = Mathf.Max(1, Mathf.FloorToInt((listRect.width - 16f) / 24f));
            int rows = Mathf.CeilToInt((float)colors.Count / perRow);
            Rect viewRect = new Rect(0f, 0f, listRect.width - 16f, Mathf.Max(listRect.height, rows * 24f + 8f));

            Widgets.BeginScrollView(listRect, ref scrollPosition, viewRect);
            Color before = selectedColor;
            float selectorHeight = 0f;
            Widgets.ColorSelector(new Rect(0f, 0f, viewRect.width, viewRect.height), ref selectedColor, colors, out selectorHeight);
            if (!selectedColor.IndistinguishableFrom(before))
            {
                resetToDefault = false;
            }
            Widgets.EndScrollView();

            Rect closeRect = new Rect(inRect.x, inRect.yMax - CloseButSize.y, CloseButSize.x, CloseButSize.y);
            if (Widgets.ButtonText(closeRect, "CloseButton".Translate()))
            {
                Close();
            }

            Rect okRect = new Rect(inRect.xMax - CloseButSize.x, inRect.yMax - CloseButSize.y, CloseButSize.x, CloseButSize.y);
            if (Widgets.ButtonText(okRect, "OK".Translate()))
            {
                Color? applied = resetToDefault ? (Color?)null : selectedColor;
                for (int i = 0; i < targets.Count; i++)
                {
                    PersonaUtility.SetPersonaAccentColor(targets[i], applied);
                }
                Close();
            }
        }
    }
}
