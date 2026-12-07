using System.Collections.Generic;
using System.Text;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using PeskyPersonae.Production;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace PeskyPersonae.Archivium
{
    public class Building_ArchiviumCore : Building
    {
        public const float PitCenterZ = 0.328125f;
        public const float RestingHoverZ = 0.14f;
        public const float ActiveBaseHoverZ = 0.46f;
        public const float BobAmplitudeZ = 0.28f;
        public const float BobPeriodTicks = 280f;
        public const float SwayPeriodTicks = 560f;
        public const float MaxSwayDegrees = 1.8f;

        private static readonly Vector2 CoreDrawSize = new Vector2(4.0f, 4.0f);
        private const float BaseShadowSize = 3.4f;

        [Unsaved(false)]
        private Graphic cachedCoreGraphic;

        [Unsaved(false)]
        private Graphic cachedShadowGraphic;

        private CompPowerTrader powerComp;
        private CompAffectedByFacilities facilitiesComp;
        private float hoverPowerFactor = 1f;

        public bool IsPowered => powerComp == null || powerComp.PowerOn;

        public float HoverPowerFactor => hoverPowerFactor;

        public List<Thing> LinkedFacilities => facilitiesComp?.LinkedFacilitiesListForReading;

        private Graphic CoreGraphic => cachedCoreGraphic ??= GraphicDatabase.Get<Graphic_Single>(
            "Things/Buildings/Archivium/ArchiviumCore/ArchiviumCore_Core",
            ShaderDatabase.Cutout,
            CoreDrawSize,
            Color.white);

        private Graphic CoreShadowGraphic => cachedShadowGraphic ??= GraphicDatabase.Get<Graphic_Single>(
            "Things/Buildings/Archivium/ArchiviumCore/ArchiviumCore_CoreShadow",
            ShaderDatabase.Transparent,
            Vector2.one,
            Color.white);

        public static void ComputeCoreHoverState(
            int ticksGame,
            int phaseOffsetTicks,
            float powerFactor,
            out float zHover,
            out float swayDegrees,
            out float shadowScale)
        {
            float clampedPower = Mathf.Clamp01(powerFactor);
            float phaseTicks = ticksGame + phaseOffsetTicks;
            float bobWave = 0.5f * (1f + Mathf.Sin((Mathf.PI * 2f * phaseTicks) / BobPeriodTicks));
            float activeZ = ActiveBaseHoverZ + (bobWave * BobAmplitudeZ);

            zHover = Mathf.Lerp(RestingHoverZ, activeZ, clampedPower);
            swayDegrees = Mathf.Sin((Mathf.PI * 2f * phaseTicks) / SwayPeriodTicks) * MaxSwayDegrees * clampedPower;
            shadowScale = Mathf.Lerp(1.0f, Mathf.Lerp(0.88f, 0.72f, bobWave), clampedPower);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            facilitiesComp = GetComp<CompAffectedByFacilities>();
            hoverPowerFactor = IsPowered ? 1f : 0f;
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        protected override void Tick()
        {
            base.Tick();
            if ((hoverPowerFactor <= 0f || hoverPowerFactor >= 1f) && !this.IsHashIntervalTick(15))
            {
                return;
            }

            float target = IsPowered ? 1f : 0f;
            if (hoverPowerFactor != target)
            {
                hoverPowerFactor = Mathf.MoveTowards(hoverPowerFactor, target, 1f / 90f);
            }
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);

            int ticks = Find.TickManager?.TicksGame ?? 0;
            float effectivePower = Spawned ? hoverPowerFactor : 1f;
            ComputeCoreHoverState(
                ticks,
                thingIDNumber * 37,
                effectivePower,
                out float zHover,
                out float swayDegrees,
                out float shadowScale);

            bool drawNow = !Spawned;
            float shSize = BaseShadowSize * shadowScale;
            Vector3 shadowPos = drawLoc + new Vector3(0f, 0.015f, PitCenterZ - 0.12f);
            Matrix4x4 shadowMatrix = Matrix4x4.TRS(
                shadowPos,
                Quaternion.identity,
                new Vector3(shSize, 1f, shSize));
            GenDraw.DrawMeshNowOrLater(
                CoreShadowGraphic.MeshAt(Rot4.South),
                shadowMatrix,
                CoreShadowGraphic.MatSouth,
                drawNow);

            Vector3 corePos = drawLoc + new Vector3(0f, 0.35f, PitCenterZ + zHover);
            Matrix4x4 coreMatrix = Matrix4x4.TRS(
                corePos,
                Quaternion.AngleAxis(swayDegrees, Vector3.up),
                Vector3.one);
            GenDraw.DrawMeshNowOrLater(
                CoreGraphic.MeshAt(Rot4.South),
                coreMatrix,
                CoreGraphic.MatSouth,
                drawNow);
        }

        public int CountPoweredLinkedRelays()
        {
            if (!Spawned || Map == null)
            {
                return 0;
            }

            int count = GameComponent_Archivium.CountPoweredConduitSpiresOnMap(Map, Faction);
            return Mathf.Min(count, ArchiviumMath.ArchiviumCoreMaxRelays);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder();
            string baseStr = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseStr))
            {
                sb.AppendLine(baseStr);
            }

            ArchiviumHubUiUtility.AppendHubInspectLines(
                sb,
                isCore: true,
                isPowered: IsPowered,
                localRelays: CountPoweredLinkedRelays());

            return sb.ToString().TrimEndNewlines();
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
            {
                yield return g;
            }

            foreach (Gizmo g in ArchiviumHubUiUtility.GetHubSharedGizmos(this, isCore: true, isPowered: IsPowered))
            {
                yield return g;
            }
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(selPawn))
            {
                yield return opt;
            }

            foreach (FloatMenuOption opt in ArchiviumHubUiUtility.GetHubFloatMenuOptions(this, IsPowered, selPawn))
            {
                yield return opt;
            }
        }
    }

    public class Building_CogitatorRack : Building
    {
        private CompPowerTrader powerComp;
        private CompFacility facilityComp;

        public float maintenance = 1f;
        public int cachedRankIndex = -1;
        public float cachedSpPerDay;

        public bool IsPowered => powerComp == null || powerComp.PowerOn;

        public bool IsOverheated => Spawned && AmbientTemperature > ArchiviumMath.RackOverheatTempC;

        public bool NeedsMaintenance => maintenance < ArchiviumMath.RackMaintenanceWorkThreshold;

        public float EffectiveBaseWeight => ArchiviumMath.ComputeRackMaintenanceFactor(maintenance)
            * (IsOverheated ? ArchiviumMath.RackOverheatFactor : 1f);

        public bool IsLinkedToActiveCore
        {
            get
            {
                if (facilityComp == null)
                {
                    return GameComponent_Archivium.Current?.HasActiveCore == true;
                }

                List<Thing> linked = facilityComp.LinkedBuildings;
                if (linked == null)
                {
                    return false;
                }

                for (int i = 0; i < linked.Count; i++)
                {
                    if (linked[i] is Building_ArchiviumCore core && core.Spawned && core.IsPowered)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            facilityComp = GetComp<CompFacility>();
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public void ApplyMaintenanceDecay(float delta)
        {
            if (delta <= 0f)
            {
                return;
            }

            maintenance = Mathf.Clamp01(maintenance - delta);
        }

        public void RestoreMaintenance()
        {
            maintenance = 1f;
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public void UpdateCachedTelemetry(int rankIndex, float dailyRate)
        {
            cachedRankIndex = rankIndex;
            cachedSpPerDay = dailyRate;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref maintenance, "maintenance", 1f);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder();
            string baseStr = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseStr))
            {
                sb.AppendLine(baseStr);
            }

            sb.AppendLine("PP_CogitatorMaintenanceInspect".Translate(maintenance.ToStringPercent()));
            if (!IsPowered)
            {
                sb.Append("PP_ArchiviumCoreOffline".Translate());
            }
            else if (!IsLinkedToActiveCore)
            {
                sb.Append("PP_CogitatorNoCoreLinked".Translate());
            }
            else
            {
                sb.Append("PP_CogitatorOutputInspect".Translate(
                    cachedSpPerDay.ToString("0.00"),
                    (cachedRankIndex >= 0 ? cachedRankIndex + 1 : 1)));
                if (IsOverheated)
                {
                    sb.AppendLine();
                    sb.Append("PP_CogitatorOverheating".Translate(ArchiviumMath.RackOverheatTempC.ToString("0")));
                }
            }

            return sb.ToString().TrimEndNewlines();
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
            {
                yield return g;
            }

            Gizmo uplink = ArchiviumHubUiUtility.TryMakeUplinkGizmo(this, IsPowered);
            if (uplink != null)
            {
                yield return uplink;
            }
        }
    }

    [StaticConstructorOnStartup]
    public class Building_Scriptorium : Building
    {
        private CompPowerTrader powerComp;

        public bool IsPowered => powerComp == null || powerComp.PowerOn;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder();
            string baseStr = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseStr))
            {
                sb.AppendLine(baseStr);
            }

            GameComponent_Archivium arch = GameComponent_Archivium.Current;
            int baseCap = IsPowered ? ArchiviumMath.GetConfig().scriptoriumBaseNodes : 0;
            int used = arch != null ? arch.UsedNodeCapacity : 0;
            int total = arch != null ? arch.TotalNodeCapacity : baseCap;
            sb.Append("PP_ScriptoriumUplinkInspect".Translate(used, total));

            if (!IsPowered)
            {
                sb.AppendLine();
                sb.Append("PP_ArchiviumCoreOffline".Translate());
            }

            return sb.ToString().TrimEndNewlines();
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
            {
                yield return g;
            }

            int cap = ArchiviumMath.GetConfig().scriptoriumBaseNodes;
            int boosters = (IsPowered && Spawned && Map != null)
                ? Mathf.Min(GameComponent_Archivium.CountPoweredUplinkBoostersOnMap(Map, Faction), ArchiviumMath.GetConfig().maxUplinkBoosters)
                : 0;
            int totalCap = ArchiviumMath.ComputeHubNodeCapacity(
                hasArchiviumCore: false,
                hasProtoArchivium: false,
                hasScriptorium: IsPowered,
                poweredLinkedRelays: 0,
                poweredBoosters: boosters);
            Gizmo uplink = ArchiviumHubUiUtility.TryMakeUplinkGizmo(
                this,
                IsPowered,
                IsPowered ? $"+{totalCap} (+{cap} base, +{boosters} boosters)" : "0 (" + "PP_ArchiviumCoreOffline".Translate() + ")");
            if (uplink != null)
            {
                yield return uplink;
            }
        }
    }

    public class Building_UplinkBooster : Building
    {
        private CompPowerTrader powerComp;

        public bool IsPowered => powerComp == null || powerComp.PowerOn;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        private bool MapHasPoweredHub(out int usedBoosters, out int maxBoosters)
        {
            maxBoosters = ArchiviumMath.GetConfig().maxUplinkBoosters;
            usedBoosters = 0;
            if (!Spawned || Map?.listerThings == null)
            {
                return false;
            }

            bool hasHub = false;
            ThingDef coreDef = PersonaDefOf.PP_ArchiviumCore ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_ArchiviumCore");
            if (coreDef != null)
            {
                List<Thing> cores = Map.listerThings.ThingsOfDef(coreDef);
                for (int i = 0; i < cores.Count; i++)
                {
                    if (cores[i] is Building_ArchiviumCore c && c.Spawned && c.Faction == Faction && c.IsPowered)
                    {
                        hasHub = true;
                        break;
                    }
                }
            }

            if (!hasHub)
            {
                ThingDef protoDef = PersonaDefOf.PP_ProtoArchivium ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_ProtoArchivium");
                if (protoDef != null)
                {
                    List<Thing> protos = Map.listerThings.ThingsOfDef(protoDef);
                    for (int i = 0; i < protos.Count; i++)
                    {
                        if (protos[i] is Building_ProtoArchivium p && p.Spawned && p.Faction == Faction && p.IsPowered)
                        {
                            hasHub = true;
                            break;
                        }
                    }
                }
            }

            if (!hasHub)
            {
                ThingDef scriptoriumDef = PersonaDefOf.PP_Scriptorium ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Scriptorium");
                if (scriptoriumDef != null)
                {
                    List<Thing> scriptoria = Map.listerThings.ThingsOfDef(scriptoriumDef);
                    for (int i = 0; i < scriptoria.Count; i++)
                    {
                        if (scriptoria[i] is Building_Scriptorium s && s.Spawned && s.Faction == Faction && s.IsPowered)
                        {
                            hasHub = true;
                            break;
                        }
                    }
                }
            }

            if (!hasHub)
            {
                return false;
            }

            int poweredBoosters = GameComponent_Archivium.CountPoweredUplinkBoostersOnMap(Map, Faction);
            usedBoosters = Mathf.Min(poweredBoosters, maxBoosters);
            return true;
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder();
            string baseStr = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseStr))
            {
                sb.AppendLine(baseStr);
            }

            if (!IsPowered)
            {
                sb.Append("PP_ArchiviumCoreOffline".Translate());
                return sb.ToString().TrimEndNewlines();
            }

            if (!MapHasPoweredHub(out int usedBoosters, out int maxBoosters))
            {
                sb.Append("PP_UplinkBoosterNoHubInspect".Translate());
                return sb.ToString().TrimEndNewlines();
            }

            int poweredBoosters = GameComponent_Archivium.CountPoweredUplinkBoostersOnMap(Map, Faction);
            if (poweredBoosters > maxBoosters)
            {
                sb.Append("PP_UplinkBoosterCapReachedInspect".Translate(usedBoosters, maxBoosters));
            }
            else
            {
                sb.Append("PP_UplinkBoosterActiveInspect".Translate(usedBoosters, maxBoosters));
            }

            return sb.ToString().TrimEndNewlines();
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
            {
                yield return g;
            }

            int perBooster = ArchiviumMath.GetConfig().uplinkBoosterNodes;
            Gizmo uplink = ArchiviumHubUiUtility.TryMakeUplinkGizmo(
                this,
                IsPowered,
                IsPowered ? $"+{perBooster}" : "0 (" + "PP_ArchiviumCoreOffline".Translate() + ")");
            if (uplink != null)
            {
                yield return uplink;
            }
        }
    }

    public class Building_ProtoArchivium : Building
    {
        private CompPowerTrader powerComp;
        private CompAffectedByFacilities facilitiesComp;

        public bool IsPowered => powerComp == null || powerComp.PowerOn;

        public List<Thing> LinkedFacilities => facilitiesComp?.LinkedFacilitiesListForReading;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            facilitiesComp = GetComp<CompAffectedByFacilities>();
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public int CountPoweredLinkedRelays()
        {
            if (!Spawned || Map == null)
            {
                return 0;
            }

            int count = GameComponent_Archivium.CountPoweredConduitSpiresOnMap(Map, Faction);
            return Mathf.Min(count, ArchiviumMath.ProtoArchiviumMaxRelays);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder();
            string baseStr = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseStr))
            {
                sb.AppendLine(baseStr);
            }

            ArchiviumHubUiUtility.AppendHubInspectLines(
                sb,
                isCore: false,
                isPowered: IsPowered,
                localRelays: CountPoweredLinkedRelays());

            return sb.ToString().TrimEndNewlines();
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
            {
                yield return g;
            }

            if (Faction != Faction.OfPlayer || !Spawned || Map == null)
            {
                yield break;
            }

            foreach (Gizmo g in ArchiviumHubUiUtility.GetHubSharedGizmos(this, isCore: false, isPowered: IsPowered))
            {
                yield return g;
            }
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(selPawn))
            {
                yield return opt;
            }

            foreach (FloatMenuOption opt in ArchiviumHubUiUtility.GetHubFloatMenuOptions(this, IsPowered, selPawn))
            {
                yield return opt;
            }
        }
    }

    public class Building_ConduitSpire : Building
    {
        private CompPowerTrader powerComp;

        public bool IsPowered => powerComp == null || powerComp.PowerOn;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            base.DeSpawn(mode);
            GameComponent_Archivium.Current?.RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder();
            string baseStr = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseStr))
            {
                sb.AppendLine(baseStr);
            }

            if (!IsPowered)
            {
                sb.Append("PP_ArchiviumCoreOffline".Translate());
                return sb.ToString().TrimEndNewlines();
            }

            if (!Spawned || Map?.listerThings == null)
            {
                return sb.ToString().TrimEndNewlines();
            }

            bool hasCore = false;
            bool hasProto = false;
            ThingDef coreDef = PersonaDefOf.PP_ArchiviumCore ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_ArchiviumCore");
            if (coreDef != null)
            {
                List<Thing> cores = Map.listerThings.ThingsOfDef(coreDef);
                for (int i = 0; i < cores.Count; i++)
                {
                    if (cores[i] is Building_ArchiviumCore c && c.Spawned && c.Faction == Faction && c.IsPowered)
                    {
                        hasCore = true;
                        break;
                    }
                }
            }

            if (!hasCore)
            {
                ThingDef protoDef = PersonaDefOf.PP_ProtoArchivium ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_ProtoArchivium");
                if (protoDef != null)
                {
                    List<Thing> protos = Map.listerThings.ThingsOfDef(protoDef);
                    for (int i = 0; i < protos.Count; i++)
                    {
                        if (protos[i] is Building_ProtoArchivium p && p.Spawned && p.Faction == Faction && p.IsPowered)
                        {
                            hasProto = true;
                            break;
                        }
                    }
                }
            }

            if (!hasCore && !hasProto)
            {
                sb.Append("PP_ConduitSpireNoHubInspect".Translate());
                return sb.ToString().TrimEndNewlines();
            }

            int maxSpires = hasCore ? ArchiviumMath.ArchiviumCoreMaxRelays : ArchiviumMath.ProtoArchiviumMaxRelays;
            int poweredSpires = GameComponent_Archivium.CountPoweredConduitSpiresOnMap(Map, Faction);
            int usedSpires = Mathf.Min(poweredSpires, maxSpires);
            if (poweredSpires > maxSpires)
            {
                sb.Append("PP_ConduitSpireCapReachedInspect".Translate(usedSpires, maxSpires));
            }
            else
            {
                sb.Append("PP_ConduitSpireActiveInspect".Translate(usedSpires, maxSpires));
            }

            return sb.ToString().TrimEndNewlines();
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos())
            {
                yield return g;
            }

            int spireNodes = ArchiviumMath.GetConfig().conduitSpireNodes;
            Gizmo uplink = ArchiviumHubUiUtility.TryMakeUplinkGizmo(
                this,
                IsPowered,
                IsPowered ? $"+{spireNodes}" : "0 (" + "PP_ArchiviumCoreOffline".Translate() + ")");
            if (uplink != null)
            {
                yield return uplink;
            }
        }
    }

    public class PlaceWorker_SingleArchiviumHubOnMap : PlaceWorker
    {
        public static bool IsHubEntityDef(BuildableDef def)
        {
            string dn = def?.defName;
            return dn == "PP_Scriptorium" || dn == "PP_ProtoArchivium" || dn == "PP_ArchiviumCore";
        }

        public static bool IsUpgradePlacementOverProto(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Thing existingThing)
        {
            string targetDn = checkingDef?.defName;
            string existingDn = existingThing?.def?.defName;
            bool validPair = (targetDn == "PP_ArchiviumCore" && (existingDn == "PP_ProtoArchivium" || existingDn == "PP_Scriptorium"))
                || (targetDn == "PP_ProtoArchivium" && existingDn == "PP_Scriptorium");
            if (!validPair)
            {
                return false;
            }

            CellRect targetRect = GenAdj.OccupiedRect(loc, rot, checkingDef.Size);
            CellRect existingRect = existingThing.OccupiedRect();
            return targetRect.Contains(existingRect.Min) && targetRect.Contains(existingRect.Max);
        }

        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            if (map?.listerThings == null || !IsHubHubCheckNeeded(checkingDef))
            {
                return true;
            }

            List<Thing> allBuildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < allBuildings.Count; i++)
            {
                Thing b = allBuildings[i];
                if (b == null || b == thingToIgnore || b == thing || b.Faction != Faction.OfPlayer)
                {
                    continue;
                }

                BuildableDef entityDef = b.def.entityDefToBuild ?? b.def;
                if (!IsHubEntityDef(entityDef))
                {
                    continue;
                }

                return "PP_OnlyOneArchiviumHubPerMap".Translate();
            }

            List<Thing> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint);
            for (int i = 0; i < blueprints.Count; i++)
            {
                Thing bp = blueprints[i];
                if (bp == null || bp == thingToIgnore || bp == thing || bp.Faction != Faction.OfPlayer)
                {
                    continue;
                }

                if (IsHubEntityDef(bp.def.entityDefToBuild))
                {
                    return "PP_OnlyOneArchiviumHubPerMap".Translate();
                }
            }

            return true;
        }

        private static bool IsHubHubCheckNeeded(BuildableDef def)
        {
            return IsHubEntityDef(def);
        }
    }
}
