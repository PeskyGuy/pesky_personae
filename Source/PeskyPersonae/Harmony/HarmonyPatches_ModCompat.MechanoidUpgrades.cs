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
    public static partial class HarmonyPatches_ModCompat
    {
        private static Type muCompUpgradableType;
        private static PropertyInfo muUpgraderOccupantProp;
        private static PropertyInfo muUpgraderSelectedPawnProp;

        public static int ApplyMechanoidUpgradesPatches(Harmony harmony, Assembly muAssembly)
        {
            if (harmony == null || muAssembly == null)
            {
                return 0;
            }

            int patchedCount = 0;
            muCompUpgradableType = muAssembly.GetType("MU.CompUpgradableMechanoid", throwOnError: false);

            Type upgraderType = muAssembly.GetType("MU.Building_MechUpgrader", throwOnError: false);
            if (upgraderType != null)
            {
                muUpgraderOccupantProp = AccessTools.Property(upgraderType, "Occupant");
                muUpgraderSelectedPawnProp = AccessTools.Property(upgraderType, "SelectedPawn");

                MethodInfo canAcceptMethod = AccessTools.Method(upgraderType, "CanAcceptPawn", new[] { typeof(Pawn) });
                if (canAcceptMethod != null)
                {
                    harmony.Patch(canAcceptMethod, postfix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(UpgraderCanAcceptPawnPostfix)));
                    patchedCount++;
                }

                MethodInfo tickIntervalMethod = AccessTools.Method(upgraderType, "TickInterval", new[] { typeof(int) });
                if (tickIntervalMethod != null)
                {
                    harmony.Patch(tickIntervalMethod, transpiler: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(UpgraderTickIntervalTranspiler)));
                    patchedCount++;
                }
            }

            Type enterProviderType = muAssembly.GetType("MU.FloatMenuOptionProvider_EnterUpgrader", throwOnError: false);
            MethodInfo appliesIntMethod = enterProviderType != null ? AccessTools.Method(enterProviderType, "AppliesInt", new[] { typeof(FloatMenuContext) }) : null;
            if (appliesIntMethod != null)
            {
                harmony.Patch(appliesIntMethod, postfix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(EnterUpgraderAppliesIntPostfix)));
                patchedCount++;
            }

            patchedCount += PatchRestriction(harmony, muAssembly, "MU.UpgradeRestriction_IsWorker", nameof(UpgradeRestrictionIsWorkerPostfix));
            patchedCount += PatchRestriction(harmony, muAssembly, "MU.UpgradeRestriction_WorkType", nameof(UpgradeRestrictionWorkTypePostfix));
            patchedCount += PatchRestriction(harmony, muAssembly, "MU.UpgradeRestriction_WorkTypeAny", nameof(UpgradeRestrictionWorkTypeAnyPostfix));
            return patchedCount;
        }

        private static int PatchRestriction(Harmony harmony, Assembly muAssembly, string typeName, string postfixName)
        {
            Type type = muAssembly.GetType(typeName, throwOnError: false);
            MethodInfo canAdd = type != null ? AccessTools.Method(type, "CanAdd") : null;
            if (canAdd == null)
            {
                return 0;
            }

            harmony.Patch(canAdd, postfix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), postfixName));
            return 1;
        }

        public static bool HasUpgradableComp(Pawn pawn)
        {
            List<ThingComp> comps = pawn?.AllComps;
            if (comps == null)
            {
                return false;
            }

            for (int i = 0; i < comps.Count; i++)
            {
                ThingComp comp = comps[i];
                if (comp == null)
                {
                    continue;
                }

                Type compType = comp.GetType();
                if ((muCompUpgradableType != null && muCompUpgradableType.IsAssignableFrom(compType))
                    || string.Equals(compType.FullName, "MU.CompUpgradableMechanoid", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public static void UpgraderCanAcceptPawnPostfix(ThingWithComps __instance, [HarmonyArgument(0)] Pawn selPawn, ref AcceptanceReport __result)
        {
            if (__result.Accepted || selPawn == null || !PersonaUtility.IsPersonaPawn(selPawn) || !HasUpgradableComp(selPawn))
            {
                return;
            }

            CompPowerTrader power = GetPowerTrader(__instance);
            if (power != null && !power.PowerOn)
            {
                __result = "CannotUseNoPower".Translate();
                return;
            }

            if (!IsPlayerControlledPersona(selPawn))
            {
                __result = false;
                return;
            }

            Pawn occupant = GetUpgraderOccupant(__instance);
            Pawn selected = GetUpgraderSelectedPawn(__instance);
            if (occupant != null || (selected != null && selected != selPawn))
            {
                __result = false;
                return;
            }

            __result = true;
        }

        public static bool FilterUncontrolledOccupantEject(bool shouldEject, ThingWithComps upgrader)
        {
            if (!shouldEject || upgrader == null)
            {
                return shouldEject;
            }

            return !IsPlayerControlledPersona(GetUpgraderOccupant(upgrader));
        }

        public static IEnumerable<CodeInstruction> UpgraderTickIntervalTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            MethodInfo overseerGetter = AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.OverseerSubject));
            MethodInfo filterMethod = AccessTools.Method(typeof(HarmonyPatches_ModCompat), nameof(FilterUncontrolledOccupantEject));

            bool seenOverseerCheck = false;
            bool injected = false;

            for (int i = 0; i < list.Count; i++)
            {
                CodeInstruction instr = list[i];
                yield return instr;

                if (!injected && overseerGetter != null && instr.Calls(overseerGetter))
                {
                    seenOverseerCheck = true;
                    continue;
                }

                if (seenOverseerCheck && !injected && instr.IsLdloc())
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, filterMethod);
                    injected = true;
                }
            }
        }

        public static void EnterUpgraderAppliesIntPostfix([HarmonyArgument(0)] FloatMenuContext context, ref bool __result)
        {
            if (!__result && context?.FirstSelectedPawn != null)
            {
                Pawn pawn = context.FirstSelectedPawn;
                if (PersonaUtility.IsPersonaPawn(pawn) && HasUpgradableComp(pawn))
                {
                    __result = true;
                }
            }
        }

        public static void UpgradeRestrictionIsWorkerPostfix(object __instance, [HarmonyArgument(0)] ThingDef t, ref AcceptanceReport __result)
        {
            if (!PersonaUtility.TryGetTierExtension(t, out _))
            {
                return;
            }

            bool invert = GetBoolField(__instance, "invert");
            __result = invert ? (AcceptanceReport)"MU_CannotAdd_IsWorker".Translate() : AcceptanceReport.WasAccepted;
        }

        public static void UpgradeRestrictionWorkTypePostfix(object __instance, [HarmonyArgument(0)] ThingDef t, ref AcceptanceReport __result)
        {
            if (!PersonaUtility.TryGetTierExtension(t, out PersonaTierExtension ext))
            {
                return;
            }

            WorkTypeDef workType = GetFieldValue<WorkTypeDef>(__instance, "workType");
            bool invert = GetBoolField(__instance, "invert");
            bool allowed = workType != null && PersonaUtility.IsWorkTypeAllowed(ext, workType);
            __result = ResolveWorkTypeRestrictionReport(allowed, invert);
        }

        public static void UpgradeRestrictionWorkTypeAnyPostfix(object __instance, [HarmonyArgument(0)] ThingDef t, ref AcceptanceReport __result)
        {
            if (!PersonaUtility.TryGetTierExtension(t, out PersonaTierExtension ext))
            {
                return;
            }

            List<WorkTypeDef> workTypes = GetFieldValue<List<WorkTypeDef>>(__instance, "workTypes");
            bool invert = GetBoolField(__instance, "invert");
            bool anyAllowed = false;
            if (workTypes != null)
            {
                for (int i = 0; i < workTypes.Count; i++)
                {
                    if (PersonaUtility.IsWorkTypeAllowed(ext, workTypes[i]))
                    {
                        anyAllowed = true;
                        break;
                    }
                }
            }

            __result = ResolveWorkTypeRestrictionReport(anyAllowed, invert);
        }

        private static AcceptanceReport ResolveWorkTypeRestrictionReport(bool allowed, bool invert)
        {
            if (!allowed && !invert)
            {
                return "MU_CannotAdd_NoRequiredWorkType".Translate();
            }

            if (allowed && invert)
            {
                return "MU_CannotAdd_HaveConflictingWorkType".Translate();
            }

            return AcceptanceReport.WasAccepted;
        }

        private static bool IsPlayerControlledPersona(Pawn pawn)
        {
            if (pawn == null || !PersonaUtility.IsPersonaPawn(pawn))
            {
                return false;
            }

            if (Current.Game?.World?.factionManager != null)
            {
                return pawn.Faction == Faction.OfPlayer && !pawn.IsQuestLodger();
            }

            return pawn.Faction == null || pawn.Faction.IsPlayer;
        }

        private static CompPowerTrader GetPowerTrader(ThingWithComps building)
        {
            List<ThingComp> comps = building?.AllComps;
            if (comps == null)
            {
                return null;
            }

            for (int i = 0; i < comps.Count; i++)
            {
                if (comps[i] is CompPowerTrader power)
                {
                    return power;
                }
            }

            return null;
        }

        private static Pawn GetUpgraderOccupant(ThingWithComps upgrader)
        {
            if (upgrader == null)
            {
                return null;
            }

            if (muUpgraderOccupantProp != null && muUpgraderOccupantProp.DeclaringType.IsAssignableFrom(upgrader.GetType()))
            {
                return muUpgraderOccupantProp.GetValue(upgrader) as Pawn;
            }

            return AccessTools.Property(upgrader.GetType(), "Occupant")?.GetValue(upgrader) as Pawn;
        }

        private static Pawn GetUpgraderSelectedPawn(ThingWithComps upgrader)
        {
            if (upgrader == null)
            {
                return null;
            }

            if (muUpgraderSelectedPawnProp != null && muUpgraderSelectedPawnProp.DeclaringType.IsAssignableFrom(upgrader.GetType()))
            {
                return muUpgraderSelectedPawnProp.GetValue(upgrader) as Pawn;
            }

            return AccessTools.Property(upgrader.GetType(), "SelectedPawn")?.GetValue(upgrader) as Pawn;
        }

        private static bool GetBoolField(object instance, string fieldName)
        {
            if (instance == null)
            {
                return false;
            }

            FieldInfo field = AccessTools.Field(instance.GetType(), fieldName);
            return field != null && field.FieldType == typeof(bool) && (bool)field.GetValue(instance);
        }

        private static T GetFieldValue<T>(object instance, string fieldName) where T : class
        {
            if (instance == null)
            {
                return null;
            }

            return AccessTools.Field(instance.GetType(), fieldName)?.GetValue(instance) as T;
        }
    }
}
