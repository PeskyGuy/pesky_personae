using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PeskyPersonae.Core;
using RimWorld;
using Verse;

namespace PeskyPersonae.HarmonyPatches
{
    public static partial class HarmonyPatches_ModCompat
    {
        private static MethodInfo tiGetDataMethod;
        private static FieldInfo tiIntegrityField;
        private static FieldInfo tiTraumaField;
        private static FieldInfo tiIsBetrayerField;
        private static FieldInfo tiTemperedField;
        private static FieldInfo freeWillPriorityPawnField;

        public static void ApplyModCompatibilityPatches(Harmony harmony)
        {
            if (harmony == null)
            {
                return;
            }

            RunCompatBlock("MechanoidUpgrades", () =>
            {
                Assembly muAssembly = FindLoadedAssembly("MechanoidUpgrades", "MU.Building_MechUpgrader");
                if (muAssembly != null)
                {
                    ApplyMechanoidUpgradesPatches(harmony, muAssembly);
                }
            });

            RunCompatBlock("WantsAndQuirks", () =>
            {
                Assembly wqAssembly = FindLoadedAssembly("WantsAndQuirks", "WantsAndQuirks.WantsAndQuirksUtility");
                if (wqAssembly != null)
                {
                    ApplyCharacterDevelopmentPatches(harmony, wqAssembly);
                }
            });

            RunCompatBlock("TraumaAndIntegrity", () =>
            {
                Assembly tiAssembly = FindLoadedAssembly("TraumaAndIntegrity", "TraumaAndIntegrity.Pawn_ExposeData_Patch");
                if (tiAssembly != null)
                {
                    ApplyTraumaAndIntegrityPatches(harmony, tiAssembly);
                }
            });

            RunCompatBlock("SpeakUp", () =>
            {
                Assembly speakUpAssembly = FindLoadedAssembly("SpeakUp", "SpeakUp.ExtraGrammarUtility");
                if (speakUpAssembly != null)
                {
                    ApplySpeakUpPatches(harmony, speakUpAssembly);
                }
            });

            RunCompatBlock("FacialAnimation", () =>
            {
                StripFacialAnimationCompsFromPersonaRaces();
                Assembly facialAnimAssembly = FindLoadedAssembly("FacialAnimation", "FacialAnimation.DrawFaceGraphicsComp");
                if (facialAnimAssembly != null)
                {
                    ApplyFacialAnimationPatches(harmony, facialAnimAssembly);
                }
            });

            RunCompatBlock("FreeWill", () =>
            {
                Assembly freeWillAssembly = FindLoadedAssembly("FreeWill", "FreeWill.Priority");
                if (freeWillAssembly != null)
                {
                    ApplyFreeWillPatches(harmony, freeWillAssembly);
                }
            });

            RunCompatBlock("FamilyRelationsAdoption", () =>
            {
                Assembly fraAssembly = FindLoadedAssembly("FamilyRelationsAdoption", "FamilyRelationsAdoption.FRA_PawnRelationUtility");
                if (fraAssembly != null)
                {
                    ApplyFamilyRelationsAdoptionPatches(harmony, fraAssembly);
                }
            });

            RunCompatBlock("GeneDrift", () =>
            {
                Assembly geneDriftAssembly = FindLoadedAssembly("GeneDrift", "GeneDrift.GeneDriftGenerator");
                if (geneDriftAssembly != null)
                {
                    ApplyGeneDriftPatches(harmony, geneDriftAssembly);
                }
            });
        }

        private static void RunCompatBlock(string modName, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Error($"[PeskyPersonae] Failed to apply {modName} compatibility patches: {ex}");
            }
        }

        public static Assembly FindLoadedAssembly(string simpleName, string fallbackTypeName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly asm = assemblies[i];
                if (asm == null)
                {
                    continue;
                }

                string name = asm.GetName().Name;
                if (string.Equals(name, simpleName, StringComparison.OrdinalIgnoreCase))
                {
                    return asm;
                }

                if (!string.IsNullOrEmpty(fallbackTypeName) && asm.GetType(fallbackTypeName, throwOnError: false) != null)
                {
                    return asm;
                }
            }

            return null;
        }

        public static int ApplyCharacterDevelopmentPatches(Harmony harmony, Assembly wqAssembly)
        {
            if (harmony == null || wqAssembly == null)
            {
                return 0;
            }

            Type utilType = wqAssembly.GetType("WantsAndQuirks.WantsAndQuirksUtility", throwOnError: false);
            MethodInfo canHaveWants = utilType != null
                ? AccessTools.Method(utilType, "CanHaveWants", new[] { typeof(Pawn) })
                : null;
            if (canHaveWants == null)
            {
                return 0;
            }

            harmony.Patch(
                canHaveWants,
                postfix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(WantsCanHaveWantsPostfix)));
            return 1;
        }

        public static void WantsCanHaveWantsPostfix([HarmonyArgument(0)] Pawn pawn, ref bool __result)
        {
            if (__result && ShouldSkipLowTierCharacterSystems(pawn))
            {
                __result = false;
            }
        }

        public static bool ShouldSkipLowTierCharacterSystems(Pawn pawn)
        {
            return PersonaUtility.TryGetTierExtension(pawn, out PersonaTierExtension ext)
                && ext.TierKind <= PersonaTierKind.Emulator;
        }

        public static int ApplyTraumaAndIntegrityPatches(Harmony harmony, Assembly tiAssembly)
        {
            if (harmony == null || tiAssembly == null)
            {
                return 0;
            }

            int patchedCount = 0;
            Type exposePatchType = tiAssembly.GetType("TraumaAndIntegrity.Pawn_ExposeData_Patch", throwOnError: false);
            Type dataType = tiAssembly.GetType("TraumaAndIntegrity.TraumaIntegrityData", throwOnError: false);
            if (exposePatchType != null && dataType != null)
            {
                tiGetDataMethod = AccessTools.Method(exposePatchType, "GetTraumaIntegrityData", new[] { typeof(Pawn) });
                tiIntegrityField = AccessTools.Field(dataType, "integrity");
                tiTraumaField = AccessTools.Field(dataType, "trauma");
                tiIsBetrayerField = AccessTools.Field(dataType, "isBetrayer");
                tiTemperedField = AccessTools.Field(dataType, "tempered");

                MethodInfo initMethod = AccessTools.Method(exposePatchType, "InitializeTraumaIntegrityData");
                if (initMethod != null)
                {
                    harmony.Patch(initMethod, prefix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(TraumaInitializePrefix)));
                    patchedCount++;
                }

                MethodInfo addTraumaMethod = AccessTools.Method(exposePatchType, "AddTrauma");
                if (addTraumaMethod != null)
                {
                    harmony.Patch(addTraumaMethod, prefix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(TraumaSkipForLowTierPrefix)));
                    patchedCount++;
                }
            }

            Type bioUiType = tiAssembly.GetType("TraumaAndIntegrity.TraumaBiotabUI", throwOnError: false);
            MethodInfo drawMethod = bioUiType != null ? AccessTools.Method(bioUiType, "DrawTraumaIntegritySection") : null;
            if (drawMethod != null)
            {
                harmony.Patch(drawMethod, prefix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(TraumaDrawSectionPrefix)));
                patchedCount++;
            }

            Type leftSectionType = tiAssembly.GetType("TraumaAndIntegrity.CharacterCardUtility_DoLeftSection_Patch", throwOnError: false);
            MethodInfo addSectionMethod = leftSectionType != null ? AccessTools.Method(leftSectionType, "AddTraumaIntegritySection") : null;
            if (addSectionMethod != null)
            {
                harmony.Patch(addSectionMethod, prefix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(TraumaDrawSectionPrefix)));
                patchedCount++;
            }

            Type cardSizeType = tiAssembly.GetType("TraumaAndIntegrity.CharacterCardUtility_PawnCardSize_Patch", throwOnError: false);
            MethodInfo cardSizePostfix = cardSizeType != null ? AccessTools.Method(cardSizeType, "Postfix") : null;
            if (cardSizePostfix != null)
            {
                harmony.Patch(cardSizePostfix, prefix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(TraumaSkipForLowTierPrefix)));
                patchedCount++;
            }

            Type recruitPatchType = tiAssembly.GetType("TraumaAndIntegrity.RecruitUtility_Recruit_Patch", throwOnError: false);
            MethodInfo recruitPostfix = recruitPatchType != null ? AccessTools.Method(recruitPatchType, "Postfix") : null;
            if (recruitPostfix != null)
            {
                harmony.Patch(recruitPostfix, prefix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(TraumaInitializePrefix)));
                patchedCount++;
            }

            return patchedCount;
        }

        public static bool TraumaInitializePrefix([HarmonyArgument(0)] Pawn pawn)
        {
            if (ShouldSkipLowTierCharacterSystems(pawn))
            {
                ResetTraumaIntegrityForLowTierPersona(pawn);
                return false;
            }

            return true;
        }

        public static bool TraumaSkipForLowTierPrefix([HarmonyArgument(0)] Pawn pawn)
        {
            return !ShouldSkipLowTierCharacterSystems(pawn);
        }

        public static bool TraumaDrawSectionPrefix([HarmonyArgument(1)] Pawn pawn)
        {
            return !ShouldSkipLowTierCharacterSystems(pawn);
        }

        public static void ResetTraumaIntegrityForLowTierPersona(Pawn pawn)
        {
            if (pawn == null || tiGetDataMethod == null)
            {
                return;
            }

            object data = tiGetDataMethod.Invoke(null, new object[] { pawn });
            if (data == null)
            {
                return;
            }

            tiIntegrityField?.SetValue(data, 1f);
            tiTraumaField?.SetValue(data, 0f);
            tiIsBetrayerField?.SetValue(data, false);
            tiTemperedField?.SetValue(data, false);
        }

        public static int ApplyFreeWillPatches(Harmony harmony, Assembly freeWillAssembly)
        {
            if (harmony == null || freeWillAssembly == null)
            {
                return 0;
            }

            Type priorityType = freeWillAssembly.GetType("FreeWill.Priority", throwOnError: false);
            if (priorityType == null)
            {
                return 0;
            }

            return ApplyFreeWillPriorityPatches(harmony, priorityType);
        }

        public static int ApplyFreeWillPriorityPatches(Harmony harmony, Type priorityType)
        {
            if (harmony == null || priorityType == null)
            {
                return 0;
            }

            freeWillPriorityPawnField = AccessTools.Field(priorityType, "pawn");
            int patchedCount = 0;

            MethodInfo considerBeauty = AccessTools.Method(priorityType, "ConsiderBeautyExpectations", Type.EmptyTypes);
            if (considerBeauty != null)
            {
                harmony.Patch(
                    considerBeauty,
                    prefix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(FreeWillConsiderBeautyExpectationsPrefix)));
                patchedCount++;
            }

            MethodInfo considerPassion = AccessTools.Method(priorityType, "ConsiderPassion", Type.EmptyTypes);
            if (considerPassion != null)
            {
                harmony.Patch(
                    considerPassion,
                    prefix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(FreeWillConsiderPassionPrefix)));
                patchedCount++;
            }

            return patchedCount;
        }

        public static bool ShouldSkipFreeWillBeautyExpectations(Pawn pawn)
        {
            return pawn != null
                && PersonaUtility.IsPersonaPawn(pawn)
                && (pawn.needs == null || pawn.needs.beauty == null);
        }

        public static bool ShouldSkipFreeWillPassion(Pawn pawn)
        {
            return pawn != null
                && PersonaUtility.IsPersonaPawn(pawn)
                && (pawn.needs == null || pawn.needs.mood == null);
        }

        public static bool FreeWillConsiderBeautyExpectationsPrefix(object __instance, ref object __result)
        {
            if (ShouldSkipFreeWillBeautyExpectations(ExtractFreeWillPriorityPawn(__instance)))
            {
                __result = __instance;
                return false;
            }

            return true;
        }

        public static bool FreeWillConsiderPassionPrefix(object __instance, ref object __result)
        {
            if (ShouldSkipFreeWillPassion(ExtractFreeWillPriorityPawn(__instance)))
            {
                __result = __instance;
                return false;
            }

            return true;
        }

        private static Pawn ExtractFreeWillPriorityPawn(object priorityInstance)
        {
            if (priorityInstance == null)
            {
                return null;
            }

            FieldInfo field = freeWillPriorityPawnField;
            if (field == null || !field.DeclaringType.IsInstanceOfType(priorityInstance))
            {
                field = AccessTools.Field(priorityInstance.GetType(), "pawn");
            }

            return field?.GetValue(priorityInstance) as Pawn;
        }

        public static int ApplyFamilyRelationsAdoptionPatches(Harmony harmony, Assembly fraAssembly)
        {
            if (harmony == null || fraAssembly == null)
            {
                return 0;
            }

            Type utilType = fraAssembly.GetType("FamilyRelationsAdoption.FRA_PawnRelationUtility", throwOnError: false);
            return ApplyFamilyRelationsAdoptionPatches(harmony, utilType);
        }

        public static int ApplyFamilyRelationsAdoptionPatches(Harmony harmony, Type utilType)
        {
            if (harmony == null || utilType == null)
            {
                return 0;
            }

            MethodInfo getAdoptiveParents = AccessTools.Method(utilType, "GetAdoptiveParents", new[] { typeof(Pawn), typeof(bool) })
                ?? AccessTools.Method(utilType, "GetAdoptiveParents");
            if (getAdoptiveParents == null)
            {
                return 0;
            }

            harmony.Patch(
                getAdoptiveParents,
                postfix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(FamilyRelationsGetAdoptiveParentsPostfix)));
            return 1;
        }

        public static void FamilyRelationsGetAdoptiveParentsPostfix(ref List<Pawn> __result)
        {
            if (__result == null)
            {
                __result = new List<Pawn>();
            }
        }

        public static bool IsPersonaGene(GeneDef gene)
        {
            if (gene == null)
            {
                return false;
            }

            if (gene.GetModExtension<PersonaGeneStyleExtension>() != null)
            {
                return true;
            }

            if (string.Equals(gene.displayCategory?.defName, "PP_PersonaArchitecture", StringComparison.Ordinal))
            {
                return true;
            }

            return gene.defName != null && gene.defName.StartsWith("PP_", StringComparison.Ordinal);
        }

        public static bool IsPersonaXenotype(XenotypeDef xenotype)
        {
            if (xenotype == null)
            {
                return false;
            }

            if (PersonaUtility.TryParseFrameTierFromDefName(xenotype.defName, out _))
            {
                return true;
            }

            if (xenotype.defName != null && xenotype.defName.StartsWith("PP_", StringComparison.Ordinal))
            {
                return true;
            }

            List<GeneDef> genes = xenotype.genes;
            if (genes != null)
            {
                for (int i = 0; i < genes.Count; i++)
                {
                    if (IsPersonaGene(genes[i]))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static int ApplyGeneDriftPatches(Harmony harmony, Assembly geneDriftAssembly)
        {
            if (harmony == null || geneDriftAssembly == null)
            {
                return 0;
            }

            Type generatorType = geneDriftAssembly.GetType("GeneDrift.GeneDriftGenerator", throwOnError: false);
            return ApplyGeneDriftGeneratorPatches(harmony, generatorType);
        }

        public static int ApplyGeneDriftGeneratorPatches(Harmony harmony, Type generatorType)
        {
            if (harmony == null || generatorType == null)
            {
                return 0;
            }

            int patchedCount = 0;
            var canVaryPrefix = new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(GeneDriftCanVaryPawnPrefix));
            var xenoPostfix = new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(GeneDriftExcludePersonaXenotypePostfix));
            var genePostfix = new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(GeneDriftExcludePersonaGenePostfix));

            MethodInfo[] methods = generatorType.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo m = methods[i];
                if (m.ReturnType != typeof(bool))
                {
                    continue;
                }

                ParameterInfo[] ps = m.GetParameters();
                if (m.Name == "CanVaryPawn"
                    && ps.Length >= 4
                    && ps[0].ParameterType == typeof(Pawn)
                    && ps[1].ParameterType == typeof(PawnGenerationRequest))
                {
                    harmony.Patch(m, prefix: canVaryPrefix);
                    patchedCount++;
                }
                else if ((m.Name == "IsEngineeredXenotype"
                        || m.Name == "IsUsableInheritableLineage"
                        || m.Name == "IsValidHybridDonor")
                    && ps.Length >= 1
                    && ps[0].ParameterType == typeof(XenotypeDef))
                {
                    harmony.Patch(m, postfix: xenoPostfix);
                    patchedCount++;
                }
                else if ((m.Name == "IsDriftGeneAllowed"
                        || m.Name == "IsModificationGeneAllowed"
                        || m.Name == "IsFullPackageGeneAllowed"
                        || m.Name == "IsHybridLineageGeneAllowed")
                    && ps.Length >= 1
                    && ps[0].ParameterType == typeof(GeneDef))
                {
                    harmony.Patch(m, postfix: genePostfix);
                    patchedCount++;
                }
            }

            return patchedCount;
        }

        public static bool GeneDriftCanVaryPawnPrefix(
            [HarmonyArgument(0)] Pawn pawn,
            [HarmonyArgument(1)] PawnGenerationRequest request,
            [HarmonyArgument(3)] ref string reason,
            ref bool __result)
        {
            if (PersonaUtility.HasMechanicalPhysiology(pawn) || PersonaUtility.TryGetRequestedPersonaTier(request, out _))
            {
                reason = "assembled mechanical Persona";
                __result = false;
                return false;
            }

            return true;
        }

        public static void GeneDriftExcludePersonaXenotypePostfix([HarmonyArgument(0)] XenotypeDef xenotype, ref bool __result)
        {
            if (__result && IsPersonaXenotype(xenotype))
            {
                __result = false;
            }
        }

        public static void GeneDriftExcludePersonaGenePostfix([HarmonyArgument(0)] GeneDef gene, ref bool __result)
        {
            if (__result && IsPersonaGene(gene))
            {
                __result = false;
            }
        }
    }
}
