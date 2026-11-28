using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Core
{
    public class PersonaGeneStyleExtension : DefModExtension
    {
        public const string DefaultBackgroundPath = "UI/Icons/Genes/GeneBackground_Personae";

        public string backgroundPath = DefaultBackgroundPath;
        public Color? backgroundColor;
        public string customIconPath;
        public string overlayIconPath;
        public string tierBadge;
        public Color? tierBadgeColor;
        public float iconScale = 0.80f;

        private bool backgroundResolved;
        private Texture2D cachedBackground;

        private bool overlayResolved;
        private Texture2D cachedOverlay;

        public Texture2D ResolveBackgroundTexture()
        {
            if (backgroundResolved)
            {
                return cachedBackground;
            }

            backgroundResolved = true;
            if (!string.IsNullOrEmpty(backgroundPath))
            {
                cachedBackground = ContentFinder<Texture2D>.Get(backgroundPath, reportFailure: false);
            }

            return cachedBackground;
        }

        public Texture2D ResolveOverlayTexture()
        {
            if (overlayResolved)
            {
                return cachedOverlay;
            }

            overlayResolved = true;
            if (!string.IsNullOrEmpty(overlayIconPath))
            {
                cachedOverlay = ContentFinder<Texture2D>.Get(overlayIconPath, reportFailure: false);
            }

            return cachedOverlay;
        }

        public float ResolveIconScale()
        {
            return iconScale > 0.1f && iconScale <= 1.2f ? iconScale : 0.9f;
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
            {
                yield return err;
            }

            if (string.IsNullOrWhiteSpace(backgroundPath)
                && string.IsNullOrWhiteSpace(overlayIconPath)
                && string.IsNullOrWhiteSpace(tierBadge)
                && string.IsNullOrWhiteSpace(customIconPath))
            {
                yield return "PersonaGeneStyleExtension specifies no backgroundPath, customIconPath, overlayIconPath, or tierBadge.";
            }

            if (iconScale <= 0f || iconScale > 1.2f)
            {
                yield return $"PersonaGeneStyleExtension iconScale ({iconScale}) must be between 0 and 1.2.";
            }
        }
    }

    public class PersonaBodyGeneExtension : DefModExtension
    {
        public BodyTypeDef bodyTypeDef;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
            {
                yield return err;
            }

            if (bodyTypeDef == null)
            {
                yield return "PersonaBodyGeneExtension requires a valid bodyTypeDef.";
            }
        }
    }

    public class Gene_PersonaBodyFrame : Gene
    {
        public override void PostAdd()
        {
            base.PostAdd();
            ApplyBodyType();
        }

        public void ApplyBodyType()
        {
            BodyTypeDef targetBody = def?.GetModExtension<PersonaBodyGeneExtension>()?.bodyTypeDef;
            if (targetBody == null || pawn?.story == null)
            {
                return;
            }

            if (pawn.story.bodyType != targetBody)
            {
                pawn.story.bodyType = targetBody;
                if (pawn.Spawned)
                {
                    pawn.Drawer?.renderer?.SetAllGraphicsDirty();
                }
            }
        }
    }
}
