using System;
using PeskyPersonae.Core;
using RimWorld;
using Verse;

namespace PeskyPersonae.Production
{
    public class PersonaRepairKitExtension : DefModExtension
    {
        public float hpBudget = PersonaProductionMath.RepairKitHpBudget;
        public float baseRepairPerTick = PersonaProductionMath.BaseRepairPerTick;
        public float skillSlopePerLevel = 0.08f;
        public float repairKitSpeedMultiplier = PersonaProductionMath.RepairKitSpeedMultiplier;
        public float selfRepairSpeedMultiplier = PersonaProductionMath.SelfRepairSpeedMultiplier;
        public float batteryDrainPerHp = PersonaProductionMath.RepairBatteryDrainPerHp;
        public float missingPartBatteryDrain = PersonaProductionMath.MissingPartBatteryDrain;
        public float urgentHealthThreshold = 0.85f;
        public float urgentInjuryDamageThreshold = 15f;
        public float craftingXpPerTick = 0.05f;
    }

    public static class PersonaProductionMath
    {
        public const float TicksPerDay = 60000f;
        public const float BaseRepairPerTick = 0.018f;
        public const float RepairKitSpeedMultiplier = 1.35f;
        public const float SelfRepairSpeedMultiplier = 0.65f;
        public const float RepairKitHpBudget = 60f;
        public const float RepairBatteryDrainPerHp = 0.005f;
        public const float MissingPartBatteryDrain = 0.12f;
        public const float PowerCellRestoreAmount = 0.50f;

        private static readonly PersonaRepairKitExtension FallbackRepairConfig = new PersonaRepairKitExtension();

        public static PersonaRepairKitExtension GetRepairConfig(ThingDef repairKitDef = null)
        {
            ThingDef resolved = repairKitDef ?? PersonaDefOf.PP_RepairKit ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_RepairKit");
            return resolved?.GetModExtension<PersonaRepairKitExtension>() ?? FallbackRepairConfig;
        }

        public static float ComputeChargeDeltaPerTick(float chargePerDay)
        {
            if (chargePerDay <= 0f)
            {
                return 0f;
            }
            return chargePerDay / TicksPerDay;
        }

        public static int ComputeWastepacksToEmit(float accumulatedWaste, out float remainder)
        {
            if (accumulatedWaste < 1f)
            {
                remainder = accumulatedWaste < 0f ? 0f : accumulatedWaste;
                return 0;
            }

            int whole = (int)Math.Floor(accumulatedWaste);
            remainder = accumulatedWaste - whole;
            return whole;
        }

        public static float ComputeChargerPowerOutput(float idlePowerDraw, float activePowerDrawPerPawn, int activePawnCount)
        {
            float idle = idlePowerDraw > 0f ? idlePowerDraw : 0f;
            float perPawn = activePowerDrawPerPawn > 0f ? activePowerDrawPerPawn : 0f;
            int users = activePawnCount > 0 ? activePawnCount : 0;
            return -(idle + perPawn * users);
        }

        public static float ComputeRepairAmountPerTick(float craftingSkillLevel, bool usingRepairKit, bool selfRepair = false)
        {
            PersonaRepairKitExtension cfg = GetRepairConfig();
            float skill = craftingSkillLevel < 0f ? 0f : craftingSkillLevel;
            float skillFactor = 1f + (skill * cfg.skillSlopePerLevel);
            float kitFactor = usingRepairKit ? cfg.repairKitSpeedMultiplier : 1f;
            float selfFactor = selfRepair ? cfg.selfRepairSpeedMultiplier : 1f;
            return cfg.baseRepairPerTick * skillFactor * kitFactor * selfFactor;
        }

        public static float ComputeRepairBatteryDrain(float hpRepaired)
        {
            return hpRepaired > 0f ? hpRepaired * GetRepairConfig().batteryDrainPerHp : 0f;
        }
    }

    public static class PersonaWasteUtility
    {
        public static bool ShouldGenerateWastepacks()
        {
            return ModsConfig.BiotechActive
                && PersonaDefOf.Wastepack != null
                && (PersonaMod.Settings == null || PersonaMod.Settings.generateWastepacks);
        }

        public static bool CanStoreWastepacksInContainer(Thing source)
        {
            // CompWasteProducer.ProduceWaste routes through TryGetInnerInteractableThingOwner(),
            // which resolves an IThingHolder parent (such as Building_WorkTableAutonomous) ahead of
            // CompThingContainer and traps wastepacks inside the parent's ingredient container.
            return source is ThingWithComps && !(source is IThingHolder);
        }

        public static int EmitWastepacks(Thing source, int count)
        {
            if (count <= 0 || source == null || !source.Spawned || source.Map == null || !ShouldGenerateWastepacks())
            {
                return 0;
            }

            int remaining = count;
            if (CanStoreWastepacksInContainer(source) && source is ThingWithComps twc)
            {
                CompWasteProducer wasteProducer = twc.TryGetComp<CompWasteProducer>();
                CompThingContainer container = twc.TryGetComp<CompThingContainer>();
                if (wasteProducer != null && container != null && !container.Full)
                {
                    int availableSpace = Math.Max(0, container.Props.stackLimit - container.TotalStackCount);
                    int toStore = Math.Min(remaining, availableSpace);
                    if (toStore > 0)
                    {
                        wasteProducer.ProduceWaste(toStore);
                        remaining -= toStore;
                    }
                }
            }

            if (remaining > 0)
            {
                IntVec3 dropCell = source.def.hasInteractionCell ? source.InteractionCell : source.Position;
                if (!dropCell.InBounds(source.Map))
                {
                    dropCell = source.Position;
                }

                int stackMax = Math.Max(1, PersonaDefOf.Wastepack.stackLimit);
                while (remaining > 0)
                {
                    int batch = Math.Min(remaining, stackMax);
                    Thing waste = ThingMaker.MakeThing(PersonaDefOf.Wastepack);
                    waste.stackCount = batch;
                    GenPlace.TryPlaceThing(waste, dropCell, source.Map, ThingPlaceMode.Near);
                    remaining -= batch;
                }
            }

            return count;
        }
    }
}
