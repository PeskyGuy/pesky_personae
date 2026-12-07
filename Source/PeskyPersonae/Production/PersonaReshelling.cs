using System.Collections.Generic;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using RimWorld;
using Verse;
using Verse.Sound;

namespace PeskyPersonae.Production
{
    public class PersonaReshellExtension : DefModExtension
    {
        // Target chassis frame tier (2-4) for frame re-shelling bills; 0 for core-only upgrades.
        public int targetFrameTier = 0;

        // Required current core tier (1-3) for core upgrade bills; 0 for frame re-shelling bills.
        public int requiredCoreTier = 0;

        // Target core tier (2-4) for core upgrade bills; 0 for frame re-shelling bills.
        public int targetCoreTier = 0;

        public bool IsFrameReshell => targetFrameTier >= 2 && targetFrameTier <= 4 && targetCoreTier == 0;

        public bool IsCoreUpgrade => requiredCoreTier >= 1 && requiredCoreTier <= 3 && targetCoreTier == requiredCoreTier + 1;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
            {
                yield return err;
            }

            if (targetFrameTier != 0 && (targetFrameTier < 2 || targetFrameTier > 4))
            {
                yield return $"PersonaReshellExtension targetFrameTier ({targetFrameTier}) must be 0 or between 2 and 4.";
            }

            if (targetCoreTier != 0 && (targetCoreTier < 2 || targetCoreTier > 4))
            {
                yield return $"PersonaReshellExtension targetCoreTier ({targetCoreTier}) must be 0 or between 2 and 4.";
            }

            if (requiredCoreTier != 0 && (requiredCoreTier < 1 || requiredCoreTier > 3))
            {
                yield return $"PersonaReshellExtension requiredCoreTier ({requiredCoreTier}) must be 0 or between 1 and 3.";
            }

            if (targetCoreTier != 0 && requiredCoreTier != targetCoreTier - 1)
            {
                yield return $"PersonaReshellExtension core upgrade requires requiredCoreTier ({requiredCoreTier}) == targetCoreTier - 1 ({targetCoreTier - 1}).";
            }

            if (!IsFrameReshell && !IsCoreUpgrade)
            {
                yield return "PersonaReshellExtension must configure either a valid frame re-shell (targetFrameTier 2-4) or core upgrade (requiredCoreTier 1-3 -> targetCoreTier).";
            }
        }
    }

    public static class PersonaReshellUtility
    {
        public static bool CanReshellFrame(Pawn pawn, int targetFrameTier)
        {
            if (pawn == null || (pawn.health != null && pawn.Dead) || targetFrameTier < 2 || targetFrameTier > 4)
            {
                return false;
            }

            if (!PersonaUtility.TryGetTierExtension(pawn, out PersonaTierExtension frameExt))
            {
                return false;
            }

            if ((int)frameExt.TierKind >= targetFrameTier)
            {
                return false;
            }

            CompPersonaFrame frameComp = pawn.TryGetComp<CompPersonaFrame>();
            if (frameComp != null && frameComp.coreExtracted)
            {
                return false;
            }

            if (pawn.RaceProps?.body != null && pawn.health?.hediffSet != null && pawn.health.hediffSet.GetBrain() == null)
            {
                return false;
            }

            return true;
        }

        public static bool CanUpgradeCoreInPlace(Pawn pawn, int requiredCoreTier, int targetCoreTier)
        {
            if (pawn == null || (pawn.health != null && pawn.Dead) || requiredCoreTier < 1 || requiredCoreTier > 3 || targetCoreTier != requiredCoreTier + 1)
            {
                return false;
            }

            if (!PersonaUtility.TryGetTierExtension(pawn, out PersonaTierExtension frameExt))
            {
                return false;
            }

            if ((int)frameExt.TierKind < targetCoreTier)
            {
                return false;
            }

            if (!PersonaUtility.TryGetCoreTier(pawn, out int currentCoreTier) || currentCoreTier != requiredCoreTier)
            {
                return false;
            }

            CompPersonaFrame frameComp = pawn.TryGetComp<CompPersonaFrame>();
            if (frameComp != null && frameComp.coreExtracted)
            {
                return false;
            }

            if (pawn.RaceProps?.body != null && pawn.health?.hediffSet != null && pawn.health.hediffSet.GetBrain() == null)
            {
                return false;
            }

            return true;
        }

        public static bool TryReshellPawn(Pawn pawn, int targetFrameTier, out int oldFrameTier)
        {
            oldFrameTier = 0;
            if (!CanReshellFrame(pawn, targetFrameTier))
            {
                return false;
            }

            if (!PersonaUtility.TryGetTierExtension(pawn, out PersonaTierExtension oldFrameExt))
            {
                return false;
            }

            oldFrameTier = (int)oldFrameExt.TierKind;
            int preservedCoreTier = PersonaUtility.TryGetCoreTier(pawn, out int resolvedCoreTier)
                ? resolvedCoreTier
                : oldFrameTier;

            ThingDef targetFrameDef = PersonaUtility.GetFrameRaceForTier(targetFrameTier);
            if (targetFrameDef == null)
            {
                return false;
            }

            PawnKindDef targetKindDef = PersonaUtility.GetPawnKindForTier(targetFrameTier);

            bool spawned = pawn.Spawned;
            Map map = pawn.Map;
            if (spawned && map != null)
            {
                RegionListersUpdater.DeregisterInRegions(pawn, map);
                map.listerThings.Remove(pawn);
            }

            pawn.def = targetFrameDef;
            if (targetKindDef != null)
            {
                pawn.kindDef = targetKindDef;
            }

            if (spawned && map != null)
            {
                map.listerThings.Add(pawn);
                RegionListersUpdater.RegisterInRegions(pawn, map);
            }

            PersonaUtility.SyncFrameHardwareGenes(pawn, targetFrameTier);
            PersonaUtility.SyncInstalledCoreState(pawn, preservedCoreTier);
            ClearHullDamagePreserveImplants(pawn);

            CompPersonaFrame comp = pawn.TryGetComp<CompPersonaFrame>();
            if (comp != null)
            {
                comp.nextWorkScanTick = 0;
                comp.nextApparelCheckTick = 0;
                comp.EnsureMechanicalHeadAndStyle();
            }

            Need_PersonaPower power = pawn.needs?.TryGetNeed<Need_PersonaPower>();
            if (power != null)
            {
                power.CurLevelPercentage = 1f;
                power.UpdatePowerHediffs(comp);
            }

            RefreshPawnAfterFrameOrCoreChange(pawn, refreshRenderTree: true);

            if (spawned && map != null)
            {
                SpawnOldChassisSalvage(oldFrameTier, map, pawn.Position);
            }

            return true;
        }

        public static bool TryUpgradeCoreInPlace(Pawn pawn, int requiredCoreTier, int targetCoreTier)
        {
            if (!CanUpgradeCoreInPlace(pawn, requiredCoreTier, targetCoreTier))
            {
                return false;
            }

            PersonaUtility.SyncInstalledCoreState(pawn, targetCoreTier);

            if (pawn.story != null && PersonaUtility.IsColonyBuiltAdulthood(pawn.story.Adulthood?.defName))
            {
                BackstoryDef upgradedAdult = PersonaUtility.GetColonyAdulthoodForTier((PersonaTierKind)targetCoreTier);
                if (upgradedAdult != null)
                {
                    pawn.story.Adulthood = upgradedAdult;
                }
            }

            CompPersonaFrame comp = pawn.TryGetComp<CompPersonaFrame>();
            if (comp != null)
            {
                comp.isForeignCore = false;
                comp.nextWorkScanTick = 0;
                comp.nextApparelCheckTick = 0;
            }

            if (Current.Game != null)
            {
                pawn.relations ??= new Pawn_RelationsTracker(pawn);
                pawn.interactions ??= new Pawn_InteractionsTracker(pawn);
            }

            RefreshPawnAfterFrameOrCoreChange(pawn, refreshRenderTree: false);
            return true;
        }

        public static int ClearHullDamagePreserveImplants(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            List<Hediff> hediffs = hediffSet?.hediffs;
            if (hediffs == null || hediffs.Count == 0)
            {
                return 0;
            }

            int removed = 0;
            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                Hediff hediff = hediffs[i];
                if (hediff is Hediff_Injury)
                {
                    hediffs.RemoveAt(i);
                    removed++;
                    continue;
                }

                if (hediff is Hediff_MissingPart missing
                    && missing.Part != null
                    && !hediffSet.HasDirectlyAddedPartFor(missing.Part)
                    && !hediffSet.AncestorHasDirectlyAddedParts(missing.Part))
                {
                    hediffs.RemoveAt(i);
                    removed++;
                }
            }

            if (removed > 0 && pawn.RaceProps?.body != null)
            {
                hediffSet.DirtyCache();
                pawn.health.capacities?.Notify_CapacityLevelsDirty();
                pawn.health.summaryHealth?.Notify_HealthChanged();
            }

            return removed;
        }

        public static List<ThingDefCountClass> GetSalvageForOldFrameTier(int oldFrameTier)
        {
            var result = new List<ThingDefCountClass>();
            ThingDef raceDef = PersonaUtility.GetFrameRaceForTier(oldFrameTier);
            PersonaTierExtension ext = raceDef?.GetModExtension<PersonaTierExtension>();
            if (ext?.reshellSalvageProducts != null && ext.reshellSalvageProducts.Count > 0)
            {
                for (int i = 0; i < ext.reshellSalvageProducts.Count; i++)
                {
                    ThingDefCountClass entry = ext.reshellSalvageProducts[i];
                    if (entry?.thingDef != null && entry.count > 0)
                    {
                        result.Add(new ThingDefCountClass(entry.thingDef, entry.count));
                    }
                }

                return result;
            }

            switch (oldFrameTier)
            {
                case 1:
                    if (ThingDefOf.Steel != null)
                    {
                        result.Add(new ThingDefCountClass(ThingDefOf.Steel, 30));
                    }
                    if (ThingDefOf.ComponentIndustrial != null)
                    {
                        result.Add(new ThingDefCountClass(ThingDefOf.ComponentIndustrial, 1));
                    }
                    break;
                case 2:
                    if (ThingDefOf.Steel != null)
                    {
                        result.Add(new ThingDefCountClass(ThingDefOf.Steel, 35));
                    }
                    if (ThingDefOf.Plasteel != null)
                    {
                        result.Add(new ThingDefCountClass(ThingDefOf.Plasteel, 12));
                    }
                    if (ThingDefOf.ComponentIndustrial != null)
                    {
                        result.Add(new ThingDefCountClass(ThingDefOf.ComponentIndustrial, 2));
                    }
                    break;
                case 3:
                    if (ThingDefOf.Steel != null)
                    {
                        result.Add(new ThingDefCountClass(ThingDefOf.Steel, 30));
                    }
                    if (ThingDefOf.Plasteel != null)
                    {
                        result.Add(new ThingDefCountClass(ThingDefOf.Plasteel, 30));
                    }
                    if (ThingDefOf.ComponentIndustrial != null)
                    {
                        result.Add(new ThingDefCountClass(ThingDefOf.ComponentIndustrial, 2));
                    }
                    if (ThingDefOf.ComponentSpacer != null)
                    {
                        result.Add(new ThingDefCountClass(ThingDefOf.ComponentSpacer, 1));
                    }
                    break;
            }

            return result;
        }

        public static void SpawnOldChassisSalvage(int oldFrameTier, Map map, IntVec3 pos)
        {
            if (map == null || !pos.IsValid)
            {
                return;
            }

            List<ThingDefCountClass> salvage = GetSalvageForOldFrameTier(oldFrameTier);
            for (int i = 0; i < salvage.Count; i++)
            {
                ThingDefCountClass entry = salvage[i];
                if (entry?.thingDef == null || entry.count <= 0)
                {
                    continue;
                }

                int remaining = entry.count;
                while (remaining > 0)
                {
                    Thing item = ThingMaker.MakeThing(entry.thingDef);
                    int stack = remaining > entry.thingDef.stackLimit ? entry.thingDef.stackLimit : remaining;
                    item.stackCount = stack;
                    remaining -= stack;
                    GenPlace.TryPlaceThing(item, pos, map, ThingPlaceMode.Near);
                }
            }
        }

        public static void PruneObsoleteQueuedBills(Pawn pawn, Bill excludingBill)
        {
            BillStack stack = pawn?.BillStack;
            if (stack == null)
            {
                return;
            }

            List<Bill> bills = stack.Bills;
            for (int i = bills.Count - 1; i >= 0; i--)
            {
                Bill queued = bills[i];
                if (queued == null || queued == excludingBill)
                {
                    continue;
                }

                PersonaReshellExtension ext = queued.recipe?.GetModExtension<PersonaReshellExtension>();
                if (ext == null)
                {
                    continue;
                }

                bool stillValid = ext.IsFrameReshell
                    ? CanReshellFrame(pawn, ext.targetFrameTier)
                    : (ext.IsCoreUpgrade && CanUpgradeCoreInPlace(pawn, ext.requiredCoreTier, ext.targetCoreTier));
                if (!stillValid)
                {
                    stack.Delete(queued);
                }
            }
        }

        private static void RefreshPawnAfterFrameOrCoreChange(Pawn pawn, bool refreshRenderTree)
        {
            if (pawn == null)
            {
                return;
            }

            if (Current.Game != null)
            {
                pawn.Notify_DisabledWorkTypesChanged();
                pawn.workSettings?.EnableAndInitializeIfNotAlreadyInitialized();
                PawnComponentsUtility.AddAndRemoveDynamicComponents(pawn);

                if (pawn.health != null)
                {
                    pawn.health.hediffSet?.DirtyCache();
                    pawn.health.capacities?.Notify_CapacityLevelsDirty();
                    pawn.health.summaryHealth?.Notify_HealthChanged();
                    pawn.health.CheckForStateChange(null, null);
                }

                if (refreshRenderTree && pawn.RaceProps != null)
                {
                    pawn.Drawer?.renderer?.renderTree?.SetDirty();
                    pawn.Drawer?.renderer?.SetAllGraphicsDirty();
                }

                PortraitsCache.SetDirty(pawn);
            }
        }
    }

    public class RecipeWorker_ReshellPersona : Recipe_Surgery
    {
        public override bool AvailableOnNow(Thing thing, BodyPartRecord part = null)
        {
            PersonaReshellExtension ext = recipe?.GetModExtension<PersonaReshellExtension>();
            return ext != null
                && ext.IsFrameReshell
                && thing is Pawn pawn
                && PersonaReshellUtility.CanReshellFrame(pawn, ext.targetFrameTier);
        }

        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            PersonaReshellExtension ext = recipe?.GetModExtension<PersonaReshellExtension>();
            if (ext == null || !ext.IsFrameReshell)
            {
                return;
            }

            if (!PersonaReshellUtility.TryReshellPawn(pawn, ext.targetFrameTier, out _))
            {
                return;
            }

            PersonaReshellUtility.PruneObsoleteQueuedBills(pawn, bill);

            if (pawn.Spawned && SoundDefOf.MechChargerStart != null)
            {
                SoundDefOf.MechChargerStart.PlayOneShot(pawn);
            }

            Messages.Message(
                "PP_ReshellCompleted".Translate(pawn.LabelShortCap, pawn.def.label),
                pawn,
                MessageTypeDefOf.PositiveEvent);
        }
    }

    public class RecipeWorker_UpgradePersonaCore : Recipe_Surgery
    {
        public override bool AvailableOnNow(Thing thing, BodyPartRecord part = null)
        {
            PersonaReshellExtension ext = recipe?.GetModExtension<PersonaReshellExtension>();
            return ext != null
                && ext.IsCoreUpgrade
                && thing is Pawn pawn
                && PersonaReshellUtility.CanUpgradeCoreInPlace(pawn, ext.requiredCoreTier, ext.targetCoreTier);
        }

        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            PersonaReshellExtension ext = recipe?.GetModExtension<PersonaReshellExtension>();
            if (ext == null || !ext.IsCoreUpgrade)
            {
                return;
            }

            if (!PersonaReshellUtility.TryUpgradeCoreInPlace(pawn, ext.requiredCoreTier, ext.targetCoreTier))
            {
                return;
            }

            PersonaReshellUtility.PruneObsoleteQueuedBills(pawn, bill);

            if (pawn.Spawned && SoundDefOf.MechChargerStart != null)
            {
                SoundDefOf.MechChargerStart.PlayOneShot(pawn);
            }

            Messages.Message(
                "PP_CoreUpgradeCompleted".Translate(pawn.LabelShortCap, PersonaTierMetrics.GetCoreDisplayName(ext.targetCoreTier)),
                pawn,
                MessageTypeDefOf.PositiveEvent);
        }
    }
}
