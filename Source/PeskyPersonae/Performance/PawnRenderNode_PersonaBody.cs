using System.Collections.Generic;
using PeskyPersonae.Core;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Performance
{
    public class PawnRenderNode_PersonaBody : PawnRenderNode_Body
    {
        public const string TieredBodyTextureRoot = "Things/Pawn/Humanlike/Bodies";
        public const string BodyTextureRoot = "Things/Pawn/Personae/Body";

        private static readonly Dictionary<(int tier, string bodyName), string> ResolvedTexPathCache =
            new Dictionary<(int tier, string bodyName), string>();

        public PawnRenderNode_PersonaBody(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree)
            : base(pawn, props, tree)
        {
        }

        public static string BuildTieredMechBodyTexPath(int tier, string bodyTypeDefName)
        {
            int clampedTier = tier < 1 ? 1 : (tier > 4 ? 4 : tier);
            string bodyName = string.IsNullOrEmpty(bodyTypeDefName) ? "Male" : bodyTypeDefName;
            return $"{TieredBodyTextureRoot}/Tier{clampedTier}/MechBody{clampedTier}_{bodyName}";
        }

        public static string BuildLegacyTieredBodyTexPath(int tier, string bodyTypeDefName)
        {
            int clampedTier = tier < 1 ? 1 : (tier > 4 ? 4 : tier);
            string bodyName = string.IsNullOrEmpty(bodyTypeDefName) ? "Male" : bodyTypeDefName;
            return $"{BodyTextureRoot}/MechBody{clampedTier}_{bodyName}";
        }

        public static string BuildMechBodyTexPath(string bodyTypeDefName)
        {
            string bodyName = string.IsNullOrEmpty(bodyTypeDefName) ? "Male" : bodyTypeDefName;
            return $"{BodyTextureRoot}/MechBody_{bodyName}";
        }

        public static string BuildNakedBodyTexPath(string bodyTypeDefName)
        {
            string bodyName = string.IsNullOrEmpty(bodyTypeDefName) ? "Male" : bodyTypeDefName;
            return $"{BodyTextureRoot}/Naked_{bodyName}";
        }

        public override Color ColorFor(Pawn pawn)
        {
            if (PersonaUtility.HasPersonaVisualIdentity(pawn))
            {
                return pawn?.story?.skinColorOverride ?? Color.white;
            }

            return base.ColorFor(pawn);
        }

        public override Graphic GraphicFor(Pawn pawn)
        {
            if (pawn?.story?.bodyType == null)
            {
                return base.GraphicFor(pawn);
            }

            int tier = PersonaUtility.TryGetVisualFrameTier(pawn, out int resolvedTier)
                ? resolvedTier
                : 0;

            Graphic resolved = ResolvePersonaBodyGraphic(pawn, tier, ShaderFor(pawn), ColorFor(pawn));
            return resolved ?? base.GraphicFor(pawn);
        }

        public static Shader ResolvePersonaOverlayShader(Shader fallback)
        {
            return ShaderDatabase.CutoutWithOverlay ?? fallback ?? ShaderDatabase.Cutout;
        }

        public static Graphic ResolvePersonaBodyGraphic(Pawn pawn, int tier, Shader shader, Color color)
        {
            if (pawn?.story?.bodyType == null)
            {
                return null;
            }

            string texPath = FindExistingBodyTexPath(tier, pawn.story.bodyType.defName);
            if (texPath == null)
            {
                return null;
            }

            return GraphicDatabase.Get<Graphic_Multi>(
                texPath,
                ResolvePersonaOverlayShader(shader),
                Vector2.one,
                color);
        }

        private static string FindExistingBodyTexPath(int tier, string bodyName)
        {
            string keyName = bodyName ?? string.Empty;
            var cacheKey = (tier, keyName);
            if (ResolvedTexPathCache.TryGetValue(cacheKey, out string cached))
            {
                return cached;
            }

            string resolved = ResolveBodyTexPathUncached(tier, bodyName);
            if (resolved != null)
            {
                ResolvedTexPathCache[cacheKey] = resolved;
            }

            return resolved;
        }

        private static string ResolveBodyTexPathUncached(int tier, string bodyName)
        {
            if (tier >= 1 && tier <= 4)
            {
                string tieredPath = BuildTieredMechBodyTexPath(tier, bodyName);
                if (ContentFinder<Texture2D>.Get(tieredPath + "_south", reportFailure: false) != null)
                {
                    return tieredPath;
                }

                string tieredMaleFallback = BuildTieredMechBodyTexPath(tier, "Male");
                if (tieredMaleFallback != tieredPath
                    && ContentFinder<Texture2D>.Get(tieredMaleFallback + "_south", reportFailure: false) != null)
                {
                    return tieredMaleFallback;
                }

                string legacyTieredPath = BuildLegacyTieredBodyTexPath(tier, bodyName);
                if (ContentFinder<Texture2D>.Get(legacyTieredPath + "_south", reportFailure: false) != null)
                {
                    return legacyTieredPath;
                }
            }

            string mechPath = BuildMechBodyTexPath(bodyName);
            if (ContentFinder<Texture2D>.Get(mechPath + "_south", reportFailure: false) != null)
            {
                return mechPath;
            }

            string nakedPath = BuildNakedBodyTexPath(bodyName);
            if (ContentFinder<Texture2D>.Get(nakedPath + "_south", reportFailure: false) != null)
            {
                return nakedPath;
            }

            return null;
        }
    }

    public class PawnRenderNode_PersonaHead : PawnRenderNode_Head
    {
        public PawnRenderNode_PersonaHead(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree)
            : base(pawn, props, tree)
        {
        }

        public override Color ColorFor(Pawn pawn)
        {
            if (PersonaUtility.HasPersonaVisualIdentity(pawn))
            {
                return pawn?.story?.skinColorOverride ?? Color.white;
            }

            return base.ColorFor(pawn);
        }

        public static Graphic ResolvePersonaHeadGraphic(HeadTypeDef headType, Shader shader, Color color)
        {
            if (headType == null || string.IsNullOrEmpty(headType.graphicPath))
            {
                return null;
            }

            return GraphicDatabase.Get<Graphic_Multi>(
                headType.graphicPath,
                PawnRenderNode_PersonaBody.ResolvePersonaOverlayShader(shader),
                Vector2.one,
                color);
        }

        public override Graphic GraphicFor(Pawn pawn)
        {
            if (pawn?.story != null
                && PersonaUtility.TryGetVisualFrameTier(pawn, out _)
                && !PersonaUtility.IsUniversalPersonaHead(pawn.story.headType))
            {
                HeadTypeDef cosmeticHead = PersonaUtility.PickRandomUniversalHead();
                if (cosmeticHead != null)
                {
                    pawn.story.headType = cosmeticHead;
                }
            }

            if (pawn?.story != null && PersonaUtility.IsUniversalPersonaHead(pawn.story.headType))
            {
                Graphic mechanicalHead = ResolvePersonaHeadGraphic(pawn.story.headType, ShaderFor(pawn), ColorFor(pawn));
                if (mechanicalHead != null)
                {
                    return mechanicalHead;
                }
            }

            return base.GraphicFor(pawn);
        }
    }
}
