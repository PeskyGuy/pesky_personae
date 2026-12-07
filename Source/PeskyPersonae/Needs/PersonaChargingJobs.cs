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
                float rateBonus = charger.ChargerExt.distanceScoreFactor > 0f
                    ? charger.ChargerExt.distanceScoreFactor
                    : (charger.ChargerExt.chargePerDay > 3f ? 0.75f : 1f);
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
            return IsStandingOnCharger(pawn, requirePowered: true);
        }

        public static bool IsStandingOnCharger(Pawn pawn, bool requirePowered = true)
        {
            if (pawn == null || !pawn.Spawned || pawn.Map == null)
            {
                return false;
            }

            List<Thing> things = pawn.Position.GetThingList(pawn.Map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Building_PersonaCharger charger && (!requirePowered || charger.IsPowered))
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
                        && (!requirePowered || dock.IsPowered)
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
        public float urgentPriority = 9.7f;
        public float normalPriority = 9.5f;
        public int lowPowerStandbyTicks = 240;

        public override ThinkNode DeepCopy(bool resolve = true)
        {
            var copy = (JobGiver_RechargePersonaPower)base.DeepCopy(resolve);
            copy.urgentOnly = urgentOnly;
            copy.urgentPriority = urgentPriority;
            copy.normalPriority = normalPriority;
            copy.lowPowerStandbyTicks = lowPowerStandbyTicks;
            return copy;
        }

        public static bool ShouldRechargeNow(Pawn pawn, Need_PersonaPower power, bool urgentOnly)
        {
            if (pawn == null || power == null)
            {
                return false;
            }

            PersonaPowerNeedExtension cfg = power.Config;
            if (power.CurLevel <= cfg.lowPowerThreshold)
            {
                return true;
            }

            if (urgentOnly)
            {
                return false;
            }

            if (PersonaDefOf.PP_RechargeAtPad != null
                && pawn.CurJobDef == PersonaDefOf.PP_RechargeAtPad
                && power.CurLevel < cfg.fullChargeContinueThreshold)
            {
                return true;
            }

            return power.CurLevel <= cfg.rechargeSeekThreshold;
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

            return power.CurLevel <= power.Config.powerCellFallbackThreshold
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

            if (power.CurLevel <= power.Config.lowPowerThreshold)
            {
                return urgentPriority;
            }

            return ShouldRechargeNow(pawn, power, urgentOnly) ? normalPriority : 0f;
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

            if (power.CurLevel <= power.Config.powerCellFallbackThreshold && PersonaDefOf.PP_PowerCell != null && PersonaDefOf.PP_UsePowerCell != null)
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
                standbyJob.expiryInterval = lowPowerStandbyTicks > 0 ? lowPowerStandbyTicks : 240;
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
        private const float DefaultMaxSearchDistance = 40f;

        public int maxAutoPackedCells = -1;
        public float minPowerToPack = -1f;
        public int checkCooldownTicks = -1;
        public float maxSearchDistance = -1f;

        public override ThinkNode DeepCopy(bool resolve = true)
        {
            var copy = (JobGiver_PackPowerCell)base.DeepCopy(resolve);
            copy.maxAutoPackedCells = maxAutoPackedCells;
            copy.minPowerToPack = minPowerToPack;
            copy.checkCooldownTicks = checkCooldownTicks;
            copy.maxSearchDistance = maxSearchDistance;
            return copy;
        }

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

        public static bool ShouldPackPowerCell(Pawn pawn, Need_PersonaPower power, int maxCellsOverride = -1, float minPowerOverride = -1f)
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

            if (power == null)
            {
                return false;
            }

            PersonaPowerNeedExtension cfg = power.Config;
            float minPower = minPowerOverride >= 0f ? minPowerOverride : cfg.minPowerToPackCell;
            int maxCells = maxCellsOverride >= 0 ? maxCellsOverride : cfg.maxAutoPackedCells;

            if (power.CurLevel < minPower)
            {
                return false;
            }

            if (pawn.inventory?.innerContainer == null || CountCarriedPowerCells(pawn) >= maxCells)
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
            if (!ShouldPackPowerCell(pawn, power, maxAutoPackedCells, minPowerToPack))
            {
                return null;
            }

            PersonaPowerNeedExtension cfg = power.Config;
            int cooldown = checkCooldownTicks > 0 ? checkCooldownTicks : cfg.packCheckCooldownTicks;
            float searchDist = maxSearchDistance > 0f ? maxSearchDistance : (cfg.powerCellSearchDistance > 0f ? cfg.powerCellSearchDistance : DefaultMaxSearchDistance);

            CompPersonaFrame comp = pawn.TryGetComp<CompPersonaFrame>();
            int now = Find.TickManager?.TicksGame ?? 0;
            if (comp != null && comp.nextPowerCellPackTick > now)
            {
                return null;
            }

            if (comp != null)
            {
                comp.nextPowerCellPackTick = now + cooldown;
            }

            Thing cell = GenClosest.ClosestThingReachable(
                pawn.Position,
                pawn.Map,
                ThingRequest.ForDef(PersonaDefOf.PP_PowerCell),
                PathEndMode.ClosestTouch,
                TraverseParms.For(pawn),
                maxDistance: searchDist,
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
        private const int DefaultChargeBatchTicks = 15;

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
                cachedPower ??= pawn.needs?.TryGetNeed<Need_PersonaPower>();
                PersonaPowerNeedExtension cfg = cachedPower != null ? cachedPower.Config : Need_PersonaPower.GetConfig();
                int batchTicks = cfg.chargeBatchTicks > 0 ? cfg.chargeBatchTicks : DefaultChargeBatchTicks;
                if (!pawn.IsHashIntervalTick(batchTicks))
                {
                    return;
                }

                Building_PersonaCharger charger = Charger;
                if (charger == null || !charger.IsPowered)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                if (cachedPower == null || cachedPower.CurLevel >= cfg.fullChargeContinueThreshold)
                {
                    ReadyForNextToil();
                    return;
                }

                charger.ChargePawnTick(pawn, batchTicks, cachedPower, cachedComp);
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
