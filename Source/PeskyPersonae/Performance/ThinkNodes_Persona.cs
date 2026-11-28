using System.Collections.Generic;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using RimWorld;
using Verse;
using Verse.AI;

namespace PeskyPersonae.Performance
{
    public class JobGiver_PersonaManualStandby : ThinkNode_JobGiver
    {
        public override float GetPriority(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Downed || pawn.Drafted)
            {
                return 0f;
            }

            CompPersonaFrame comp = pawn.TryGetComp<CompPersonaFrame>();
            return comp != null && comp.manualStandby ? 9.4f : 0f;
        }

        protected override Job TryGiveJob(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned || pawn.Downed || pawn.Drafted || PersonaDefOf.PP_Standby == null)
            {
                return null;
            }

            CompPersonaFrame comp = pawn.TryGetComp<CompPersonaFrame>();
            if (comp == null || !comp.manualStandby)
            {
                return null;
            }

            Job job = JobMaker.MakeJob(PersonaDefOf.PP_Standby, pawn.Position);
            job.expiryInterval = 600;
            job.checkOverrideOnExpire = true;
            return job;
        }
    }

    public class JobGiver_PersonaStandby : ThinkNode_JobGiver
    {
        private const float IdleTopOffThreshold = 0.95f;
        private const float IdleJoyThreshold = 0.90f;

        protected override Job TryGiveJob(Pawn pawn)
        {
            if (pawn == null
                || !pawn.Spawned
                || pawn.Drafted
                || PersonaDefOf.PP_Standby == null
                || !PersonaUtility.IsPersonaPawn(pawn))
            {
                return null;
            }

            if (pawn.needs?.joy != null && pawn.needs.joy.CurLevelPercentage < IdleJoyThreshold)
            {
                return null;
            }

            Need_PersonaPower power = pawn.needs?.TryGetNeed<Need_PersonaPower>();
            if (power != null
                && power.CurLevel < IdleTopOffThreshold
                && PersonaDefOf.PP_RechargeAtPad != null
                && PersonaChargerUtility.TryFindChargerFor(pawn, pawn, out Building_PersonaCharger charger, out IntVec3 cell))
            {
                return JobMaker.MakeJob(PersonaDefOf.PP_RechargeAtPad, charger, cell);
            }

            Job job = JobMaker.MakeJob(PersonaDefOf.PP_Standby, pawn.Position);
            job.expiryInterval = 240;
            return job;
        }
    }

    public class JobDriver_PersonaStandby : JobDriver
    {
        public override bool IsContinuation(Job j)
        {
            return j != null && j.def == PersonaDefOf.PP_Standby;
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            Toil standby = Toils_General.Wait(240);
            standby.initAction = () =>
            {
                CompPersonaFrame comp = pawn.TryGetComp<CompPersonaFrame>();
                if (comp != null)
                {
                    comp.isInStandby = true;
                }
            };
            standby.AddFinishAction(() =>
            {
                CompPersonaFrame comp = pawn.TryGetComp<CompPersonaFrame>();
                if (comp != null)
                {
                    comp.isInStandby = false;
                }
            });
            standby.defaultCompleteMode = ToilCompleteMode.Delay;
            yield return standby;
        }
    }
}
