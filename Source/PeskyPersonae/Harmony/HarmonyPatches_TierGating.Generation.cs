using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using PeskyPersonae.Core;
using RimWorld;
using Verse;

namespace PeskyPersonae.HarmonyPatches
{
    public static partial class HarmonyPatches_TierGating
    {
        [HarmonyPatch(typeof(PawnGenerator), "GenerateTraits")]
        public static class Patch_PawnGenerator_GenerateTraits
        {
            public static bool Prefix(Pawn pawn)
            {
                return !PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext)
                    || (ext.allowTraits && ext.maxTraits > 0);
            }

            public static void Postfix(Pawn pawn)
            {
                if (pawn?.story?.traits?.allTraits == null || !PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext))
                {
                    return;
                }

                List<Trait> traits = pawn.story.traits.allTraits;
                while (traits.Count > ext.maxTraits)
                {
                    traits.RemoveAt(traits.Count - 1);
                }
            }
        }

        [HarmonyPatch(typeof(PawnGenerator), "GenerateSkills")]
        public static class Patch_PawnGenerator_GenerateSkills
        {
            public static void Postfix(Pawn pawn)
            {
                if (pawn?.skills?.skills == null || !PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext))
                {
                    return;
                }

                List<SkillRecord> skills = pawn.skills.skills;
                for (int i = 0; i < skills.Count; i++)
                {
                    SkillRecord rec = skills[i];
                    rec.levelInt = PersonaTierMetrics.ClampSkillLevel(rec.levelInt, ext.maxSkillLevel);
                    if (!ext.allowPassions)
                    {
                        rec.passion = Passion.None;
                    }
                }
            }
        }

        [HarmonyPatch(typeof(LifeStageWorker_HumanlikeAdult), nameof(LifeStageWorker_HumanlikeAdult.Notify_LifeStageStarted))]
        public static class Patch_LifeStageWorker_HumanlikeAdult_Notify_LifeStageStarted
        {
            public static bool Prefix(Pawn pawn, LifeStageDef previousLifeStage)
            {
                return !PersonaUtility.IsPersonaPawn(pawn);
            }
        }

        [HarmonyPatch(typeof(PawnComponentsUtility), nameof(PawnComponentsUtility.CreateInitialComponents))]
        public static class Patch_PawnComponentsUtility_CreateInitialComponents
        {
            public static void Postfix(Pawn pawn)
            {
                if (pawn != null && PersonaUtility.IsPersonaPawn(pawn) && pawn.relations == null)
                {
                    pawn.relations = new Pawn_RelationsTracker(pawn);
                }
            }
        }

        [HarmonyPatch(typeof(PawnComponentsUtility), nameof(PawnComponentsUtility.AddComponentsForSpawn))]
        public static class Patch_PawnComponentsUtility_AddComponentsForSpawn
        {
            public static void Postfix(Pawn pawn)
            {
                if (pawn == null || !PersonaUtility.IsPersonaPawn(pawn))
                {
                    return;
                }

                pawn.relations ??= new Pawn_RelationsTracker(pawn);
                pawn.interactions ??= new Pawn_InteractionsTracker(pawn);
            }
        }

        [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExposeData))]
        public static class Patch_Pawn_ExposeData
        {
            public static void Postfix(Pawn __instance)
            {
                if (Scribe.mode != LoadSaveMode.PostLoadInit || __instance == null || !PersonaUtility.IsPersonaPawn(__instance))
                {
                    return;
                }

                __instance.relations ??= new Pawn_RelationsTracker(__instance);
                __instance.interactions ??= new Pawn_InteractionsTracker(__instance);
                PersonaUtility.SanitizeStalePersonaLoveRelations(__instance);
            }
        }

        [HarmonyPatch]
        public static class Patch_PersonaSocialRelations_IsFlesh
        {
            private static readonly MethodInfo RacePropsIsFleshGetter =
                AccessTools.PropertyGetter(typeof(RaceProperties), nameof(RaceProperties.IsFlesh));

            private static readonly MethodInfo IsFleshOrPersonaSocialMethod =
                AccessTools.Method(typeof(PersonaUtility), nameof(PersonaUtility.IsFleshOrPersonaSocialRace));

            public static IEnumerable<MethodBase> TargetMethods()
            {
                Type getRelationsIter = AccessTools.Inner(typeof(PawnRelationUtility), "<GetRelations>d__0");
                if (getRelationsIter != null)
                {
                    MethodInfo moveNext = AccessTools.Method(getRelationsIter, "MoveNext");
                    if (moveNext != null)
                    {
                        yield return moveNext;
                    }
                }

                (Type Type, string Method)[] targets =
                {
                    (typeof(LovePartnerRelationUtility), "ExistingLeastLikedRel"),
                    (typeof(LovePartnerRelationUtility), nameof(LovePartnerRelationUtility.ExistingMostLikedLovePartnerRel)),
                    (typeof(SpouseRelationUtility), nameof(SpouseRelationUtility.GetFirstSpouse)),
                    (typeof(SpouseRelationUtility), nameof(SpouseRelationUtility.GetSpouses)),
                    (typeof(SpouseRelationUtility), nameof(SpouseRelationUtility.GetMostLikedSpouseRelation)),
                    (typeof(SpouseRelationUtility), nameof(SpouseRelationUtility.GetLeastLikedSpouseRelation)),
                    (typeof(SpouseRelationUtility), nameof(SpouseRelationUtility.GetSpouseCount)),
                    (typeof(RelationsUtility), nameof(RelationsUtility.PawnsKnowEachOther)),
                    (typeof(PawnRelationUtility), nameof(PawnRelationUtility.Notify_PawnsSeenByPlayer)),
                    (typeof(JobGiver_MarryAdjacentPawn), "TryGiveJob"),
                    (typeof(PawnDiedOrDownedThoughtsUtility), "AppendThoughts_Relations"),
                    (typeof(RimWorld.Planet.WITab_Caravan_Social), "DoRows")
                };

                for (int i = 0; i < targets.Length; i++)
                {
                    MethodInfo method = AccessTools.Method(targets[i].Type, targets[i].Method);
                    if (method != null)
                    {
                        yield return method;
                    }
                }
            }

            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                foreach (CodeInstruction ci in instructions)
                {
                    if (RacePropsIsFleshGetter != null
                        && IsFleshOrPersonaSocialMethod != null
                        && ci.Calls(RacePropsIsFleshGetter))
                    {
                        var replacement = new CodeInstruction(OpCodes.Call, IsFleshOrPersonaSocialMethod);
                        replacement.MoveLabelsFrom(ci);
                        replacement.MoveBlocksFrom(ci);
                        yield return replacement;
                        continue;
                    }

                    yield return ci;
                }
            }
        }

        [HarmonyPatch(typeof(PawnApparelGenerator), nameof(PawnApparelGenerator.GenerateStartingApparelFor))]
        public static class Patch_PawnApparelGenerator_GenerateStartingApparelFor
        {
            private static readonly MethodInfo RacePropsIsFleshGetter =
                AccessTools.PropertyGetter(typeof(RaceProperties), nameof(RaceProperties.IsFlesh));

            private static readonly MethodInfo IsFleshOrPersonaApparelMethod =
                AccessTools.Method(typeof(PersonaUtility), nameof(PersonaUtility.IsFleshOrPersonaApparelRace));

            public static void Prefix(Pawn pawn)
            {
                if (pawn != null && PersonaUtility.HasMechanicalPhysiology(pawn))
                {
                    PersonaUtility.TryInstallRequiredTechHediffs(pawn);
                }
            }

            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                foreach (CodeInstruction ci in instructions)
                {
                    if (RacePropsIsFleshGetter != null
                        && IsFleshOrPersonaApparelMethod != null
                        && ci.Calls(RacePropsIsFleshGetter))
                    {
                        var replacement = new CodeInstruction(OpCodes.Call, IsFleshOrPersonaApparelMethod);
                        replacement.MoveLabelsFrom(ci);
                        replacement.MoveBlocksFrom(ci);
                        yield return replacement;
                        continue;
                    }

                    yield return ci;
                }
            }
        }

        /// <summary>
        /// Transpiles CompUsable.CanBeUsedBy so Persona pawns (PP_PersonaFlesh) satisfy the
        /// initial flesh check on implant/usable items like the mechlink while remaining compatible
        /// with mods such as AOBA.Framework (Fortified) that replace RaceProperties.IsFlesh first.
        /// </summary>
        [HarmonyPatch(typeof(CompUsable), nameof(CompUsable.CanBeUsedBy))]
        public static class Patch_CompUsable_CanBeUsedBy_PersonaFlesh
        {
            private static readonly MethodInfo PawnRacePropsGetter =
                AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.RaceProps));

            private static readonly MethodInfo RacePropsIsFleshGetter =
                AccessTools.PropertyGetter(typeof(RaceProperties), nameof(RaceProperties.IsFlesh));

            private static readonly MethodInfo IsFleshOrPersonaUsableMethod =
                AccessTools.Method(typeof(PersonaUtility), nameof(PersonaUtility.IsFleshOrPersonaSocialRace));

            private static readonly MethodInfo OrIsPersonaSocialPawnMethod =
                AccessTools.Method(typeof(Patch_CompUsable_CanBeUsedBy_PersonaFlesh), nameof(OrIsPersonaSocialPawn));

            public static bool OrIsPersonaSocialPawn(bool currentResult, Pawn pawn)
            {
                return currentResult || PersonaUtility.IsFleshOrPersonaSocialRace(pawn?.RaceProps);
            }

            [HarmonyPriority(Priority.Last)]
            [HarmonyAfter("AOBA.Framework")]
            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var codes = new List<CodeInstruction>(instructions);

                for (int i = 0; i < codes.Count; i++)
                {
                    CodeInstruction ci = codes[i];
                    if (RacePropsIsFleshGetter != null
                        && IsFleshOrPersonaUsableMethod != null
                        && ci.Calls(RacePropsIsFleshGetter))
                    {
                        var replacement = new CodeInstruction(OpCodes.Call, IsFleshOrPersonaUsableMethod);
                        replacement.MoveLabelsFrom(ci);
                        replacement.MoveBlocksFrom(ci);
                        codes[i] = replacement;
                        return codes;
                    }
                }

                // Fallback when an earlier transpiler (e.g. Fortified.Patch_CompUsable_CanBeUsedBy)
                // already replaced RaceProperties.IsFlesh with its own predicate before the initial branch.
                if (PawnRacePropsGetter != null && OrIsPersonaSocialPawnMethod != null)
                {
                    int racePropsIdx = -1;
                    for (int i = 0; i < Math.Min(codes.Count, 12); i++)
                    {
                        if (codes[i].Calls(PawnRacePropsGetter))
                        {
                            racePropsIdx = i;
                            break;
                        }
                    }

                    if (racePropsIdx >= 0)
                    {
                        int searchLimit = Math.Min(codes.Count, racePropsIdx + 10);
                        for (int j = racePropsIdx + 1; j < searchLimit; j++)
                        {
                            OpCode op = codes[j].opcode;
                            if (op == OpCodes.Brtrue || op == OpCodes.Brtrue_S
                                || op == OpCodes.Brfalse || op == OpCodes.Brfalse_S)
                            {
                                codes.Insert(j, new CodeInstruction(OpCodes.Ldarg_1));
                                codes.Insert(j + 1, new CodeInstruction(OpCodes.Call, OrIsPersonaSocialPawnMethod));
                                return codes;
                            }
                        }
                    }
                }

                return codes;
            }
        }

        [HarmonyPatch(typeof(PawnGenerator), "TryGenerateNewPawnInternal")]
        public static class Patch_PawnGenerator_TryGenerateNewPawnInternal
        {
            private static readonly FieldInfo PawnKindRaceField =
                AccessTools.Field(typeof(PawnKindDef), nameof(PawnKindDef.race));

            private static readonly MethodInfo ResolveRaceMethod =
                AccessTools.Method(typeof(PersonaUtility), nameof(PersonaUtility.ResolveGeneratedPawnRace));

            [HarmonyPriority(Priority.First)]
            public static void Prefix(ref PawnGenerationRequest request)
            {
                if (PersonaUtility.IsNonPersonaMechanoidKind(request.KindDef))
                {
                    if (PersonaUtility.TryParseFrameTierFromDefName(request.ForcedXenotype?.defName, out _))
                    {
                        request.ForcedXenotype = null;
                    }

                    List<GeneDef> customGenes = request.ForcedCustomXenotype?.genes;
                    if (customGenes != null)
                    {
                        for (int i = 0; i < customGenes.Count; i++)
                        {
                            if (PersonaUtility.TryParseFrameTierFromDefName(customGenes[i]?.defName, out _))
                            {
                                request.ForcedCustomXenotype = null;
                                break;
                            }
                        }
                    }

                    return;
                }

                if (!PersonaUtility.TryGetRequestedPersonaTier(request, out int tier))
                {
                    return;
                }

                if (!PersonaUtility.TryGetTierExtension(request.KindDef?.race, out _)
                    && !PersonaUtility.CanTierSatisfyPawnKind(request.KindDef, tier))
                {
                    PawnKindDef personaKind = PersonaUtility.GetPawnKindForTier(tier);
                    if (personaKind != null)
                    {
                        request.KindDef = personaKind;
                    }
                }

                request.AllowAddictions = false;
                request.AllowPregnant = false;
                request.CanGeneratePawnRelations = false;
            }

            public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                bool patched = false;
                foreach (CodeInstruction instruction in instructions)
                {
                    yield return instruction;
                    if (!patched && PawnKindRaceField != null && ResolveRaceMethod != null && instruction.LoadsField(PawnKindRaceField))
                    {
                        yield return new CodeInstruction(OpCodes.Ldarg_0);
                        yield return new CodeInstruction(OpCodes.Call, ResolveRaceMethod);
                        patched = true;
                    }
                }
            }

            [HarmonyPriority(Priority.Last)]
            public static void Postfix(Pawn __result)
            {
                if (__result == null)
                {
                    return;
                }

                Faction playerFaction = Current.Game != null ? Faction.OfPlayerSilentFail : null;
                if (__result.RaceProps != null
                    && __result.RaceProps.IsMechanoid
                    && __result.needs?.energy != null
                    && __result.Faction != null
                    && __result.Faction != playerFaction
                    && __result.Faction.def?.defName != null
                    && __result.Faction.def.defName.StartsWith("PP_", StringComparison.Ordinal))
                {
                    __result.needs.energy.CurLevelPercentage = 1f;
                }

                if (!PersonaUtility.HasMechanicalPhysiology(__result))
                {
                    return;
                }

                PersonaUtility.TryInstallRequiredTechHediffs(__result);
                PersonaUtility.SanitizeGeneratedHediffs(__result);
                PersonaUtility.EnsurePersonaBackstories(__result);

                PeskyPersonae.Needs.CompPersonaFrame frameComp = __result.TryGetComp<PeskyPersonae.Needs.CompPersonaFrame>();
                if (frameComp != null)
                {
                    frameComp.EnsureMechanicalHeadAndStyle();
                    bool isNonPlayer = (playerFaction != null && __result.Faction != null && __result.Faction != playerFaction)
                        || (playerFaction == null
                            && __result.kindDef?.defaultFactionDef != null
                            && __result.kindDef.defaultFactionDef.defName != "PlayerColony");
                    if (isNonPlayer)
                    {
                        frameComp.isForeignCore = true;
                    }
                }

                PeskyPersonae.Needs.Need_PersonaPower power = __result.needs?.TryGetNeed<PeskyPersonae.Needs.Need_PersonaPower>();
                if (power != null)
                {
                    power.CurLevelPercentage = 1f;
                }

                if (playerFaction != null && __result.Faction == playerFaction && __result.playerSettings != null)
                {
                    __result.playerSettings.selfTend = true;
                }
            }
        }

        [HarmonyPatch(typeof(PawnGenerator), "GenerateGenes")]
        public static class Patch_PawnGenerator_GenerateGenes
        {
            public static void Postfix(Pawn pawn)
            {
                if (pawn != null && PersonaUtility.TryGetVisualFrameTier(pawn, out int tier))
                {
                    PersonaUtility.EnsurePersonaBackstories(pawn, tier);
                    PersonaUtility.SanitizeGeneratedHediffs(pawn);
                }
            }
        }

        [HarmonyPatch(typeof(PawnBioAndNameGenerator), nameof(PawnBioAndNameGenerator.GiveAppropriateBioAndNameTo))]
        public static class Patch_PawnBioAndNameGenerator_GiveAppropriateBioAndNameTo
        {
            public static void Postfix(Pawn pawn, PawnGenerationRequest request, XenotypeDef xenotype)
            {
                if (pawn == null)
                {
                    return;
                }

                if (PersonaUtility.TryGetVisualFrameTier(pawn, out int tier)
                    || PersonaUtility.TryGetRequestedPersonaTier(request, out tier)
                    || PersonaUtility.TryParseFrameTierFromDefName(xenotype?.defName, out tier))
                {
                    PersonaUtility.EnsurePersonaBackstories(pawn, tier);
                }
            }
        }

        [HarmonyPatch(typeof(PawnTechHediffsGenerator), nameof(PawnTechHediffsGenerator.GenerateTechHediffsFor))]
        public static class Patch_PawnTechHediffsGenerator_GenerateTechHediffsFor
        {
            public static bool Prefix(Pawn pawn)
            {
                if (!PersonaUtility.HasMechanicalPhysiology(pawn))
                {
                    return true;
                }

                PersonaUtility.TryInstallRequiredTechHediffs(pawn);
                return false;
            }
        }

        [HarmonyPatch(typeof(PawnGenerator), "GeneratePawnRelations")]
        public static class Patch_PawnGenerator_GeneratePawnRelations
        {
            public static bool Prefix(Pawn pawn)
            {
                return !PersonaUtility.HasMechanicalPhysiology(pawn);
            }
        }

        [HarmonyPatch(typeof(PawnRelationWorker), nameof(PawnRelationWorker.BaseGenerationChanceFactor))]
        public static class Patch_PawnRelationWorker_BaseGenerationChanceFactor
        {
            public static void Postfix(Pawn generated, Pawn other, ref float __result)
            {
                if (__result > 0f
                    && (PersonaUtility.HasMechanicalPhysiology(generated) || PersonaUtility.HasMechanicalPhysiology(other)))
                {
                    __result = 0f;
                }
            }
        }
    }
}
