using System.Collections.Generic;
using PeskyPersonae.Needs;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Core
{
    public static partial class PersonaUtility
    {
        public const float PersonaOverlayOpacity = 0.60f;

        public static readonly Color DefaultFallbackAccentColor = new Color(0.55f, 0.72f, 0.80f);

        public static bool TryGetIdeologyAccentColor(Pawn pawn, out Color color)
        {
            Ideo ideo = pawn?.Ideo;
            IdeoManager ideoManager = Current.Game?.World?.ideoManager;
            if (ideo != null && (ideoManager == null || !ideoManager.classicMode))
            {
                color = ideo.ApparelColor;
                return true;
            }

            color = default;
            return false;
        }

        public static bool TryGetFavoriteAccentColor(Pawn pawn, out Color color)
        {
            ColorDef favorite = pawn?.story?.favoriteColor;
            if (favorite != null)
            {
                color = favorite.color;
                return true;
            }

            color = default;
            return false;
        }

        public static Color GetDefaultPersonaAccentColor(Pawn pawn)
        {
            if (pawn?.Faction?.def != null && pawn.Faction.def.defName == "PP_PersonaCollective")
            {
                return pawn.Faction.AllegianceColor;
            }

            if (TryGetIdeologyAccentColor(pawn, out Color ideoColor))
            {
                return ideoColor;
            }

            if (TryGetFavoriteAccentColor(pawn, out Color favColor))
            {
                return favColor;
            }

            if (pawn?.Faction != null)
            {
                return pawn.Faction.AllegianceColor;
            }

            return DefaultFallbackAccentColor;
        }

        public static Color GetPersonaAccentColor(Pawn pawn)
        {
            CompPersonaFrame frame = pawn?.TryGetComp<CompPersonaFrame>();
            if (frame != null && frame.accentColor.HasValue)
            {
                return frame.accentColor.Value;
            }

            return GetDefaultPersonaAccentColor(pawn);
        }

        public static void SetPersonaAccentColor(Pawn pawn, Color? color)
        {
            CompPersonaFrame frame = pawn?.TryGetComp<CompPersonaFrame>();
            if (frame == null)
            {
                return;
            }

            frame.accentColor = color;
            if (Current.Game != null && pawn.RaceProps != null)
            {
                pawn.Drawer?.renderer?.SetAllGraphicsDirty();
                PortraitsCache.SetDirty(pawn);
            }
        }

        public static List<Color> BuildPersonaColorPalette(Pawn pawn)
        {
            var colors = new List<Color>();

            void AddUnique(Color c)
            {
                for (int i = 0; i < colors.Count; i++)
                {
                    if (colors[i].IndistinguishableFrom(c))
                    {
                        return;
                    }
                }
                colors.Add(c);
            }

            if (TryGetIdeologyAccentColor(pawn, out Color ideoColor))
            {
                AddUnique(ideoColor);
            }

            if (TryGetFavoriteAccentColor(pawn, out Color favColor))
            {
                AddUnique(favColor);
            }

            if (pawn?.Faction != null)
            {
                AddUnique(pawn.Faction.AllegianceColor);
            }

            List<ColorDef> defs = DefDatabase<ColorDef>.AllDefsListForReading;
            if (defs != null)
            {
                for (int i = 0; i < defs.Count; i++)
                {
                    ColorDef def = defs[i];
                    if (def == null)
                    {
                        continue;
                    }

                    if (def.colorType == ColorType.Ideo
                        || def.colorType == ColorType.Misc
                        || def.colorType == ColorType.Structure
                        || def.displayInStylingStationUI)
                    {
                        AddUnique(def.color);
                    }
                }
            }

            if (colors.Count == 0)
            {
                colors.Add(DefaultFallbackAccentColor);
            }

            colors.SortByColor(c => c);
            return colors;
        }
    }
}
