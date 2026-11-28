using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using PeskyPersonae.Performance;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.HarmonyPatches
{
    public static class HarmonyPatches_GeneUI
    {
        [ThreadStatic]
        private static bool currentTargetIsPersona;

        private static readonly AccessTools.FieldRef<GeneDef, Texture2D> GeneCachedIcon =
            AccessTools.FieldRefAccess<GeneDef, Texture2D>("cachedIcon");

        private static readonly MethodInfo CachedTextureGetTexture =
            AccessTools.PropertyGetter(typeof(CachedTexture), nameof(CachedTexture.Texture));

        private static readonly MethodInfo GuiDrawTexture =
            AccessTools.Method(typeof(GUI), nameof(GUI.DrawTexture), new[] { typeof(Rect), typeof(Texture) });

        private static readonly MethodInfo WidgetsDefIcon =
            AccessTools.Method(typeof(Widgets), nameof(Widgets.DefIcon), new[]
            {
                typeof(Rect),
                typeof(Def),
                typeof(ThingDef),
                typeof(float),
                typeof(ThingStyleDef),
                typeof(bool),
                typeof(Color?),
                typeof(Material),
                typeof(int?),
                typeof(float)
            });

        private static readonly MethodInfo DrawGeneBackgroundHelper =
            AccessTools.Method(typeof(HarmonyPatches_GeneUI), nameof(DrawGeneBackground));

        private static readonly MethodInfo ResolveGeneIconScaleHelper =
            AccessTools.Method(typeof(HarmonyPatches_GeneUI), nameof(ResolveGeneIconScale));

        private static readonly MethodInfo DrawGeneOverlayBadgeHelper =
            AccessTools.Method(typeof(HarmonyPatches_GeneUI), nameof(DrawGeneOverlayBadge));

        private static readonly MethodInfo ResolveSectionKeyHelper =
            AccessTools.Method(typeof(HarmonyPatches_GeneUI), nameof(ResolveSectionKey));

        private static readonly Func<PawnRenderNode, Pawn, Shader> RenderNodeShaderFor =
            CreateRenderNodeShaderDelegate();

        private static Func<PawnRenderNode, Pawn, Shader> CreateRenderNodeShaderDelegate()
        {
            MethodInfo method = AccessTools.Method(typeof(PawnRenderNode), "ShaderFor", new[] { typeof(Pawn) });
            return method != null
                ? (Func<PawnRenderNode, Pawn, Shader>)Delegate.CreateDelegate(typeof(Func<PawnRenderNode, Pawn, Shader>), method)
                : null;
        }

        public static void ApplyOptionalCustomGeneIcons()
        {
            List<GeneDef> allGenes = DefDatabase<GeneDef>.AllDefsListForReading;
            if (allGenes == null)
            {
                return;
            }

            for (int i = 0; i < allGenes.Count; i++)
            {
                GeneDef gene = allGenes[i];
                PersonaGeneStyleExtension style = gene?.GetModExtension<PersonaGeneStyleExtension>();
                if (style == null || string.IsNullOrEmpty(style.customIconPath))
                {
                    continue;
                }

                Texture2D customIcon = ContentFinder<Texture2D>.Get(style.customIconPath, reportFailure: false);
                if (customIcon != null)
                {
                    gene.iconPath = style.customIconPath;
                    GeneCachedIcon(gene) = customIcon;
                }
            }
        }

        public static float ResolveGeneIconScale(GeneDef gene)
        {
            PersonaGeneStyleExtension style = gene?.GetModExtension<PersonaGeneStyleExtension>();
            return style != null ? style.ResolveIconScale() : 0.9f;
        }

        public static string ResolveSectionKey(string vanillaKey)
        {
            if (!currentTargetIsPersona)
            {
                return vanillaKey;
            }

            switch (vanillaKey)
            {
                case "Endogenes":
                    return "PP_Genes_HardwareModules";
                case "Xenogenes":
                    return "PP_Genes_InstalledUpgrades";
                case "EndogenesDesc":
                    return "PP_Genes_HardwareModulesDesc";
                case "XenogenesDesc":
                    return "PP_Genes_InstalledUpgradesDesc";
                case "NoXenogermImplanted":
                    return "PP_Genes_NoModulesInstalled";
                default:
                    return vanillaKey;
            }
        }

        public static void SetDrawingPersonaContext(bool isPersona)
        {
            currentTargetIsPersona = isPersona;
        }

        public static void DrawGeneBackground(Rect position, Texture defaultImage, GeneDef gene, bool overridden)
        {
            PersonaGeneStyleExtension style = gene?.GetModExtension<PersonaGeneStyleExtension>();
            if (style == null)
            {
                GUI.DrawTexture(position, defaultImage);
                return;
            }

            Texture2D customBg = style.ResolveBackgroundTexture();
            Texture texToDraw = customBg != null ? customBg : defaultImage;

            if (style.backgroundColor.HasValue)
            {
                Color prevColor = GUI.color;
                Color tinted = style.backgroundColor.Value;
                if (overridden)
                {
                    tinted.a *= 0.75f;
                }
                GUI.color = tinted;
                GUI.DrawTexture(position, texToDraw);
                GUI.color = prevColor;
                return;
            }

            GUI.DrawTexture(position, texToDraw);
        }

        public static void DrawGeneOverlayBadge(Rect iconRect, GeneDef gene, bool overridden)
        {
            PersonaGeneStyleExtension style = gene?.GetModExtension<PersonaGeneStyleExtension>();
            if (style == null)
            {
                return;
            }

            Texture2D overlayTex = style.ResolveOverlayTexture();
            if (overlayTex != null)
            {
                float size = iconRect.width * 0.36f;
                var badgeRect = new Rect(iconRect.xMax - size - 1f, iconRect.y + 1f, size, size);
                Color prev = GUI.color;
                Color tint = style.tierBadgeColor ?? Color.white;
                if (overridden)
                {
                    tint.a *= 0.75f;
                }
                GUI.color = tint;
                GUI.DrawTexture(badgeRect, overlayTex);
                GUI.color = prev;
                return;
            }

            if (string.IsNullOrEmpty(style.tierBadge))
            {
                return;
            }

            Color prevColor = GUI.color;
            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.UpperRight;

            var textRect = new Rect(iconRect.x, iconRect.y + 1f, iconRect.width - 3f, 18f);
            Color shadowColor = new Color(0f, 0f, 0f, overridden ? 0.55f : 0.85f);
            GUI.color = shadowColor;
            Widgets.Label(new Rect(textRect.x + 1f, textRect.y + 1f, textRect.width, textRect.height), style.tierBadge);

            Color badgeColor = style.tierBadgeColor ?? Color.white;
            if (overridden)
            {
                badgeColor.a *= 0.75f;
            }
            GUI.color = badgeColor;
            Widgets.Label(textRect, style.tierBadge);

            GUI.color = prevColor;
            Text.Font = prevFont;
            Text.Anchor = prevAnchor;
        }

        [HarmonyPatch(typeof(GeneUIUtility), "DrawGeneBasics")]
        public static class Patch_GeneUIUtility_DrawGeneBasics
        {
            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var codes = new List<CodeInstruction>(instructions);
                bool patchedBg = false;
                bool patchedScale = false;
                bool patchedOverlay = false;
                CodeInstruction iconRectLoad = null;

                for (int i = 0; i < codes.Count; i++)
                {
                    if (!patchedBg
                        && i > 0
                        && codes[i - 1].Calls(CachedTextureGetTexture)
                        && codes[i].Calls(GuiDrawTexture))
                    {
                        if (i >= 3)
                        {
                            iconRectLoad = new CodeInstruction(codes[i - 3].opcode, codes[i - 3].operand);
                        }

                        var loadGene = new CodeInstruction(OpCodes.Ldarg_0);
                        loadGene.MoveLabelsFrom(codes[i]);
                        yield return loadGene;
                        yield return new CodeInstruction(OpCodes.Ldarg_S, (byte)5);
                        yield return new CodeInstruction(OpCodes.Call, DrawGeneBackgroundHelper);
                        patchedBg = true;
                        continue;
                    }

                    if (!patchedScale
                        && patchedBg
                        && i >= 2
                        && codes[i].opcode == OpCodes.Ldc_R4
                        && codes[i].operand is float scaleVal
                        && Math.Abs(scaleVal - 0.9f) < 0.001f
                        && codes[i - 2].opcode == OpCodes.Ldarg_0
                        && codes[i - 1].opcode == OpCodes.Ldnull)
                    {
                        var loadGene = new CodeInstruction(OpCodes.Ldarg_0);
                        loadGene.MoveLabelsFrom(codes[i]);
                        yield return loadGene;
                        yield return new CodeInstruction(OpCodes.Call, ResolveGeneIconScaleHelper);
                        patchedScale = true;
                        continue;
                    }

                    yield return codes[i];

                    if (!patchedOverlay && codes[i].Calls(WidgetsDefIcon))
                    {
                        yield return iconRectLoad != null
                            ? new CodeInstruction(iconRectLoad.opcode, iconRectLoad.operand)
                            : new CodeInstruction(OpCodes.Ldloc_2);
                        yield return new CodeInstruction(OpCodes.Ldarg_0);
                        yield return new CodeInstruction(OpCodes.Ldarg_S, (byte)5);
                        yield return new CodeInstruction(OpCodes.Call, DrawGeneOverlayBadgeHelper);
                        patchedOverlay = true;
                    }
                }

                if (!patchedBg)
                {
                    Log.Warning("[PeskyPersonae] GeneUIUtility.DrawGeneBasics transpiler did not find background DrawTexture call.");
                }
            }
        }

        [HarmonyPatch(typeof(GeneUIUtility), nameof(GeneUIUtility.DrawGenesInfo))]
        public static class Patch_GeneUIUtility_DrawGenesInfo
        {
            public static void Prefix(Thing target)
            {
                currentTargetIsPersona = target is Pawn p && PersonaUtility.IsPersonaPawn(p);
            }

            public static void Finalizer()
            {
                currentTargetIsPersona = false;
            }
        }

        [HarmonyPatch(typeof(GeneUIUtility), "DrawSection")]
        public static class Patch_GeneUIUtility_DrawSection
        {
            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                foreach (CodeInstruction ci in instructions)
                {
                    yield return ci;

                    if (ci.opcode == OpCodes.Ldstr && ci.operand is string key
                        && (key == "Endogenes"
                            || key == "Xenogenes"
                            || key == "EndogenesDesc"
                            || key == "XenogenesDesc"
                            || key == "NoXenogermImplanted"))
                    {
                        yield return new CodeInstruction(OpCodes.Call, ResolveSectionKeyHelper);
                    }
                }
            }
        }

        [HarmonyPatch(typeof(Building_GeneExtractor), nameof(Building_GeneExtractor.CanAcceptPawn))]
        public static class Patch_Building_GeneExtractor_CanAcceptPawn
        {
            public static void Postfix(Pawn pawn, ref AcceptanceReport __result)
            {
                if (__result.Accepted && PersonaUtility.IsPersonaPawn(pawn))
                {
                    __result = new AcceptanceReport("PP_GeneExtractorRejectPersona".Translate());
                }
            }
        }

        [HarmonyPatch(typeof(PawnGenerator), "GenerateBodyType")]
        public static class Patch_PawnGenerator_GenerateBodyType
        {
            public static void Postfix(Pawn pawn)
            {
                if (pawn != null && PersonaUtility.IsPersonaPawn(pawn))
                {
                    pawn.TryGetComp<CompPersonaFrame>()?.EnsureMechanicalBodyGene();
                }
            }
        }

        [HarmonyPatch(typeof(PawnRenderNode_Body), nameof(PawnRenderNode_Body.GraphicFor))]
        public static class Patch_PawnRenderNode_Body_GraphicFor
        {
            [HarmonyPriority(Priority.Last)]
            public static void Postfix(PawnRenderNode_Body __instance, Pawn pawn, ref Graphic __result)
            {
                if (__instance is PawnRenderNode_PersonaBody
                    || pawn?.story?.bodyType == null
                    || !PersonaUtility.TryGetVisualFrameTier(pawn, out int tier))
                {
                    return;
                }

                Shader shader = RenderNodeShaderFor?.Invoke(__instance, pawn);
                Color color = pawn.story.skinColorOverride ?? Color.white;
                Graphic mechanicalBody = PawnRenderNode_PersonaBody.ResolvePersonaBodyGraphic(pawn, tier, shader, color);
                if (mechanicalBody != null)
                {
                    __result = mechanicalBody;
                }
            }
        }

        [HarmonyPatch(typeof(PawnRenderNode_Head), nameof(PawnRenderNode_Head.GraphicFor))]
        public static class Patch_PawnRenderNode_Head_GraphicFor
        {
            [HarmonyPriority(Priority.First)]
            public static void Prefix(PawnRenderNode_Head __instance, Pawn pawn)
            {
                if (__instance is PawnRenderNode_PersonaHead
                    || pawn?.story == null
                    || !PersonaUtility.TryGetVisualFrameTier(pawn, out _)
                    || PersonaUtility.IsUniversalPersonaHead(pawn.story.headType))
                {
                    return;
                }

                HeadTypeDef cosmeticHead = PersonaUtility.PickRandomUniversalHead();
                if (cosmeticHead != null)
                {
                    pawn.story.headType = cosmeticHead;
                }
            }

            [HarmonyPriority(Priority.Last)]
            public static void Postfix(PawnRenderNode_Head __instance, Pawn pawn, ref Graphic __result)
            {
                if (__instance is PawnRenderNode_PersonaHead
                    || pawn?.story == null
                    || !PersonaUtility.IsUniversalPersonaHead(pawn.story.headType))
                {
                    return;
                }

                Shader shader = RenderNodeShaderFor?.Invoke(__instance, pawn);
                Color color = pawn.story.skinColorOverride ?? Color.white;
                Graphic mechanicalHead = PawnRenderNode_PersonaHead.ResolvePersonaHeadGraphic(pawn.story.headType, shader, color);
                if (mechanicalHead != null)
                {
                    __result = mechanicalHead;
                }
            }
        }

        [HarmonyPatch(typeof(PawnRenderNodeWorker), nameof(PawnRenderNodeWorker.GetMaterialPropertyBlock))]
        public static class Patch_PawnRenderNodeWorker_GetMaterialPropertyBlock
        {
            public static void Postfix(PawnRenderNode node, Material material, PawnDrawParms parms, MaterialPropertyBlock __result)
            {
                if (__result == null
                    || material == null
                    || parms.pawn == null
                    || !(node is PawnRenderNode_Body || node is PawnRenderNode_Head)
                    || ShaderDatabase.CutoutWithOverlay == null
                    || material.shader != ShaderDatabase.CutoutWithOverlay
                    || !PersonaUtility.HasPersonaVisualIdentity(parms.pawn))
                {
                    return;
                }

                if (parms.Statue || MaterialUtility.GetMaskTexture(material) == null)
                {
                    PawnRenderUtility.SetMatPropBlockOverlay(__result, Color.white, 0f);
                    return;
                }

                PawnRenderUtility.SetMatPropBlockOverlay(
                    __result,
                    PersonaUtility.GetPersonaAccentColor(parms.pawn),
                    PersonaUtility.PersonaOverlayOpacity);
            }
        }
    }
}
