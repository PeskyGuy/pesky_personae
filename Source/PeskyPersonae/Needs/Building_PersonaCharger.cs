using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using PeskyPersonae.Core;
using PeskyPersonae.Production;
using RimWorld;
using Verse;
using Verse.AI;

namespace PeskyPersonae.Needs
{
    public class PersonaChargerExtension : DefModExtension
    {
        public float chargePerDay = 2.4f;
        public float idlePowerDraw = 25f;
        public float activePowerDrawPerPawn = 175f;
        public float wastePerFullCharge = 1.0f;
        public float distanceScoreFactor = 1.0f;
        public int maxConcurrentPawns = 4;
        public int minTier = 1;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
            {
                yield return err;
            }

            if (chargePerDay <= 0f)
            {
                yield return $"PersonaChargerExtension chargePerDay ({chargePerDay}) must be positive.";
            }

            if (maxConcurrentPawns < 1)
            {
                yield return $"PersonaChargerExtension maxConcurrentPawns ({maxConcurrentPawns}) must be at least 1.";
            }

            if (minTier < 1 || minTier > 4)
            {
                yield return $"PersonaChargerExtension minTier ({minTier}) must be between 1 and 4.";
            }
        }
    }

    public partial class Building_PersonaCharger : Building
    {
        private const int MaintenanceIntervalTicks = 30;

        private static readonly ConditionalWeakTable<Map, List<Building_PersonaCharger>> ChargersByMap =
            new ConditionalWeakTable<Map, List<Building_PersonaCharger>>();

        private readonly Dictionary<Pawn, IntVec3> activeUsers = new Dictionary<Pawn, IntVec3>();
        private readonly HashSet<Pawn> dormantChargingPawns = new HashSet<Pawn>();
        private float accumulatedWaste;

        private CompPowerTrader powerComp;
        private CompFlickable flickableComp;
        private CompThingContainer containerComp;
        private PersonaChargerExtension chargerExt;
        private IntVec3[] cachedChargeCells;

        public PersonaChargerExtension ChargerExt => chargerExt ??= def.GetModExtension<PersonaChargerExtension>() ?? new PersonaChargerExtension();

        public bool IsPowered => (powerComp == null || powerComp.PowerOn) && (flickableComp == null || flickableComp.SwitchIsOn);

        public int ActiveUserCount => activeUsers.Count;

        public float AccumulatedWaste => accumulatedWaste;

        public bool HasAnyChargingPawn => activeUsers.Count > 0 || dormantChargingPawns.Count > 0;

        public static List<Building_PersonaCharger> GetChargersOnMap(Map map)
        {
            if (map == null)
            {
                return null;
            }

            return ChargersByMap.TryGetValue(map, out List<Building_PersonaCharger> list) ? list : null;
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            flickableComp = GetComp<CompFlickable>();
            containerComp = GetComp<CompThingContainer>();
            chargerExt = def.GetModExtension<PersonaChargerExtension>();
            RebuildChargeCellsCache();

            if (map != null)
            {
                List<Building_PersonaCharger> list = ChargersByMap.GetOrCreateValue(map);
                if (!list.Contains(this))
                {
                    list.Add(this);
                }
            }

            UpdatePowerDraw();
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            Map map = Map;
            if (map != null && ChargersByMap.TryGetValue(map, out List<Building_PersonaCharger> list))
            {
                list.Remove(this);
            }

            StopAllChargingEffects();
            activeUsers.Clear();
            dormantChargingPawns.Clear();
            cachedChargeCells = null;
            base.DeSpawn(mode);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref accumulatedWaste, "accumulatedWaste", 0f);
        }

        public IEnumerable<IntVec3> GetChargingCells()
        {
            IntVec3[] cells = GetChargeCellsArray();
            for (int i = 0; i < cells.Length; i++)
            {
                yield return cells[i];
            }
        }

        public bool CanAcceptPawn(Pawn pawn)
        {
            return CanAcceptPawn(pawn, out _);
        }

        public bool CanAcceptPawn(Pawn pawn, out IntVec3 bestCell)
        {
            return CanAcceptPawn(pawn, pathingPawn: null, ignoreForbidden: true, out bestCell);
        }

        public bool CanAcceptPawn(Pawn pawn, Pawn pathingPawn, bool ignoreForbidden, out IntVec3 bestCell, Danger maxDanger = Danger.Some)
        {
            bestCell = IntVec3.Invalid;
            if (!Spawned || !IsPowered || pawn == null)
            {
                return false;
            }

            if (!PersonaUtility.TryGetTierExtension(pawn, out PersonaTierExtension ext))
            {
                return false;
            }

            PersonaChargerExtension cfg = ChargerExt;
            if ((int)ext.TierKind < cfg.minTier)
            {
                return false;
            }

            if (!activeUsers.ContainsKey(pawn)
                && !dormantChargingPawns.Contains(pawn)
                && GetOccupiedSlotCount() >= cfg.maxConcurrentPawns)
            {
                return false;
            }

            return TryFindChargeCell(pawn, pathingPawn, ignoreForbidden, out bestCell, maxDanger);
        }

        public int GetOccupiedSlotCount()
        {
            int count = activeUsers.Count;
            foreach (Pawn dormant in dormantChargingPawns)
            {
                if (dormant != null && !activeUsers.ContainsKey(dormant))
                {
                    count++;
                }
            }

            return count;
        }

        public bool TryFindChargeCell(Pawn pawn, out IntVec3 bestCell)
        {
            return TryFindChargeCell(pawn, pathingPawn: null, ignoreForbidden: true, out bestCell, Danger.Some);
        }

        public bool TryFindChargeCell(Pawn pawn, Pawn pathingPawn, bool ignoreForbidden, out IntVec3 bestCell, Danger maxDanger = Danger.Some)
        {
            bestCell = IntVec3.Invalid;
            if (!Spawned || Map == null || pawn == null)
            {
                return false;
            }

            if (activeUsers.TryGetValue(pawn, out IntVec3 assigned)
                && assigned.InBounds(Map)
                && CanPathingPawnUseCell(assigned, pathingPawn, ignoreForbidden, maxDanger))
            {
                bestCell = assigned;
                return true;
            }

            IntVec3[] cells = GetChargeCellsArray();
            IntVec3 refPos = pathingPawn != null ? pathingPawn.Position : pawn.Position;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < cells.Length; i++)
            {
                IntVec3 cell = cells[i];
                if (!cell.InBounds(Map)
                    || !cell.Standable(Map)
                    || IsCellClaimedByOther(cell, pawn)
                    || !CanPathingPawnUseCell(cell, pathingPawn, ignoreForbidden, maxDanger))
                {
                    continue;
                }

                float distSq = cell.DistanceToSquared(refPos);
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestCell = cell;
                }
            }

            return bestCell.IsValid;
        }

        private static bool CanPathingPawnUseCell(IntVec3 cell, Pawn pathingPawn, bool ignoreForbidden, Danger maxDanger)
        {
            if (pathingPawn == null)
            {
                return true;
            }

            if (!ignoreForbidden && cell.IsForbidden(pathingPawn))
            {
                return false;
            }

            return pathingPawn.CanReserveAndReach(cell, PathEndMode.OnCell, maxDanger);
        }

        public void RegisterChargingPawn(Pawn pawn, IntVec3 cell)
        {
            if (pawn == null)
            {
                return;
            }

            bool isNew = !activeUsers.ContainsKey(pawn);
            activeUsers[pawn] = cell;
            UpdatePowerDraw();
            if (isNew)
            {
                PlayChargingStartSound();
            }
        }

        public void UnregisterChargingPawn(Pawn pawn)
        {
            if (pawn != null && activeUsers.Remove(pawn))
            {
                UpdatePowerDraw();
            }
        }

        public bool ChargePawnTick(Pawn pawn, int ticks = 1, Need_PersonaPower cachedPower = null, CompPersonaFrame cachedComp = null)
        {
            if (!Spawned || !IsPowered || pawn == null || pawn.Dead || ticks <= 0)
            {
                return false;
            }

            Need_PersonaPower power = cachedPower ?? pawn.needs?.TryGetNeed<Need_PersonaPower>();
            if (power == null || power.CurLevel >= 0.999f)
            {
                return false;
            }

            PersonaChargerExtension cfg = ChargerExt;
            float delta = PersonaProductionMath.ComputeChargeDeltaPerTick(cfg.chargePerDay) * ticks;
            float prev = power.CurLevel;
            float next = prev + delta;
            if (next > 1f)
            {
                next = 1f;
            }

            float applied = next - prev;
            if (applied <= 0f)
            {
                return false;
            }

            power.CurLevel = next;
            power.UpdatePowerHediffs(cachedComp ?? pawn.TryGetComp<CompPersonaFrame>());

            if (PersonaWasteUtility.ShouldGenerateWastepacks() && cfg.wastePerFullCharge > 0f)
            {
                accumulatedWaste += applied * cfg.wastePerFullCharge;
                int toEmit = PersonaProductionMath.ComputeWastepacksToEmit(accumulatedWaste, out float rem);
                accumulatedWaste = rem;
                if (toEmit > 0)
                {
                    PersonaWasteUtility.EmitWastepacks(this, toEmit);
                }
            }

            return true;
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned)
            {
                return;
            }

            bool onMaintenanceInterval = this.IsHashIntervalTick(MaintenanceIntervalTicks);
            if (!onMaintenanceInterval
                && activeUsers.Count == 0
                && dormantChargingPawns.Count == 0
                && wireExtensionTicks == 0
                && chargingSustainer == null
                && chargingMotes.Count == 0)
            {
                return;
            }

            if (onMaintenanceInterval)
            {
                PruneStaleUsers();
                int dormantChargingCount = ChargeDormantOccupants(MaintenanceIntervalTicks);
                UpdatePowerDraw(dormantChargingCount);
            }

            TickChargingEffects();
        }

        private IntVec3[] GetChargeCellsArray()
        {
            if (cachedChargeCells == null)
            {
                RebuildChargeCellsCache();
            }

            return cachedChargeCells;
        }

        private void RebuildChargeCellsCache()
        {
            if (def.passability == Traversability.Standable)
            {
                CellRect rect = this.OccupiedRect();
                var list = new IntVec3[rect.Area];
                int idx = 0;
                foreach (IntVec3 c in rect)
                {
                    list[idx++] = c;
                }
                cachedChargeCells = list;
            }
            else if (def.hasInteractionCell)
            {
                cachedChargeCells = new[] { InteractionCell };
            }
            else
            {
                cachedChargeCells = new[] { Position };
            }
        }

        private void PruneStaleUsers()
        {
            if (activeUsers.Count == 0)
            {
                return;
            }

            List<Pawn> toRemove = null;
            foreach (KeyValuePair<Pawn, IntVec3> kv in activeUsers)
            {
                Pawn p = kv.Key;
                bool valid = p != null
                    && p.Spawned
                    && !p.Dead
                    && p.Map == Map
                    && p.CurJobDef == PersonaDefOf.PP_RechargeAtPad
                    && p.CurJob?.targetA.Thing == this;
                if (!valid)
                {
                    toRemove ??= new List<Pawn>();
                    toRemove.Add(p);
                }
            }

            if (toRemove != null)
            {
                for (int i = 0; i < toRemove.Count; i++)
                {
                    activeUsers.Remove(toRemove[i]);
                }
            }
        }

        private int ChargeDormantOccupants(int ticks)
        {
            dormantChargingPawns.Clear();
            if (!IsPowered || Map == null)
            {
                return 0;
            }

            int chargedCount = 0;
            IntVec3[] cells = GetChargeCellsArray();
            for (int c = 0; c < cells.Length; c++)
            {
                IntVec3 cell = cells[c];
                if (!cell.InBounds(Map))
                {
                    continue;
                }

                List<Thing> things = cell.GetThingList(Map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (!(things[i] is Pawn p) || p.Dead || !p.Downed || activeUsers.ContainsKey(p) || !PersonaUtility.IsPersonaPawn(p))
                    {
                        continue;
                    }

                    Need_PersonaPower power = p.needs?.TryGetNeed<Need_PersonaPower>();
                    if (power != null && power.CurLevel < 0.99f && ChargePawnTick(p, ticks, power))
                    {
                        dormantChargingPawns.Add(p);
                        chargedCount++;
                    }
                }
            }

            return chargedCount;
        }

        private bool IsCellClaimedByOther(IntVec3 cell, Pawn requester)
        {
            foreach (KeyValuePair<Pawn, IntVec3> kv in activeUsers)
            {
                if (kv.Key != requester && kv.Value == cell)
                {
                    return true;
                }
            }

            if (Map != null)
            {
                List<Thing> things = cell.GetThingList(Map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is Pawn occupant && occupant != requester && occupant.Downed && PersonaUtility.IsPersonaPawn(occupant))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private void UpdatePowerDraw(int extraOccupants = 0)
        {
            if (powerComp == null)
            {
                return;
            }

            PersonaChargerExtension cfg = ChargerExt;
            int totalActive = activeUsers.Count + extraOccupants;
            powerComp.PowerOutput = PersonaProductionMath.ComputeChargerPowerOutput(
                cfg.idlePowerDraw,
                cfg.activePowerDrawPerPawn,
                totalActive);
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(selPawn))
            {
                yield return opt;
            }

            if (selPawn == null || selPawn.Dead || selPawn.Downed || selPawn.Faction != Faction.OfPlayer || Map == null)
            {
                yield break;
            }

            if (PersonaUtility.IsPersonaPawn(selPawn) && PersonaDefOf.PP_RechargeAtPad != null)
            {
                Need_PersonaPower power = selPawn.needs?.TryGetNeed<Need_PersonaPower>();
                if (!IsPowered)
                {
                    yield return new FloatMenuOption(
                        "PP_CannotRechargeAtCharger".Translate(LabelShort, "NoPower".Translate().CapitalizeFirst()),
                        null);
                }
                else if (PersonaUtility.TryGetTierExtension(selPawn, out PersonaTierExtension ext) && (int)ext.TierKind < ChargerExt.minTier)
                {
                    yield return new FloatMenuOption(
                        "PP_CannotRechargeAtCharger".Translate(LabelShort, "PP_ChargerTierRestricted".Translate()),
                        null);
                }
                else if (power == null || power.CurLevel >= 0.98f)
                {
                    yield return new FloatMenuOption(
                        "PP_CannotRechargeAtCharger".Translate(LabelShort, "PP_ChargerAlreadyFull".Translate()),
                        null);
                }
                else if (!CanAcceptPawn(selPawn, selPawn, ignoreForbidden: true, out IntVec3 chargeCell, Danger.Deadly))
                {
                    string reason = (!activeUsers.ContainsKey(selPawn) && GetOccupiedSlotCount() >= ChargerExt.maxConcurrentPawns)
                        ? "PP_ChargerFull".Translate().ToString()
                        : "NoPath".Translate().CapitalizeFirst().ToString();
                    yield return new FloatMenuOption(
                        "PP_CannotRechargeAtCharger".Translate(LabelShort, reason),
                        null);
                }
                else
                {
                    IntVec3 capturedCell = chargeCell;
                    yield return FloatMenuUtility.DecoratePrioritizedTask(
                        new FloatMenuOption(
                            "PP_RechargeAtCharger".Translate(LabelShort),
                            () =>
                            {
                                Job job = JobMaker.MakeJob(PersonaDefOf.PP_RechargeAtPad, this, capturedCell);
                                selPawn.jobs?.TryTakeOrderedJob(job, JobTag.Misc);
                            }),
                        selPawn,
                        this);
                }
            }

            if (IsPowered
                && PersonaDefOf.PP_CarryToCharger != null
                && (selPawn.health?.capacities?.CapableOf(PawnCapacityDefOf.Manipulation) ?? true))
            {
                List<Pawn> colonists = Map.mapPawns?.FreeColonistsSpawned;
                if (colonists != null)
                {
                    for (int i = 0; i < colonists.Count; i++)
                    {
                        Pawn candidate = colonists[i];
                        if (candidate == null
                            || candidate == selPawn
                            || !FloatMenuOptionProvider_CarryPersonaToCharger.ShouldOfferCarryToCharger(candidate))
                        {
                            continue;
                        }

                        if (!selPawn.CanReach(candidate, PathEndMode.ClosestTouch, Danger.Deadly)
                            || !CanAcceptPawn(candidate, selPawn, ignoreForbidden: true, out IntVec3 carryCell, Danger.Deadly))
                        {
                            continue;
                        }

                        Pawn capturedTarget = candidate;
                        IntVec3 capturedCell = carryCell;
                        yield return FloatMenuUtility.DecoratePrioritizedTask(
                            new FloatMenuOption(
                                "PP_CarryToSpecificCharger".Translate(capturedTarget.LabelShortCap, LabelShort),
                                () =>
                                {
                                    Job job = JobMaker.MakeJob(PersonaDefOf.PP_CarryToCharger, capturedTarget, this, capturedCell);
                                    job.count = 1;
                                    selPawn.jobs?.TryTakeOrderedJob(job, JobTag.Misc);
                                }),
                            selPawn,
                            capturedTarget);
                    }
                }
            }
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            PersonaChargerExtension cfg = ChargerExt;

            if (sb.Length > 0)
            {
                sb.AppendLine();
            }

            sb.Append("PP_ChargerSlotsInspect".Translate(GetOccupiedSlotCount(), cfg.maxConcurrentPawns));
            if (PersonaWasteUtility.ShouldGenerateWastepacks() && cfg.wastePerFullCharge > 0f)
            {
                sb.AppendLine();
                sb.Append("PP_ChargerWasteInspect".Translate(accumulatedWaste.ToStringPercent()));
            }

            return sb.ToString();
        }
    }
}
