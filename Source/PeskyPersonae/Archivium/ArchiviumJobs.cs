using System.Collections.Generic;
using PeskyPersonae.Core;
using RimWorld;
using Verse;
using Verse.AI;

namespace PeskyPersonae.Archivium
{
    public class WorkGiver_MaintainCogitatorRack : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest =>
            PersonaDefOf.PP_CogitatorRack != null
                ? ThingRequest.ForDef(PersonaDefOf.PP_CogitatorRack)
                : ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial);

        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public static Thing FindBestServiceSupply(Pawn pawn)
        {
            Map map = pawn?.Map;
            if (map == null)
            {
                return null;
            }

            ThingDef[] preferredDefs =
            {
                PersonaDefOf.PP_Telemetry_Subpersona ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Subpersona"),
                PersonaDefOf.PP_Telemetry_Emulator ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Emulator"),
                PersonaDefOf.PP_Telemetry_Classifier ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Classifier"),
                ThingDefOf.ComponentIndustrial
            };

            for (int i = 0; i < preferredDefs.Length; i++)
            {
                ThingDef def = preferredDefs[i];
                if (def == null)
                {
                    continue;
                }

                Thing found = GenClosest.ClosestThingReachable(
                    pawn.Position,
                    map,
                    ThingRequest.ForDef(def),
                    PathEndMode.ClosestTouch,
                    TraverseParms.For(pawn),
                    9999f,
                    x => !x.IsForbidden(pawn) && pawn.CanReserve(x));
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (!(t is Building_CogitatorRack rack) || !rack.Spawned || rack.Faction != pawn.Faction)
            {
                return false;
            }

            if (!rack.IsPowered || rack.IsForbidden(pawn))
            {
                return false;
            }

            if (!forced && !rack.NeedsMaintenance)
            {
                return false;
            }

            if (forced && rack.maintenance >= 0.99f)
            {
                return false;
            }

            if (!pawn.CanReserveAndReach(rack, PathEndMode.Touch, MaxPathDanger(pawn), 1, -1, null, forced))
            {
                return false;
            }

            if (FindBestServiceSupply(pawn) == null)
            {
                JobFailReason.Is("PP_CogitatorNoSupply".Translate());
                return false;
            }

            return true;
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (PersonaDefOf.PP_MaintainCogitatorRack == null)
            {
                return null;
            }

            Thing supply = FindBestServiceSupply(pawn);
            if (supply == null)
            {
                return null;
            }

            Job job = JobMaker.MakeJob(PersonaDefOf.PP_MaintainCogitatorRack, t, supply);
            job.count = 1;
            return job;
        }
    }

    public class JobDriver_MaintainCogitatorRack : JobDriver
    {
        private const TargetIndex RackInd = TargetIndex.A;
        private const TargetIndex SupplyInd = TargetIndex.B;
        public const int ServiceTicks = 900;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(job.GetTarget(RackInd), job, 1, -1, null, errorOnFailed))
            {
                return false;
            }

            if (job.GetTarget(SupplyInd).HasThing)
            {
                return pawn.Reserve(job.GetTarget(SupplyInd), job, 1, 1, null, errorOnFailed);
            }

            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(RackInd);

            if (job.GetTarget(SupplyInd).HasThing)
            {
                this.FailOnDestroyedNullOrForbidden(SupplyInd);
                yield return Toils_Goto.GotoThing(SupplyInd, PathEndMode.ClosestTouch)
                    .FailOnSomeonePhysicallyInteracting(SupplyInd);
                yield return Toils_Haul.StartCarryThing(SupplyInd);
            }

            yield return Toils_Goto.GotoThing(RackInd, PathEndMode.Touch);

            Toil service = Toils_General.Wait(ServiceTicks, RackInd)
                .FailOnCannotTouch(RackInd, PathEndMode.Touch)
                .WithProgressBarToilDelay(RackInd)
                .WithEffect(EffecterDefOf.MechRepairing, RackInd);
            service.tickAction = () =>
            {
                pawn.skills?.Learn(SkillDefOf.Crafting, 0.08f);
            };
            service.activeSkill = () => SkillDefOf.Crafting;
            yield return service;

            Toil finish = ToilMaker.MakeToil("FinishCogitatorMaintenance");
            finish.initAction = () =>
            {
                Thing carried = pawn.carryTracker?.CarriedThing;
                ThingDef consumedDef = carried?.def;
                if (carried != null)
                {
                    if (carried.stackCount > 1)
                    {
                        carried.SplitOff(1).Destroy(DestroyMode.Vanish);
                    }
                    else
                    {
                        carried.Destroy(DestroyMode.Vanish);
                    }
                }

                if (job.GetTarget(RackInd).Thing is Building_CogitatorRack rack)
                {
                    rack.RestoreMaintenance();
                    float bonusSp = ArchiviumMath.GetTelemetryBonusSkillPoints(consumedDef);
                    if (bonusSp > 0f && GameComponent_Archivium.Current?.HasActiveCore == true)
                    {
                        GameComponent_Archivium.Current.AddSkillPoints(bonusSp);
                    }
                }
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }

    public class WorkGiver_CarryToArchiviumUploadPod : WorkGiver_CarryToBuilding
    {
        public override ThingRequest PotentialWorkThingRequest =>
            PersonaDefOf.PP_ArchiviumUploadPod != null
                ? ThingRequest.ForDef(PersonaDefOf.PP_ArchiviumUploadPod)
                : ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial);

        public override bool ShouldSkip(Pawn pawn, bool forced = false)
        {
            return !ModsConfig.BiotechActive;
        }
    }

    public class WorkGiver_CarryToNeuralSiphon : WorkGiver_CarryToBuilding
    {
        public override ThingRequest PotentialWorkThingRequest =>
            PersonaDefOf.PP_NeuralSiphon != null
                ? ThingRequest.ForDef(PersonaDefOf.PP_NeuralSiphon)
                : ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial);

        public override bool ShouldSkip(Pawn pawn, bool forced = false)
        {
            return !ModsConfig.BiotechActive;
        }
    }

    public static class ArchiviumTelemetryUtility
    {
        public static ThingDef[] GetTelemetryDefsHighToLow()
        {
            return new[]
            {
                PersonaDefOf.PP_Telemetry_Persona ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Persona"),
                PersonaDefOf.PP_Telemetry_Subpersona ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Subpersona"),
                PersonaDefOf.PP_Telemetry_Emulator ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Emulator"),
                PersonaDefOf.PP_Telemetry_Classifier ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Telemetry_Classifier")
            };
        }

        public static bool HasAnyTelemetryOnMap(Map map)
        {
            if (map?.listerThings == null)
            {
                return false;
            }

            ThingDef[] defs = GetTelemetryDefsHighToLow();
            for (int i = 0; i < defs.Length; i++)
            {
                if (defs[i] != null && map.listerThings.ThingsOfDef(defs[i]).Count > 0)
                {
                    return true;
                }
            }

            return false;
        }

        public static Thing FindBestTelemetryForPawn(Pawn pawn)
        {
            Map map = pawn?.Map;
            if (map == null)
            {
                return null;
            }

            ThingDef[] defs = GetTelemetryDefsHighToLow();
            for (int i = 0; i < defs.Length; i++)
            {
                ThingDef def = defs[i];
                if (def == null)
                {
                    continue;
                }

                Thing found = GenClosest.ClosestThingReachable(
                    pawn.Position,
                    map,
                    ThingRequest.ForDef(def),
                    PathEndMode.ClosestTouch,
                    TraverseParms.For(pawn),
                    9999f,
                    x => !x.IsForbidden(pawn) && pawn.CanReserve(x));
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }

    public class JobDriver_AssimilateTelemetry : JobDriver
    {
        private const TargetIndex HubInd = TargetIndex.A;
        private const TargetIndex DriveInd = TargetIndex.B;
        public const int AssimilateTicks = 360;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(job.GetTarget(HubInd), job, 1, -1, null, errorOnFailed))
            {
                return false;
            }

            return pawn.Reserve(job.GetTarget(DriveInd), job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(HubInd);
            this.FailOnDestroyedNullOrForbidden(DriveInd);

            yield return Toils_Goto.GotoThing(DriveInd, PathEndMode.ClosestTouch)
                .FailOnSomeonePhysicallyInteracting(DriveInd);
            yield return Toils_Haul.StartCarryThing(DriveInd);
            yield return Toils_Goto.GotoThing(HubInd, PathEndMode.Touch);

            Toil upload = Toils_General.Wait(AssimilateTicks, HubInd)
                .FailOnCannotTouch(HubInd, PathEndMode.Touch)
                .WithProgressBarToilDelay(HubInd);
            yield return upload;

            Toil finish = ToilMaker.MakeToil("FinishAssimilateTelemetry");
            finish.initAction = () =>
            {
                Thing carried = pawn.carryTracker?.CarriedThing;
                ThingDef consumedDef = carried?.def;
                string driveLabel = carried?.LabelNoCount ?? consumedDef?.label ?? "telemetry";
                if (carried != null)
                {
                    if (carried.stackCount > 1)
                    {
                        carried.SplitOff(1).Destroy(DestroyMode.Vanish);
                    }
                    else
                    {
                        carried.Destroy(DestroyMode.Vanish);
                    }
                }

                float engrams = ArchiviumMath.GetHubAssimilateEngrams(consumedDef);
                GameComponent_Archivium arch = GameComponent_Archivium.Current;
                if (engrams > 0f && arch != null)
                {
                    float added = arch.AddSkillPoints(engrams);
                    Thing hub = job.GetTarget(HubInd).Thing;
                    Messages.Message(
                        "PP_TelemetryAssimilatedMsg".Translate(pawn.LabelShortCap, driveLabel, added.ToString("0.0")),
                        hub,
                        MessageTypeDefOf.PositiveEvent,
                        historical: false);
                }
            };
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }
}
