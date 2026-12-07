using System;
using System.Collections.Generic;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using PeskyPersonae.Production;
using RimWorld;
using Verse;
using Verse.AI;

namespace PeskyPersonae.Health
{
    public class PersonaSurgeryExtension : DefModExtension
    {
    }

    public static class PersonaRepairUtility
    {
        public const float UrgentRepairHealthThreshold = 0.85f;
        public const float UrgentRepairInjuryDamageThreshold = 15f;

        public static bool NeedsMechanicalRepair(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || !PersonaUtility.IsPersonaPawn(pawn))
            {
                return false;
            }

            List<Hediff> hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs == null || hediffs.Count == 0)
            {
                return false;
            }

            return GetFirstRepairableInjury(pawn) != null;
        }

        public static bool NeedsUrgentMechanicalRepair(Pawn pawn)
        {
            if (!NeedsMechanicalRepair(pawn))
            {
                return false;
            }

            if (pawn.Downed)
            {
                return true;
            }

            PersonaRepairKitExtension cfg = PersonaProductionMath.GetRepairConfig();
            SummaryHealthHandler summary = pawn.health?.summaryHealth;
            if (summary != null && pawn.RaceProps?.body != null && summary.SummaryHealthPercent <= cfg.urgentHealthThreshold)
            {
                return true;
            }

            List<Hediff> hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                return false;
            }

            float totalInjury = 0f;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is Hediff_Injury injury && injury.Severity > 0f)
                {
                    totalInjury += injury.Severity;
                    if (totalInjury >= cfg.urgentInjuryDamageThreshold)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool CanSelfRepair(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Downed || pawn.Drafted)
            {
                return false;
            }

            if (pawn.mindState?.mentalStateHandler != null && pawn.InAggroMentalState)
            {
                return false;
            }

            if (pawn.Spawned && pawn.IsBurning())
            {
                return false;
            }

            if (!PersonaUtility.IsPersonaPawn(pawn))
            {
                return false;
            }

            if (pawn.playerSettings != null && !pawn.playerSettings.selfTend)
            {
                return false;
            }

            PawnCapacitiesHandler caps = pawn.health?.capacities;
            if (caps != null && PawnCapacityDefOf.Manipulation != null && !caps.CapableOf(PawnCapacityDefOf.Manipulation))
            {
                return false;
            }

            return true;
        }

        public static bool HasRepairCredit(Pawn target)
        {
            CompPersonaFrame comp = target?.TryGetComp<CompPersonaFrame>();
            return comp != null && comp.repairMaterialCredit > 0.001f;
        }

        public static Thing FindInventoryRepairKit(Pawn pawn)
        {
            ThingOwner<Thing> container = pawn?.inventory?.innerContainer;
            if (container == null || PersonaDefOf.PP_RepairKit == null)
            {
                return null;
            }

            for (int i = 0; i < container.Count; i++)
            {
                Thing item = container[i];
                if (item != null && item.def == PersonaDefOf.PP_RepairKit && item.stackCount > 0)
                {
                    return item;
                }
            }

            return null;
        }

        public static Thing FindRepairKit(Pawn pawn, bool forced = false)
        {
            if (PersonaDefOf.PP_RepairKit == null)
            {
                return null;
            }

            Thing invKit = FindInventoryRepairKit(pawn);
            if (invKit != null)
            {
                return invKit;
            }

            if (pawn?.Map == null)
            {
                return null;
            }

            return GenClosest.ClosestThingReachable(
                pawn.Position,
                pawn.Map,
                ThingRequest.ForDef(PersonaDefOf.PP_RepairKit),
                PathEndMode.ClosestTouch,
                TraverseParms.For(pawn),
                validator: item => (forced || !item.IsForbidden(pawn)) && pawn.CanReserve(item, 1, 1, null, forced));
        }

        public static bool HasRepairSuppliesAvailable(Pawn repairer, Pawn target, bool forced = false)
        {
            if (repairer == null || target == null)
            {
                return false;
            }

            bool hasInjuries = GetFirstRepairableInjury(target) != null;
            if (!hasInjuries)
            {
                return false;
            }

            if (HasRepairCredit(target))
            {
                return true;
            }

            return FindRepairKit(repairer, forced) != null;
        }

        public static bool HasSelfRepairWorkNow(Pawn pawn)
        {
            if (!CanSelfRepair(pawn) || !NeedsMechanicalRepair(pawn))
            {
                return false;
            }

            return HasRepairSuppliesAvailable(pawn, pawn, forced: false);
        }

        public static Job MakeRepairJob(Pawn repairer, Pawn target, bool forced = false)
        {
            if (repairer == null || target == null || PersonaDefOf.PP_RepairPersona == null)
            {
                return null;
            }

            bool hasInjuries = GetFirstRepairableInjury(target) != null;
            if (!hasInjuries)
            {
                return null;
            }

            bool hasCredit = HasRepairCredit(target);
            Thing kit = FindRepairKit(repairer, forced);
            if (!hasCredit && kit == null)
            {
                return null;
            }

            bool kitInInventory = kit != null && kit.holdingOwner == repairer.inventory?.innerContainer;
            Job job = (kit != null && !kitInInventory)
                ? JobMaker.MakeJob(PersonaDefOf.PP_RepairPersona, target, kit)
                : JobMaker.MakeJob(PersonaDefOf.PP_RepairPersona, target);
            job.count = (kit != null && !kitInInventory) ? 1 : 0;
            return job;
        }

        public static Hediff_Injury GetFirstRepairableInjury(Pawn pawn)
        {
            List<Hediff> hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                return null;
            }

            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is Hediff_Injury injury && injury.Severity > 0f)
                {
                    return injury;
                }
            }

            return null;
        }

        public static Hediff_MissingPart GetFirstRestorableMissingPart(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null)
            {
                return null;
            }

            List<Hediff> hediffs = hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (!(hediffs[i] is Hediff_MissingPart missing) || missing.Part == null)
                {
                    continue;
                }

                if (missing.Part.def?.defName == "Brain"
                    || (missing.Part.def?.tags != null && missing.Part.def.tags.Contains(BodyPartTagDefOf.ConsciousnessSource)))
                {
                    continue;
                }

                if (missing.Part.parent != null && hediffSet.PartIsMissing(missing.Part.parent))
                {
                    continue;
                }

                return missing;
            }

            return null;
        }

        public static void DrainBatteryForRepair(Pawn target, float batteryFraction)
        {
            if (target == null || batteryFraction <= 0f)
            {
                return;
            }

            Need_PersonaPower power = target.needs?.TryGetNeed<Need_PersonaPower>();
            if (power == null)
            {
                return;
            }

            float next = power.CurLevel - batteryFraction;
            power.CurLevel = next < 0f ? 0f : next;
            power.UpdatePowerHediffs(target.TryGetComp<CompPersonaFrame>());
        }

        public static float ConsumeRepairResources(Pawn target, float requestedHp)
        {
            if (target == null || requestedHp <= 0f)
            {
                return 0f;
            }

            float appliedHp = requestedHp;
            CompPersonaFrame comp = target.TryGetComp<CompPersonaFrame>();
            if (comp != null)
            {
                if (comp.repairMaterialCredit <= 0.001f)
                {
                    return 0f;
                }

                if (appliedHp > comp.repairMaterialCredit)
                {
                    appliedHp = comp.repairMaterialCredit;
                }

                comp.repairMaterialCredit = Math.Max(0f, comp.repairMaterialCredit - appliedHp);
            }

            DrainBatteryForRepair(target, PersonaProductionMath.ComputeRepairBatteryDrain(appliedHp));
            return appliedHp;
        }

        public static bool ApplyInjuryRepairTick(Pawn target, Pawn repairer, bool hasRepairKit)
        {
            Hediff_Injury injury = GetFirstRepairableInjury(target);
            if (injury == null)
            {
                return false;
            }

            float skill = repairer?.skills?.GetSkill(SkillDefOf.Crafting)?.Level ?? 4f;
            bool selfRepair = repairer != null && repairer == target;
            float heal = PersonaProductionMath.ComputeRepairAmountPerTick(skill, hasRepairKit, selfRepair);
            float requestedHp = Math.Min(heal, injury.Severity);
            float actualHealed = ConsumeRepairResources(target, requestedHp);
            if (actualHealed <= 0f)
            {
                return false;
            }

            injury.Heal(actualHealed);
            return true;
        }

        public static bool RestoreOneMissingPart(Pawn target)
        {
            Hediff_MissingPart missing = GetFirstRestorableMissingPart(target);
            if (missing?.Part == null)
            {
                return false;
            }

            target.health.RestorePart(missing.Part, null, checkStateChange: true);
            DrainBatteryForRepair(target, PersonaProductionMath.MissingPartBatteryDrain);
            return true;
        }
    }

    public class WorkGiver_RepairPersona : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override Danger MaxPathDanger(Pawn pawn) => Danger.Some;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            if (pawn?.Map == null)
            {
                yield break;
            }

            List<Pawn> colonists = pawn.Map.mapPawns.FreeColonistsSpawned;
            for (int i = 0; i < colonists.Count; i++)
            {
                Pawn candidate = colonists[i];
                if (!PersonaRepairUtility.NeedsMechanicalRepair(candidate))
                {
                    continue;
                }

                if (candidate == pawn && !PersonaRepairUtility.CanSelfRepair(pawn))
                {
                    continue;
                }

                yield return candidate;
            }
        }

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Pawn target) || !PersonaRepairUtility.NeedsMechanicalRepair(target))
            {
                return false;
            }

            if (target.IsBurning())
            {
                return false;
            }

            if (target == pawn)
            {
                if (!forced && !PersonaRepairUtility.CanSelfRepair(pawn))
                {
                    return false;
                }

                if (!pawn.CanReserve(target, 1, -1, null, forced))
                {
                    return false;
                }
            }
            else
            {
                if (target.IsForbidden(pawn))
                {
                    return false;
                }

                if (!pawn.CanReserveAndReach(target, PathEndMode.Touch, MaxPathDanger(pawn), 1, -1, null, forced))
                {
                    return false;
                }
            }

            return PersonaRepairUtility.HasRepairSuppliesAvailable(pawn, target, forced);
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            return t is Pawn target ? PersonaRepairUtility.MakeRepairJob(pawn, target, forced) : null;
        }
    }

    public class WorkGiver_RepairPersonaEmergency : WorkGiver_RepairPersona
    {
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            return t is Pawn target
                && PersonaRepairUtility.NeedsUrgentMechanicalRepair(target)
                && base.HasJobOnThing(pawn, t, forced);
        }
    }

    public class JobGiver_PersonaSelfRepair : ThinkNode_JobGiver
    {
        public bool urgentOnly;
        public float urgentPriority = 9.55f;
        public float normalPriority = 9.2f;

        public override ThinkNode DeepCopy(bool resolve = true)
        {
            var copy = (JobGiver_PersonaSelfRepair)base.DeepCopy(resolve);
            copy.urgentOnly = urgentOnly;
            copy.urgentPriority = urgentPriority;
            copy.normalPriority = normalPriority;
            return copy;
        }

        public override float GetPriority(Pawn pawn)
        {
            if (!PersonaRepairUtility.HasSelfRepairWorkNow(pawn))
            {
                return 0f;
            }

            if (PersonaRepairUtility.NeedsUrgentMechanicalRepair(pawn))
            {
                return urgentPriority;
            }

            return urgentOnly ? 0f : normalPriority;
        }

        public static bool ShouldInterruptCurrentJobForSelfRepair(Pawn pawn)
        {
            return pawn != null
                && pawn.Spawned
                && PersonaRepairUtility.HasSelfRepairWorkNow(pawn)
                && pawn.CanReserve(pawn);
        }

        protected override Job TryGiveJob(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned || PersonaDefOf.PP_RepairPersona == null || !PersonaRepairUtility.CanSelfRepair(pawn))
            {
                return null;
            }

            bool needsRepair = urgentOnly
                ? PersonaRepairUtility.NeedsUrgentMechanicalRepair(pawn)
                : PersonaRepairUtility.NeedsMechanicalRepair(pawn);
            if (!needsRepair || !pawn.CanReserve(pawn))
            {
                return null;
            }

            return PersonaRepairUtility.MakeRepairJob(pawn, pawn, forced: false);
        }
    }

    public class JobDriver_RepairPersona : JobDriver
    {
        private const TargetIndex TargetPawnInd = TargetIndex.A;
        private const TargetIndex KitInd = TargetIndex.B;
        public const int MissingPartWorkTicks = 720;

        private int partWorkProgress;

        private Pawn TargetPersona => job.GetTarget(TargetPawnInd).Pawn;

        private Thing RepairKit => job.GetTarget(KitInd).Thing;

        private bool CarryingRepairKit => pawn.carryTracker?.CarriedThing != null
            && pawn.carryTracker.CarriedThing.def == PersonaDefOf.PP_RepairKit;

        private bool HasUsableRepairKit => CarryingRepairKit || PersonaRepairUtility.FindInventoryRepairKit(pawn) != null;

        public override string GetReport()
        {
            if (TargetPersona == pawn)
            {
                return "PP_SelfRepairReport".Translate();
            }

            return base.GetReport();
        }

        public override bool IsContinuation(Job j)
        {
            return j != null && j.def == PersonaDefOf.PP_RepairPersona && j.targetA == job.targetA;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref partWorkProgress, "partWorkProgress", 0);
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(job.GetTarget(TargetPawnInd), job, 1, -1, null, errorOnFailed))
            {
                return false;
            }

            Thing kit = RepairKit;
            if (kit != null && !pawn.Reserve(kit, job, 1, 1, null, errorOnFailed))
            {
                return false;
            }

            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetPawnInd);
            this.FailOn(() => TargetPersona == null || TargetPersona.Dead);

            Toil repair = ToilMaker.MakeToil("RepairPersona");
            Toil checkGotoTarget = Toils_Jump.JumpIf(repair, () => TargetPersona == pawn);
            Toil gotoTarget = Toils_Goto.GotoThing(TargetPawnInd, PathEndMode.Touch);

            yield return Toils_Jump.JumpIf(checkGotoTarget, () => RepairKit == null || CarryingRepairKit);
            yield return Toils_Goto.GotoThing(KitInd, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(KitInd);
            yield return Toils_Haul.StartCarryThing(KitInd);
            yield return checkGotoTarget;
            yield return gotoTarget;

            repair.initAction = () =>
            {
                pawn.pather?.StopDead();
            };
            repair.tickAction = () =>
            {
                Pawn target = TargetPersona;
                if (target == null || target.Dead)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                if (target == pawn && (pawn.Downed || !PersonaRepairUtility.CanSelfRepair(pawn)))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                if (target != pawn)
                {
                    pawn.rotationTracker.FaceTarget(target);
                }

                PersonaRepairKitExtension cfg = PersonaProductionMath.GetRepairConfig();
                pawn.skills?.Learn(SkillDefOf.Crafting, cfg.craftingXpPerTick);

                if (PersonaRepairUtility.GetFirstRepairableInjury(target) != null)
                {
                    CompPersonaFrame comp = target.TryGetComp<CompPersonaFrame>();
                    if (comp != null && comp.repairMaterialCredit <= 0.001f)
                    {
                        if (!TryConsumeOneRepairKit())
                        {
                            EndJobWith(JobCondition.Incompletable);
                            return;
                        }

                        comp.repairMaterialCredit += cfg.hpBudget;
                    }

                    if (PersonaRepairUtility.ApplyInjuryRepairTick(target, pawn, hasRepairKit: true))
                    {
                        return;
                    }
                }

                ReadyForNextToil();
            };
            repair.WithEffect(EffecterDefOf.MechRepairing, TargetPawnInd);
            repair.AddFinishAction(() =>
            {
                if (CarryingRepairKit && pawn.Map != null)
                {
                    pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _);
                }
            });
            repair.defaultCompleteMode = ToilCompleteMode.Never;
            repair.activeSkill = () => SkillDefOf.Crafting;
            yield return repair;
        }

        private bool TryConsumeOneRepairKit()
        {
            Thing carried = pawn.carryTracker?.CarriedThing;
            if (carried != null && carried.def == PersonaDefOf.PP_RepairKit)
            {
                if (carried.stackCount > 1)
                {
                    carried.SplitOff(1).Destroy(DestroyMode.Vanish);
                }
                else
                {
                    pawn.carryTracker.DestroyCarriedThing();
                }

                return true;
            }

            Thing invKit = PersonaRepairUtility.FindInventoryRepairKit(pawn);
            if (invKit != null)
            {
                if (invKit.stackCount > 1)
                {
                    invKit.stackCount--;
                }
                else
                {
                    invKit.Destroy(DestroyMode.Vanish);
                }

                return true;
            }

            return false;
        }
    }
}
