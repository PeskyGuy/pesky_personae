using System.Collections.Generic;
using PeskyPersonae.Core;
using RimWorld;
using Verse;
using Verse.AI;

namespace PeskyPersonae.Needs
{
    public static class PersonaChargerUtility
    {
        public static bool TryFindChargerFor(
            Pawn targetPawn,
            Pawn pathingPawn,
            out Building_PersonaCharger bestCharger,
            out IntVec3 bestCell,
            bool ignoreForbidden = false,
            Danger maxDanger = Danger.Some)
        {
            bestCharger = null;
            bestCell = IntVec3.Invalid;

            Map map = pathingPawn?.Map;
            if (targetPawn == null || pathingPawn == null || map == null)
            {
                return false;
            }

            List<Building_PersonaCharger> chargers = Building_PersonaCharger.GetChargersOnMap(map);
            if (chargers == null || chargers.Count == 0)
            {
                return false;
            }

            float bestScore = float.MaxValue;
            for (int i = 0; i < chargers.Count; i++)
            {
                Building_PersonaCharger charger = chargers[i];
                if (charger == null || (!ignoreForbidden && charger.IsForbidden(pathingPawn)))
                {
                    continue;
                }

                if (!charger.CanAcceptPawn(targetPawn, pathingPawn, ignoreForbidden, out IntVec3 cell, maxDanger))
                {
                    continue;
                }

                float dist = cell.DistanceTo(pathingPawn.Position);
                float rateBonus = charger.ChargerExt.chargePerDay > 3f ? 0.75f : 1f;
                float score = dist * rateBonus;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestCharger = charger;
                    bestCell = cell;
                }
            }

            return bestCharger != null && bestCell.IsValid;
        }

        public static bool IsStandingOnPoweredCharger(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned || pawn.Map == null)
            {
                return false;
            }

            List<Thing> things = pawn.Position.GetThingList(pawn.Map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Building_PersonaCharger charger && charger.IsPowered)
                {
                    return true;
                }
            }

            List<Building_PersonaCharger> chargers = Building_PersonaCharger.GetChargersOnMap(pawn.Map);
            if (chargers != null)
            {
                for (int i = 0; i < chargers.Count; i++)
                {
                    Building_PersonaCharger dock = chargers[i];
                    if (dock != null
                        && dock.IsPowered
                        && dock.def.hasInteractionCell
                        && dock.InteractionCell == pawn.Position)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    public class JobGiver_RechargePersonaPower : ThinkNode_JobGiver
    {
        public const float RechargeSeekThreshold = 0.30f;
        public const float PowerCellFallbackThreshold = 0.25f;
        public const float FullChargeContinueThreshold = 0.995f;

        public bool urgentOnly;

        public override ThinkNode DeepCopy(bool resolve = true)
        {
            var copy = (JobGiver_RechargePersonaPower)base.DeepCopy(resolve);
            copy.urgentOnly = urgentOnly;
            return copy;
        }

        public static bool ShouldRechargeNow(Pawn pawn, Need_PersonaPower power, bool urgentOnly)
        {
            if (pawn == null || power == null)
            {
                return false;
            }

            if (power.CurLevel <= Need_PersonaPower.LowPowerThreshold)
            {
                return true;
            }

            if (urgentOnly)
            {
                return false;
            }

            if (PersonaDefOf.PP_RechargeAtPad != null
                && pawn.CurJobDef == PersonaDefOf.PP_RechargeAtPad
                && power.CurLevel < FullChargeContinueThreshold)
            {
                return true;
            }

            return power.CurLevel <= RechargeSeekThreshold;
        }

        public static bool ShouldEnterLowPowerStandby(Pawn pawn, Need_PersonaPower power, bool urgentOnly)
        {
            if (urgentOnly
                || pawn == null
                || pawn.Dead
                || pawn.Downed
                || pawn.Drafted
                || power == null
                || PersonaDefOf.PP_Standby == null)
            {
                return false;
            }

            return power.IsLowPower && !power.IsDormant;
        }

        public static bool HasAvailableRechargeOption(Pawn pawn, Need_PersonaPower power)
        {
            if (pawn == null || !pawn.Spawned || power == null)
            {
                return false;
            }

            if (PersonaDefOf.PP_RechargeAtPad != null
                && PersonaChargerUtility.TryFindChargerFor(pawn, pawn, out _, out _))
            {
                return true;
            }

            return power.CurLevel <= PowerCellFallbackThreshold
                && PersonaDefOf.PP_PowerCell != null
                && PersonaDefOf.PP_UsePowerCell != null
                && FindPowerCell(pawn) != null;
        }

        public override float GetPriority(Pawn pawn)
        {
            Need_PersonaPower power = pawn?.needs?.TryGetNeed<Need_PersonaPower>();
            if (power == null)
            {
                return 0f;
            }

            if (power.CurLevel <= Need_PersonaPower.LowPowerThreshold)
            {
                return 9.7f;
            }

            return ShouldRechargeNow(pawn, power, urgentOnly) ? 9.5f : 0f;
        }

        protected override Job TryGiveJob(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned || pawn.Downed || pawn.Drafted)
            {
                return null;
            }

            Need_PersonaPower power = pawn.needs?.TryGetNeed<Need_PersonaPower>();
            if (!ShouldRechargeNow(pawn, power, urgentOnly))
            {
                return null;
            }

            if (PersonaDefOf.PP_RechargeAtPad != null
                && pawn.CurJobDef == PersonaDefOf.PP_RechargeAtPad
                && pawn.CurJob?.targetA.Thing is Building_PersonaCharger currentCharger
                && currentCharger.Spawned
                && currentCharger.IsPowered
                && !currentCharger.IsForbidden(pawn))
            {
                return JobMaker.MakeJob(PersonaDefOf.PP_RechargeAtPad, currentCharger, pawn.CurJob.targetB);
            }

            if (PersonaDefOf.PP_RechargeAtPad != null
                && PersonaChargerUtility.TryFindChargerFor(pawn, pawn, out Building_PersonaCharger charger, out IntVec3 cell))
            {
                return JobMaker.MakeJob(PersonaDefOf.PP_RechargeAtPad, charger, cell);
            }

            if (power.CurLevel <= PowerCellFallbackThreshold && PersonaDefOf.PP_PowerCell != null && PersonaDefOf.PP_UsePowerCell != null)
            {
                Thing cellItem = FindPowerCell(pawn);
                if (cellItem != null)
                {
                    Job useJob = JobMaker.MakeJob(PersonaDefOf.PP_UsePowerCell, cellItem);
                    useJob.count = 1;
                    return useJob;
                }
            }

            if (ShouldEnterLowPowerStandby(pawn, power, urgentOnly))
            {
                Job standbyJob = JobMaker.MakeJob(PersonaDefOf.PP_Standby, pawn.Position);
                standbyJob.expiryInterval = 240;
                standbyJob.checkOverrideOnExpire = true;
                return standbyJob;
            }

            return null;
        }

        private static Thing FindPowerCell(Pawn pawn)
        {
            if (pawn.inventory?.innerContainer != null)
            {
                ThingOwner inv = pawn.inventory.innerContainer;
                for (int i = 0; i < inv.Count; i++)
                {
                    if (inv[i].def == PersonaDefOf.PP_PowerCell)
                    {
                        return inv[i];
                    }
                }
            }

            return GenClosest.ClosestThingReachable(
                pawn.Position,
                pawn.Map,
                ThingRequest.ForDef(PersonaDefOf.PP_PowerCell),
                PathEndMode.ClosestTouch,
                TraverseParms.For(pawn),
                validator: t => !t.IsForbidden(pawn) && pawn.CanReserve(t, 1, 1));
        }
    }

    public class JobGiver_PackPowerCell : ThinkNode_JobGiver
    {
        public const int MaxAutoPackedCells = 1;
        public const float MinPowerToPackCell = 0.50f;
        public const int PackCheckCooldownTicks = 2500;
        private const float MaxSearchDistance = 40f;

        public static int CountCarriedPowerCells(Pawn pawn)
        {
            ThingOwner inv = pawn?.inventory?.innerContainer;
            if (inv == null || PersonaDefOf.PP_PowerCell == null)
            {
                return 0;
            }

            int total = 0;
            for (int i = 0; i < inv.Count; i++)
            {
                Thing item = inv[i];
                if (item != null && item.def == PersonaDefOf.PP_PowerCell)
                {
                    total += item.stackCount;
                }
            }

            return total;
        }

        public static bool ShouldPackPowerCell(Pawn pawn, Need_PersonaPower power)
        {
            if (pawn == null
                || !PersonaUtility.IsPersonaPawn(pawn)
                || pawn.Dead
                || pawn.Downed
                || pawn.Drafted
                || PersonaDefOf.PP_PowerCell == null)
            {
                return false;
            }

            if (power == null || power.CurLevel < MinPowerToPackCell)
            {
                return false;
            }

            if (pawn.inventory?.innerContainer == null || CountCarriedPowerCells(pawn) >= MaxAutoPackedCells)
            {
                return false;
            }

            return pawn.RaceProps == null || !MassUtility.IsOverEncumbered(pawn);
        }

        protected override Job TryGiveJob(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned || pawn.Map == null || JobDefOf.TakeInventory == null)
            {
                return null;
            }

            Need_PersonaPower power = pawn.needs?.TryGetNeed<Need_PersonaPower>();
            if (!ShouldPackPowerCell(pawn, power))
            {
                return null;
            }

            CompPersonaFrame comp = pawn.TryGetComp<CompPersonaFrame>();
            int now = Find.TickManager?.TicksGame ?? 0;
            if (comp != null && comp.nextPowerCellPackTick > now)
            {
                return null;
            }

            if (comp != null)
            {
                comp.nextPowerCellPackTick = now + PackCheckCooldownTicks;
            }

            Thing cell = GenClosest.ClosestThingReachable(
                pawn.Position,
                pawn.Map,
                ThingRequest.ForDef(PersonaDefOf.PP_PowerCell),
                PathEndMode.ClosestTouch,
                TraverseParms.For(pawn),
                maxDistance: MaxSearchDistance,
                validator: t => !t.IsForbidden(pawn) && pawn.CanReserve(t, 1, 1));
            if (cell == null)
            {
                return null;
            }

            Job takeJob = JobMaker.MakeJob(JobDefOf.TakeInventory, cell);
            takeJob.count = 1;
            return takeJob;
        }
    }

    public class JobDriver_RechargeAtPad : JobDriver
    {
        private const TargetIndex ChargerInd = TargetIndex.A;
        private const TargetIndex CellInd = TargetIndex.B;
        private const int ChargeBatchTicks = 15;

        private Building_PersonaCharger Charger => job.GetTarget(ChargerInd).Thing as Building_PersonaCharger;

        public override bool IsContinuation(Job j)
        {
            return j != null && j.def == PersonaDefOf.PP_RechargeAtPad && j.targetA == job.targetA;
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.GetTarget(CellInd), job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(ChargerInd);
            this.FailOn(() => Charger == null || !Charger.IsPowered || (!job.playerForced && Charger.IsForbidden(pawn)));

            yield return Toils_Goto.GotoCell(CellInd, PathEndMode.OnCell);

            Need_PersonaPower cachedPower = null;
            CompPersonaFrame cachedComp = null;

            Toil charge = ToilMaker.MakeToil("RechargeAtPad");
            charge.initAction = () =>
            {
                pawn.pather?.StopDead();
                cachedPower = pawn.needs?.TryGetNeed<Need_PersonaPower>();
                cachedComp = pawn.TryGetComp<CompPersonaFrame>();
                if (cachedComp != null)
                {
                    cachedComp.isInStandby = true;
                }

                Charger?.RegisterChargingPawn(pawn, job.GetTarget(CellInd).Cell);
            };
            charge.tickAction = () =>
            {
                if (!pawn.IsHashIntervalTick(ChargeBatchTicks))
                {
                    return;
                }

                Building_PersonaCharger charger = Charger;
                if (charger == null || !charger.IsPowered)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                cachedPower ??= pawn.needs?.TryGetNeed<Need_PersonaPower>();
                if (cachedPower == null || cachedPower.CurLevel >= 0.995f)
                {
                    ReadyForNextToil();
                    return;
                }

                charger.ChargePawnTick(pawn, ChargeBatchTicks, cachedPower, cachedComp);
            };
            charge.AddFinishAction(() =>
            {
                cachedComp ??= pawn.TryGetComp<CompPersonaFrame>();
                if (cachedComp != null)
                {
                    cachedComp.isInStandby = false;
                }

                Charger?.UnregisterChargingPawn(pawn);
            });
            charge.defaultCompleteMode = ToilCompleteMode.Never;
            yield return charge;
        }
    }
}
