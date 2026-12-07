using System;
using System.Collections.Generic;
using PeskyPersonae.Core;
using PeskyPersonae.Production;
using RimWorld;
using Verse;
using Verse.AI;

namespace PeskyPersonae.Needs
{
    public class CompProperties_UseEffectRechargePersonaPower : CompProperties_UseEffect
    {
        public float restoreAmount = PersonaProductionMath.PowerCellRestoreAmount;
        public float maxPowerToUse = 0.98f;

        public CompProperties_UseEffectRechargePersonaPower()
        {
            compClass = typeof(CompUseEffect_RechargePersonaPower);
        }
    }

    public class CompUseEffect_RechargePersonaPower : CompUseEffect
    {
        private CompProperties_UseEffectRechargePersonaPower Props => (CompProperties_UseEffectRechargePersonaPower)props;

        public override AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (!PersonaUtility.IsPersonaPawn(p))
            {
                return "PP_PowerCellOnlyPersona".Translate();
            }

            float maxPower = Props != null && Props.maxPowerToUse > 0f ? Props.maxPowerToUse : 0.98f;
            Need_PersonaPower power = p.needs?.TryGetNeed<Need_PersonaPower>();
            if (power == null || power.CurLevel >= maxPower)
            {
                return "PP_PowerCellAlreadyFull".Translate();
            }

            return true;
        }

        public override void DoEffect(Pawn usedBy)
        {
            base.DoEffect(usedBy);
            Need_PersonaPower power = usedBy?.needs?.TryGetNeed<Need_PersonaPower>();
            if (power == null)
            {
                return;
            }

            float restore = Props != null ? Props.restoreAmount : PersonaProductionMath.PowerCellRestoreAmount;
            power.CurLevel = Math.Min(1f, power.CurLevel + restore);
            power.UpdatePowerHediffs(usedBy.TryGetComp<CompPersonaFrame>());
        }
    }

    public class JobDriver_UsePowerCell : JobDriver
    {
        private const TargetIndex CellInd = TargetIndex.A;
        private const int DefaultUseDurationTicks = 90;

        private Thing PowerCell => job.GetTarget(CellInd).Thing;

        private int ResolveUseDurationTicks()
        {
            CompProperties_Usable usableProps = PowerCell?.def?.GetCompProperties<CompProperties_Usable>();
            return usableProps != null && usableProps.useDuration > 0 ? usableProps.useDuration : DefaultUseDurationTicks;
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            Thing cell = PowerCell;
            if (cell == null)
            {
                return false;
            }

            if (cell.ParentHolder == pawn.inventory)
            {
                return true;
            }

            return pawn.Reserve(cell, job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => PowerCell == null || PowerCell.Destroyed);

            Toil useCell = Toils_General.Wait(ResolveUseDurationTicks())
                .WithProgressBarToilDelay(CellInd);

            yield return Toils_Jump.JumpIf(useCell, () => PowerCell?.ParentHolder == pawn.inventory);
            yield return Toils_Goto.GotoThing(CellInd, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(CellInd);
            yield return Toils_Haul.StartCarryThing(CellInd);
            yield return useCell;

            Toil apply = ToilMaker.MakeToil("ApplyPowerCell");
            apply.initAction = () =>
            {
                Thing cell = PowerCell;
                if (cell == null || cell.Destroyed)
                {
                    return;
                }

                CompUseEffect_RechargePersonaPower effect = cell.TryGetComp<CompUseEffect_RechargePersonaPower>();
                if (effect != null)
                {
                    effect.DoEffect(pawn);
                }
                else
                {
                    Need_PersonaPower power = pawn.needs?.TryGetNeed<Need_PersonaPower>();
                    if (power != null)
                    {
                        power.CurLevel = Math.Min(1f, power.CurLevel + PersonaProductionMath.PowerCellRestoreAmount);
                        power.UpdatePowerHediffs(pawn.TryGetComp<CompPersonaFrame>());
                    }
                }

                if (cell.stackCount > 1)
                {
                    cell.SplitOff(1).Destroy(DestroyMode.Vanish);
                }
                else
                {
                    cell.Destroy(DestroyMode.Vanish);
                }
            };
            apply.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return apply;
        }
    }

    public class WorkGiver_CarryDormantPersonaToCharger : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.ClosestTouch;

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
                if (candidate != pawn && NeedsCarryToCharger(candidate))
                {
                    yield return candidate;
                }
            }
        }

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Pawn target) || target == pawn || !NeedsCarryToCharger(target))
            {
                return false;
            }

            if ((!forced && target.IsForbidden(pawn))
                || !pawn.CanReserveAndReach(target, PathEndMode.ClosestTouch, Danger.Deadly, 1, -1, null, forced))
            {
                return false;
            }

            Danger maxDanger = forced ? Danger.Deadly : Danger.Some;
            return PersonaChargerUtility.TryFindChargerFor(target, pawn, out _, out _, forced, maxDanger);
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Pawn target) || PersonaDefOf.PP_CarryToCharger == null)
            {
                return null;
            }

            Danger maxDanger = forced ? Danger.Deadly : Danger.Some;
            if (!PersonaChargerUtility.TryFindChargerFor(target, pawn, out Building_PersonaCharger charger, out IntVec3 cell, forced, maxDanger))
            {
                return null;
            }

            Job job = JobMaker.MakeJob(PersonaDefOf.PP_CarryToCharger, target, charger, cell);
            job.count = 1;
            return job;
        }

        public static bool IsPowerDormant(Pawn candidate)
        {
            if (candidate == null || candidate.Dead || !PersonaUtility.IsPersonaPawn(candidate))
            {
                return false;
            }

            CompPersonaFrame comp = candidate.TryGetComp<CompPersonaFrame>();
            if (comp != null && comp.isPowerDormant)
            {
                return true;
            }

            Need_PersonaPower power = candidate.needs?.TryGetNeed<Need_PersonaPower>();
            if (power != null && power.IsDormant)
            {
                return true;
            }

            return PersonaDefOf.PP_PowerDormancy != null
                && candidate.health?.hediffSet?.HasHediff(PersonaDefOf.PP_PowerDormancy) == true;
        }

        public static bool NeedsCarryToCharger(Pawn candidate)
        {
            if (candidate == null || candidate.Dead || !candidate.Downed || !PersonaUtility.IsPersonaPawn(candidate))
            {
                return false;
            }

            if (candidate.InBed() && HealthAIUtility.ShouldHaveSurgeryDoneNow(candidate))
            {
                return false;
            }

            return IsPowerDormant(candidate) && !PersonaChargerUtility.IsStandingOnPoweredCharger(candidate);
        }
    }

    public class FloatMenuOptionProvider_CarryPersonaToCharger : FloatMenuOptionProvider
    {
        public const float DownedCarryChargeThreshold = 0.95f;

        protected override bool Drafted => true;

        protected override bool Undrafted => true;

        protected override bool Multiselect => false;

        protected override bool RequiresManipulation => true;

        public static bool ShouldOfferCarryToCharger(Pawn clickedPawn)
        {
            if (clickedPawn == null
                || clickedPawn.Dead
                || !clickedPawn.Downed
                || !PersonaUtility.IsPersonaPawn(clickedPawn))
            {
                return false;
            }

            bool isColonyOrGuest = clickedPawn.Faction?.IsPlayer == true
                || clickedPawn.HostFaction?.IsPlayer == true;
            if (!isColonyOrGuest)
            {
                return false;
            }

            if (PersonaChargerUtility.IsStandingOnPoweredCharger(clickedPawn))
            {
                return false;
            }

            if (WorkGiver_CarryDormantPersonaToCharger.IsPowerDormant(clickedPawn))
            {
                return true;
            }

            Need_PersonaPower power = clickedPawn.needs?.TryGetNeed<Need_PersonaPower>();
            float threshold = power != null ? power.Config.downedCarryChargeThreshold : DownedCarryChargeThreshold;
            return power != null && power.CurLevel < threshold;
        }

        protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
        {
            Pawn carrier = context?.FirstSelectedPawn;
            if (carrier == null
                || clickedPawn == null
                || clickedPawn == carrier
                || PersonaDefOf.PP_CarryToCharger == null
                || !ShouldOfferCarryToCharger(clickedPawn))
            {
                return null;
            }

            if (!carrier.CanReach(clickedPawn, PathEndMode.ClosestTouch, Danger.Deadly))
            {
                return new FloatMenuOption(
                    "PP_CannotCarryToCharger".Translate(clickedPawn.Named("PAWN")) + ": " + "NoPath".Translate().CapitalizeFirst(),
                    null);
            }

            bool found = PersonaChargerUtility.TryFindChargerFor(
                    clickedPawn,
                    carrier,
                    out Building_PersonaCharger charger,
                    out IntVec3 cell,
                    ignoreForbidden: false,
                    maxDanger: Danger.Deadly)
                || PersonaChargerUtility.TryFindChargerFor(
                    clickedPawn,
                    carrier,
                    out charger,
                    out cell,
                    ignoreForbidden: true,
                    maxDanger: Danger.Deadly);

            if (!found || charger == null || !cell.IsValid)
            {
                return new FloatMenuOption(
                    "PP_CannotCarryToCharger".Translate(clickedPawn.Named("PAWN")) + ": " + "PP_CannotCarryToChargerNoneAvailable".Translate(),
                    null);
            }

            FloatMenuOption option = new FloatMenuOption(
                "PP_CarryToChargerOrdered".Translate(clickedPawn.Named("PAWN")),
                () =>
                {
                    Job job = JobMaker.MakeJob(PersonaDefOf.PP_CarryToCharger, clickedPawn, charger, cell);
                    job.count = 1;
                    carrier.jobs?.TryTakeOrderedJob(job, JobTag.Misc);
                });

            return FloatMenuUtility.DecoratePrioritizedTask(option, carrier, clickedPawn);
        }
    }

    public class JobDriver_CarryPersonaToCharger : JobDriver
    {
        private const TargetIndex TargetPawnInd = TargetIndex.A;
        private const TargetIndex ChargerInd = TargetIndex.B;
        private const TargetIndex CellInd = TargetIndex.C;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.GetTarget(TargetPawnInd), job, 1, -1, null, errorOnFailed)
                && pawn.Reserve(job.GetTarget(CellInd), job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetPawnInd);
            this.FailOnDespawnedOrNull(ChargerInd);
            this.FailOn(() =>
            {
                if (!(job.GetTarget(ChargerInd).Thing is Building_PersonaCharger charger) || !charger.IsPowered)
                {
                    return true;
                }

                return !job.playerForced && charger.IsForbidden(pawn);
            });

            yield return Toils_Goto.GotoThing(TargetPawnInd, PathEndMode.ClosestTouch)
                .FailOn(() => !(job.GetTarget(TargetPawnInd).Thing is Pawn p) || !p.Downed);
            yield return Toils_Haul.StartCarryThing(TargetPawnInd);
            yield return Toils_Goto.GotoCell(CellInd, PathEndMode.OnCell);
            yield return Toils_Haul.PlaceHauledThingInCell(CellInd, null, storageMode: false);

            Toil kickStartCharge = ToilMaker.MakeToil("KickStartDormantCharge");
            kickStartCharge.initAction = () =>
            {
                if (job.GetTarget(ChargerInd).Thing is Building_PersonaCharger charger
                    && job.GetTarget(TargetPawnInd).Thing is Pawn dropped
                    && charger.IsPowered
                    && dropped.Spawned
                    && !dropped.Dead)
                {
                    charger.ChargePawnTick(dropped, 1);
                }
            };
            kickStartCharge.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return kickStartCharge;
        }
    }
}
