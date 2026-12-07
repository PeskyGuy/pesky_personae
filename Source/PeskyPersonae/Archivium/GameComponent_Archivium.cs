using System;
using System.Collections.Generic;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace PeskyPersonae.Archivium
{
    public class GameComponent_Archivium : GameComponent
    {
        private const int TickInterval = 60;

        private readonly List<Building_CogitatorRack> activeRacksBuffer = new List<Building_CogitatorRack>();
        private readonly HashSet<Building_CogitatorRack> seenRacksBuffer = new HashSet<Building_CogitatorRack>();
        private readonly HashSet<int> linkedPawnIds = new HashSet<int>();
        private readonly List<(Pawn Pawn, int Tier)> candidateBuffer = new List<(Pawn, int)>();
        private readonly List<(Pawn Pawn, int Tier)> allPlayerPersonaeBuffer = new List<(Pawn, int)>();

        public float storedSkillPoints;
        public ArchiviumDirectiveMode activeDirective = ArchiviumDirectiveMode.Idle;
        public int nextCounterPulseTick;
        public int nextAegisSurgeTick;

        public float MaxCapacity { get; private set; }

        public float LastDailyGenerationRate { get; private set; }

        public float LastDailyDrainRate { get; private set; }

        public float LastNetDailyRate => LastDailyGenerationRate - LastDailyDrainRate;

        public int ActiveCoreCount { get; private set; }

        public int ActiveProtoCount { get; private set; }

        public int ActiveScriptoriumCount { get; private set; }

        public int ActiveRackCount { get; private set; }

        public int ActiveRelayCount { get; private set; }

        public int ActiveBoosterCount { get; private set; }

        public int TotalNodeCapacity { get; private set; }

        public int UsedNodeCapacity { get; private set; }

        public bool HasActiveCore => ActiveCoreCount > 0;

        public bool HasAnyActiveHub => ActiveCoreCount > 0 || ActiveProtoCount > 0;

        public bool HasAnyUplinkHub => HasAnyActiveHub || ActiveScriptoriumCount > 0;

        public static GameComponent_Archivium Current => Verse.Current.Game?.GetComponent<GameComponent_Archivium>();

        public GameComponent_Archivium(Game game)
        {
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public override void GameComponentTick()
        {
            int tick = Find.TickManager?.TicksGame ?? 0;
            if (tick % TickInterval != 0)
            {
                return;
            }

            RecalculateNetworkState(applyGeneration: true, deltaTicks: TickInterval);
        }

        public static bool IsPawnLinked(Pawn pawn)
        {
            if (pawn == null)
            {
                return false;
            }

            if (PersonaUtility.TryGetCoreTier(pawn, out int tier) && tier >= 4)
            {
                return true;
            }

            Faction playerFaction = Verse.Current.Game != null ? Faction.OfPlayerSilentFail : null;
            if (playerFaction != null && pawn.Faction != playerFaction)
            {
                return true;
            }

            GameComponent_Archivium arch = Current;
            if (arch == null)
            {
                return true;
            }

            return arch.linkedPawnIds.Contains(pawn.thingIDNumber);
        }

        public static int AllocateNodeLinks(
            IList<(int ThingId, int CoreTier)> candidates,
            int nodeCapacity,
            HashSet<int> outLinkedIds)
        {
            if (candidates == null || candidates.Count == 0)
            {
                return 0;
            }

            var expanded = new List<(int ThingId, int CoreTier, bool HasTransponder)>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
            {
                expanded.Add((candidates[i].ThingId, candidates[i].CoreTier, false));
            }

            return AllocateNodeLinks(expanded, nodeCapacity, outLinkedIds);
        }

        public static int AllocateNodeLinks(
            IList<(int ThingId, int CoreTier, bool HasTransponder)> candidates,
            int nodeCapacity,
            HashSet<int> outLinkedIds)
        {
            if (candidates == null || candidates.Count == 0)
            {
                return 0;
            }

            var sorted = new List<(int ThingId, int CoreTier, bool HasTransponder)>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
            {
                sorted.Add(candidates[i]);
            }

            sorted.Sort((a, b) =>
            {
                int cmp = b.CoreTier.CompareTo(a.CoreTier);
                return cmp != 0 ? cmp : a.ThingId.CompareTo(b.ThingId);
            });

            int used = 0;
            int cap = Math.Max(0, nodeCapacity);
            for (int i = 0; i < sorted.Count; i++)
            {
                var item = sorted[i];
                int cost = ArchiviumMath.GetEffectiveNodeCost(item.CoreTier, item.HasTransponder);
                if (cost <= 0)
                {
                    outLinkedIds?.Add(item.ThingId);
                    continue;
                }

                if (used + cost <= cap)
                {
                    used += cost;
                    outLinkedIds?.Add(item.ThingId);
                }
            }

            return used;
        }

        public static int CountPoweredConduitSpiresOnMap(Map map, Faction faction)
        {
            if (map?.listerThings == null)
            {
                return 0;
            }

            ThingDef spireDef = PersonaDefOf.PP_ConduitSpire ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_ConduitSpire");
            if (spireDef == null)
            {
                return 0;
            }

            List<Thing> spires = map.listerThings.ThingsOfDef(spireDef);
            if (spires == null || spires.Count == 0)
            {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < spires.Count; i++)
            {
                Thing t = spires[i];
                if (t == null || !t.Spawned || t.Faction != faction)
                {
                    continue;
                }

                CompPowerTrader power = t.TryGetComp<CompPowerTrader>();
                if (power == null || power.PowerOn)
                {
                    count++;
                }
            }

            return count;
        }

        public static int CountPoweredUplinkBoostersOnMap(Map map, Faction faction)
        {
            if (map?.listerThings == null)
            {
                return 0;
            }

            ThingDef boosterDef = PersonaDefOf.PP_UplinkBooster ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_UplinkBooster");
            if (boosterDef == null)
            {
                return 0;
            }

            List<Thing> boosters = map.listerThings.ThingsOfDef(boosterDef);
            if (boosters == null || boosters.Count == 0)
            {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < boosters.Count; i++)
            {
                Thing t = boosters[i];
                if (t == null || !t.Spawned || t.Faction != faction)
                {
                    continue;
                }

                CompPowerTrader power = t.TryGetComp<CompPowerTrader>();
                if (power == null || power.PowerOn)
                {
                    count++;
                }
            }

            return count;
        }

        public static List<Thing> GetActiveConduitSpiresOnMap(Map map, Faction faction, int maxCount)
        {
            var result = new List<Thing>();
            if (maxCount <= 0 || map?.listerThings == null)
            {
                return result;
            }

            ThingDef spireDef = PersonaDefOf.PP_ConduitSpire ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_ConduitSpire");
            if (spireDef == null)
            {
                return result;
            }

            List<Thing> spires = map.listerThings.ThingsOfDef(spireDef);
            if (spires == null)
            {
                return result;
            }

            for (int i = 0; i < spires.Count && result.Count < maxCount; i++)
            {
                Thing t = spires[i];
                if (t == null || !t.Spawned || t.Faction != faction)
                {
                    continue;
                }

                CompPowerTrader power = t.TryGetComp<CompPowerTrader>();
                if (power == null || power.PowerOn)
                {
                    result.Add(t);
                }
            }

            return result;
        }

        public void SetDirective(ArchiviumDirectiveMode mode)
        {
            activeDirective = mode;
            RecalculateNetworkState(applyGeneration: false, deltaTicks: 0);
        }

        public int GetCounterPulseRemainingTicks()
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            return Math.Max(0, nextCounterPulseTick - now);
        }

        public int GetAegisSurgeRemainingTicks()
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            return Math.Max(0, nextAegisSurgeTick - now);
        }

        public bool TryFireCounterPulse(Building hub, bool isCore)
        {
            if (hub == null || !hub.Spawned || hub.Map == null)
            {
                return false;
            }

            float cost = isCore ? ArchiviumMath.CounterPulseCoreCost : ArchiviumMath.CounterPulseProtoCost;
            if (GetCounterPulseRemainingTicks() > 0 || storedSkillPoints + 0.001f < cost)
            {
                return false;
            }

            TryConsumeSkillPoints(cost);
            int now = Find.TickManager?.TicksGame ?? 0;
            nextCounterPulseTick = now + ArchiviumMath.CounterPulseCooldownTicks;

            Map map = hub.Map;
            float batteryRestore = isCore ? ArchiviumMath.CounterPulseCoreBatteryRestore : ArchiviumMath.CounterPulseProtoBatteryRestore;
            int cleansedCount = CleanseAndRestoreFriendlyPersonae(map, hub.Faction, batteryRestore, applyAegisSurge: false);

            int maxSpires = isCore ? ArchiviumMath.ArchiviumCoreMaxRelays : ArchiviumMath.ProtoArchiviumMaxRelays;
            List<Thing> emitters = GetActiveConduitSpiresOnMap(map, hub.Faction, maxSpires);
            float hubRadius = isCore ? ArchiviumMath.CounterPulseCoreHubRadius : ArchiviumMath.CounterPulseProtoHubRadius;
            float spireRadius = isCore ? ArchiviumMath.CounterPulseCoreSpireRadius : ArchiviumMath.CounterPulseProtoSpireRadius;
            float empDmg = isCore ? ArchiviumMath.CounterPulseCoreEmpDamage : ArchiviumMath.CounterPulseProtoEmpDamage;
            int stunTicks = isCore ? ArchiviumMath.CounterPulseCoreStunTicks : ArchiviumMath.CounterPulseProtoStunTicks;

            EmitPulseVisuals(hub, emitters, map, isCore ? 9.0f : 6.5f);
            int stunnedHostiles = StrikeHostilesAroundEmitters(
                hub,
                emitters,
                map,
                hubRadius,
                spireRadius,
                empDmg,
                burnDmg: 0f,
                stunTicks: stunTicks);

            Messages.Message(
                "PP_CounterPulseFiredMsg".Translate(hub.LabelCap, cleansedCount, stunnedHostiles),
                hub,
                MessageTypeDefOf.PositiveEvent,
                historical: false);
            return true;
        }

        public bool TryFireAegisSurge(Building_ArchiviumCore core)
        {
            if (core == null || !core.Spawned || core.Map == null)
            {
                return false;
            }

            if (GetAegisSurgeRemainingTicks() > 0 || storedSkillPoints + 0.001f < ArchiviumMath.AegisSurgeCost)
            {
                return false;
            }

            TryConsumeSkillPoints(ArchiviumMath.AegisSurgeCost);
            int now = Find.TickManager?.TicksGame ?? 0;
            nextAegisSurgeTick = now + ArchiviumMath.AegisSurgeCooldownTicks;

            Map map = core.Map;
            int surgedCount = CleanseAndRestoreFriendlyPersonae(
                map,
                core.Faction,
                ArchiviumMath.AegisSurgeBatteryRestore,
                applyAegisSurge: true);

            List<Thing> emitters = GetActiveConduitSpiresOnMap(map, core.Faction, ArchiviumMath.ArchiviumCoreMaxRelays);
            EmitPulseVisuals(core, emitters, map, 10.5f);
            int struckHostiles = StrikeHostilesAroundEmitters(
                core,
                emitters,
                map,
                ArchiviumMath.AegisSurgeArcRadius,
                ArchiviumMath.AegisSurgeArcRadius,
                ArchiviumMath.AegisSurgeEmpDamage,
                ArchiviumMath.AegisSurgeBurnDamage,
                stunTicks: 240);

            Messages.Message(
                "PP_AegisSurgeFiredMsg".Translate(surgedCount, struckHostiles),
                core,
                MessageTypeDefOf.PositiveEvent,
                historical: false);
            return true;
        }

        private int CleanseAndRestoreFriendlyPersonae(Map map, Faction faction, float batteryRestore, bool applyAegisSurge)
        {
            IReadOnlyList<Pawn> pawns = map?.mapPawns?.AllPawnsSpawned;
            if (pawns == null || pawns.Count == 0)
            {
                return 0;
            }

            HediffDef empShockDef = PersonaDefOf.PP_EmpShock ?? DefDatabase<HediffDef>.GetNamedSilentFail("PP_EmpShock");
            HediffDef surgeDef = applyAegisSurge
                ? (PersonaDefOf.PP_ArchiviumAegisSurge ?? DefDatabase<HediffDef>.GetNamedSilentFail("PP_ArchiviumAegisSurge"))
                : null;

            int affected = 0;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead || p.Faction != faction || !PersonaUtility.HasMechanicalPhysiology(p))
                {
                    continue;
                }

                if (!IsPawnLinked(p))
                {
                    continue;
                }

                affected++;
                if (empShockDef != null)
                {
                    Hediff shock = p.health?.hediffSet?.GetFirstHediffOfDef(empShockDef);
                    if (shock != null)
                    {
                        p.health.RemoveHediff(shock);
                    }
                }

                p.stances?.stunner?.StopStun();

                Need_PersonaPower powerNeed = p.needs?.TryGetNeed<Need_PersonaPower>();
                if (powerNeed != null && batteryRestore > 0f)
                {
                    powerNeed.CurLevel = Mathf.Clamp01(powerNeed.CurLevel + batteryRestore);
                }

                if (surgeDef != null && p.health != null)
                {
                    Hediff existing = p.health.hediffSet?.GetFirstHediffOfDef(surgeDef);
                    if (existing == null)
                    {
                        existing = p.health.AddHediff(surgeDef);
                    }

                    HediffComp_Disappears disappears = existing?.TryGetComp<HediffComp_Disappears>();
                    if (disappears != null)
                    {
                        disappears.ticksToDisappear = ArchiviumMath.AegisSurgeDurationTicks;
                    }
                }

                if (FleckDefOf.ExplosionFlash != null)
                {
                    FleckMaker.Static(p.DrawPos, map, FleckDefOf.ExplosionFlash, 1.4f);
                }
            }

            return affected;
        }

        private static void EmitPulseVisuals(Building hub, List<Thing> emitters, Map map, float hubScale)
        {
            if (map == null)
            {
                return;
            }

            if (FleckDefOf.PsycastAreaEffect != null)
            {
                FleckMaker.Static(hub.TrueCenter(), map, FleckDefOf.PsycastAreaEffect, hubScale);
            }
            if (FleckDefOf.ExplosionFlash != null)
            {
                FleckMaker.Static(hub.TrueCenter(), map, FleckDefOf.ExplosionFlash, hubScale * 0.7f);
            }
            SoundDefOf.EnergyShield_Reset?.PlayOneShot(new TargetInfo(hub.Position, map));

            if (emitters == null)
            {
                return;
            }

            for (int i = 0; i < emitters.Count; i++)
            {
                Thing s = emitters[i];
                if (s == null || !s.Spawned)
                {
                    continue;
                }

                if (FleckDefOf.PsycastAreaEffect != null)
                {
                    FleckMaker.Static(s.TrueCenter(), map, FleckDefOf.PsycastAreaEffect, 4.2f);
                }
                if (FleckDefOf.ExplosionFlash != null)
                {
                    FleckMaker.Static(s.TrueCenter(), map, FleckDefOf.ExplosionFlash, 2.8f);
                }
            }
        }

        private static int StrikeHostilesAroundEmitters(
            Building hub,
            List<Thing> emitters,
            Map map,
            float hubRadius,
            float spireRadius,
            float empDmg,
            float burnDmg,
            int stunTicks)
        {
            IReadOnlyList<Pawn> allPawns = map?.mapPawns?.AllPawnsSpawned;
            if (allPawns == null || allPawns.Count == 0)
            {
                return 0;
            }

            float hubRadSq = hubRadius * hubRadius;
            float spireRadSq = spireRadius * spireRadius;
            IntVec3 hubPos = hub.Position;
            Faction hubFaction = hub.Faction ?? Faction.OfPlayerSilentFail;

            var targets = new List<(Pawn Target, Vector3 SourceDrawPos)>();
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn p = allPawns[i];
                if (p == null || p.Dead || !p.Spawned || hubFaction == null || !p.HostileTo(hubFaction))
                {
                    continue;
                }

                Vector3 sourcePos = default;
                bool inRange = (p.Position - hubPos).LengthHorizontalSquared <= hubRadSq;
                if (inRange)
                {
                    sourcePos = hub.TrueCenter();
                }
                else if (emitters != null)
                {
                    for (int s = 0; s < emitters.Count; s++)
                    {
                        Thing spire = emitters[s];
                        if (spire != null && spire.Spawned && (p.Position - spire.Position).LengthHorizontalSquared <= spireRadSq)
                        {
                            inRange = true;
                            sourcePos = spire.TrueCenter();
                            break;
                        }
                    }
                }

                if (inRange)
                {
                    targets.Add((p, sourcePos));
                }
            }

            for (int i = 0; i < targets.Count; i++)
            {
                (Pawn target, Vector3 srcPos) = targets[i];
                if (target == null || target.Dead || !target.Spawned)
                {
                    continue;
                }

                if (FleckDefOf.LineEMP != null)
                {
                    FleckMaker.ConnectingLine(srcPos, target.DrawPos, FleckDefOf.LineEMP, map);
                }

                if (empDmg > 0f && DamageDefOf.EMP != null)
                {
                    target.TakeDamage(new DamageInfo(DamageDefOf.EMP, empDmg, 2f, -1f, hub));
                }

                if (!target.Dead && burnDmg > 0f && DamageDefOf.Burn != null)
                {
                    target.TakeDamage(new DamageInfo(DamageDefOf.Burn, burnDmg, 1.5f, -1f, hub));
                }

                if (!target.Dead && stunTicks > 0)
                {
                    target.stances?.stunner?.StunFor(stunTicks, hub, addBattleLog: false);
                }
            }

            return targets.Count;
        }

        public void RecalculateNetworkState(bool applyGeneration, int deltaTicks)
        {
            activeRacksBuffer.Clear();
            seenRacksBuffer.Clear();
            linkedPawnIds.Clear();

            int coreCount = 0;
            int protoCount = 0;
            int scriptoriumCount = 0;
            int coreLinkedRelays = 0;
            int protoLinkedRelays = 0;
            int activeRelaysTotal = 0;
            int activeBoostersTotal = 0;
            int totalHomeNodeCap = 0;
            bool hasPlayerHomeMap = false;

            List<Map> maps = Find.Maps;
            ThingDef coreDef = PersonaDefOf.PP_ArchiviumCore ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_ArchiviumCore");
            ThingDef protoDef = PersonaDefOf.PP_ProtoArchivium ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_ProtoArchivium");
            ThingDef scriptoriumDef = PersonaDefOf.PP_Scriptorium ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Scriptorium");
            Faction playerFaction = Verse.Current.Game != null ? Faction.OfPlayerSilentFail : null;

            var hubbedMapIds = new HashSet<int>();

            if (maps != null)
            {
                for (int m = 0; m < maps.Count; m++)
                {
                    Map map = maps[m];
                    if (map?.listerThings == null)
                    {
                        continue;
                    }

                    if (map.IsPlayerHome)
                    {
                        hasPlayerHomeMap = true;
                    }

                    bool mapHasCore = false;
                    bool mapHasProto = false;
                    bool mapHasScriptorium = false;

                    if (coreDef != null)
                    {
                        List<Thing> cores = map.listerThings.ThingsOfDef(coreDef);
                        for (int i = 0; i < cores.Count; i++)
                        {
                            if (!(cores[i] is Building_ArchiviumCore core)
                                || !core.Spawned
                                || core.Faction != playerFaction
                                || !core.IsPowered)
                            {
                                continue;
                            }

                            coreCount++;
                            mapHasCore = true;
                            List<Thing> linked = core.LinkedFacilities;
                            if (linked == null)
                            {
                                continue;
                            }

                            for (int j = 0; j < linked.Count; j++)
                            {
                                if (linked[j] is Building_CogitatorRack rack
                                    && rack.Spawned
                                    && rack.Faction == playerFaction
                                    && rack.IsPowered
                                    && seenRacksBuffer.Add(rack))
                                {
                                    activeRacksBuffer.Add(rack);
                                }
                            }
                        }
                    }

                    if (!mapHasCore && protoDef != null)
                    {
                        List<Thing> protos = map.listerThings.ThingsOfDef(protoDef);
                        for (int i = 0; i < protos.Count; i++)
                        {
                            if (!(protos[i] is Building_ProtoArchivium proto)
                                || !proto.Spawned
                                || proto.Faction != playerFaction
                                || !proto.IsPowered)
                            {
                                continue;
                            }

                            protoCount++;
                            mapHasProto = true;
                        }
                    }

                    if (!mapHasCore && !mapHasProto && scriptoriumDef != null)
                    {
                        List<Thing> scriptoria = map.listerThings.ThingsOfDef(scriptoriumDef);
                        for (int i = 0; i < scriptoria.Count; i++)
                        {
                            if (!(scriptoria[i] is Building_Scriptorium scriptorium)
                                || !scriptorium.Spawned
                                || scriptorium.Faction != playerFaction
                                || !scriptorium.IsPowered)
                            {
                                continue;
                            }

                            scriptoriumCount++;
                            mapHasScriptorium = true;
                        }
                    }

                    if (mapHasCore || mapHasProto || mapHasScriptorium)
                    {
                        int rawSpires = CountPoweredConduitSpiresOnMap(map, playerFaction);
                        int maxSpires = mapHasCore
                            ? ArchiviumMath.ArchiviumCoreMaxRelays
                            : (mapHasProto ? ArchiviumMath.ProtoArchiviumMaxRelays : ArchiviumMath.GetConfig().scriptoriumMaxRelays);
                        int usedSpires = Math.Min(rawSpires, maxSpires);
                        activeRelaysTotal += usedSpires;
                        int rawBoosters = CountPoweredUplinkBoostersOnMap(map, playerFaction);
                        int maxBoosters = ArchiviumMath.GetConfig().maxUplinkBoosters;
                        int usedBoosters = Math.Min(rawBoosters, maxBoosters);
                        activeBoostersTotal += usedBoosters;
                        if (mapHasCore)
                        {
                            coreLinkedRelays += usedSpires;
                        }
                        else if (mapHasProto)
                        {
                            protoLinkedRelays += usedSpires;
                        }

                        hubbedMapIds.Add(map.uniqueID);
                        totalHomeNodeCap += ArchiviumMath.ComputeHubNodeCapacity(mapHasCore, mapHasProto, mapHasScriptorium, usedSpires, usedBoosters);
                    }
                }
            }

            ActiveCoreCount = coreCount;
            ActiveProtoCount = protoCount;
            ActiveScriptoriumCount = scriptoriumCount;
            ActiveRelayCount = activeRelaysTotal;
            ActiveBoosterCount = activeBoostersTotal;

            int maxAllowedRacks = coreCount * ArchiviumMath.MaxRacksPerCore;
            if (activeRacksBuffer.Count > maxAllowedRacks)
            {
                activeRacksBuffer.Sort((a, b) => b.EffectiveBaseWeight.CompareTo(a.EffectiveBaseWeight));
                for (int i = maxAllowedRacks; i < activeRacksBuffer.Count; i++)
                {
                    activeRacksBuffer[i].UpdateCachedTelemetry(-1, 0f);
                }
                activeRacksBuffer.RemoveRange(maxAllowedRacks, activeRacksBuffer.Count - maxAllowedRacks);
            }

            ActiveRackCount = coreCount > 0 ? activeRacksBuffer.Count : 0;
            MaxCapacity = ArchiviumMath.ComputeNetworkMaxCapacity(
                ActiveCoreCount,
                ActiveProtoCount,
                ActiveRackCount,
                coreLinkedRelays,
                protoLinkedRelays);

            int effectiveHomeNodeCap = ArchiviumMath.ResolveEffectiveHomeNodeCapacity(totalHomeNodeCap, hasPlayerHomeMap);
            UpdateArchiviumPawnLinks(maps, hubbedMapIds, effectiveHomeNodeCap);

            if (!HasAnyActiveHub)
            {
                LastDailyGenerationRate = 0f;
                LastDailyDrainRate = 0f;
                activeDirective = ArchiviumDirectiveMode.Idle;
                for (int i = 0; i < activeRacksBuffer.Count; i++)
                {
                    activeRacksBuffer[i].UpdateCachedTelemetry(-1, 0f);
                }
                SyncDirectiveHediffs();
                return;
            }

            float totalDaily = ArchiviumMath.ComputeHubPassiveEngramsPerDay(ActiveCoreCount, ActiveProtoCount);

            if (coreCount > 0)
            {
                activeRacksBuffer.Sort((a, b) => b.EffectiveBaseWeight.CompareTo(a.EffectiveBaseWeight));
                float decayStep = applyGeneration && deltaTicks > 0
                    ? ArchiviumMath.RackMaintenanceDecayPerDay * (deltaTicks / ArchiviumMath.TicksPerDay)
                    : 0f;

                for (int i = 0; i < activeRacksBuffer.Count; i++)
                {
                    Building_CogitatorRack rack = activeRacksBuffer[i];
                    if (decayStep > 0f)
                    {
                        rack.ApplyMaintenanceDecay(decayStep);
                    }

                    float rackDaily = ArchiviumMath.ComputeRackSpPerDay(i, rack.maintenance, rack.IsOverheated);
                    rack.UpdateCachedTelemetry(i, rackDaily);
                    totalDaily += rackDaily;
                }
            }
            else
            {
                for (int i = 0; i < activeRacksBuffer.Count; i++)
                {
                    activeRacksBuffer[i].UpdateCachedTelemetry(-1, 0f);
                }
            }

            LastDailyGenerationRate = totalDaily;

            if (applyGeneration && deltaTicks > 0 && totalDaily > 0f && storedSkillPoints < MaxCapacity)
            {
                float gained = totalDaily * (deltaTicks / ArchiviumMath.TicksPerDay);
                AddSkillPoints(gained);
            }

            float drainDaily = ArchiviumMath.GetDirectiveDrainPerDay(activeDirective, HasActiveCore);
            if (activeDirective != ArchiviumDirectiveMode.Idle && storedSkillPoints <= 0f)
            {
                activeDirective = ArchiviumDirectiveMode.Idle;
                drainDaily = 0f;
                if (applyGeneration)
                {
                    Messages.Message("PP_ArchiviumDirectiveDepleted".Translate(), MessageTypeDefOf.CautionInput, historical: false);
                }
            }
            else if (applyGeneration && deltaTicks > 0 && drainDaily > 0f)
            {
                float needed = drainDaily * (deltaTicks / ArchiviumMath.TicksPerDay);
                TryConsumeSkillPoints(needed);
                if (storedSkillPoints <= 0f)
                {
                    activeDirective = ArchiviumDirectiveMode.Idle;
                    drainDaily = 0f;
                    Messages.Message("PP_ArchiviumDirectiveDepleted".Translate(), MessageTypeDefOf.CautionInput, historical: false);
                }
            }

            LastDailyDrainRate = drainDaily;
            SyncDirectiveHediffs();
        }

        private void UpdateArchiviumPawnLinks(List<Map> maps, HashSet<int> hubbedMapIds, int homeNodeCap)
        {
            TotalNodeCapacity = homeNodeCap;
            int homeUsed = 0;

            candidateBuffer.Clear();
            allPlayerPersonaeBuffer.Clear();

            if (maps != null)
            {
                for (int m = 0; m < maps.Count; m++)
                {
                    Map map = maps[m];
                    List<Pawn> colonists = map?.mapPawns?.FreeColonistsSpawned;
                    if (colonists == null || colonists.Count == 0)
                    {
                        continue;
                    }

                    bool isHubbed = hubbedMapIds.Contains(map.uniqueID) || map.IsPlayerHome;
                    if (isHubbed)
                    {
                        for (int i = 0; i < colonists.Count; i++)
                        {
                            Pawn p = colonists[i];
                            if (p != null && !p.Dead && PersonaUtility.TryGetCoreTier(p, out int tier))
                            {
                                candidateBuffer.Add((p, tier));
                                allPlayerPersonaeBuffer.Add((p, tier));
                            }
                        }
                    }
                    else
                    {
                        AllocateFieldGroup(colonists, allPlayerPersonaeBuffer);
                    }
                }
            }

            if (candidateBuffer.Count > 0)
            {
                var idsAndTiers = new List<(int, int, bool)>(candidateBuffer.Count);
                for (int i = 0; i < candidateBuffer.Count; i++)
                {
                    Pawn cp = candidateBuffer[i].Pawn;
                    idsAndTiers.Add((cp.thingIDNumber, candidateBuffer[i].Tier, PeskyPersonae.Health.PersonaUtilityBionics.HasArchiviumTransponder(cp)));
                }
                homeUsed = AllocateNodeLinks(idsAndTiers, homeNodeCap, linkedPawnIds);
            }

            UsedNodeCapacity = homeUsed;

            List<Caravan> caravans = Find.WorldObjects?.Caravans;
            if (caravans != null)
            {
                for (int c = 0; c < caravans.Count; c++)
                {
                    Caravan car = caravans[c];
                    if (car == null || car.Faction != Faction.OfPlayer)
                    {
                        continue;
                    }

                    AllocateFieldGroup(car.PawnsListForReading, allPlayerPersonaeBuffer);
                }
            }

            HediffDef unlinkedDef = PersonaDefOf.PP_ArchiviumUnlinked
                ?? DefDatabase<HediffDef>.GetNamedSilentFail("PP_ArchiviumUnlinked");
            if (unlinkedDef != null)
            {
                for (int i = 0; i < allPlayerPersonaeBuffer.Count; i++)
                {
                    (Pawn p, int tier) = allPlayerPersonaeBuffer[i];
                    SyncUnlinkedHediff(p, tier, linkedPawnIds.Contains(p.thingIDNumber), unlinkedDef);
                }
            }
        }

        private void SyncDirectiveHediffs()
        {
            if (allPlayerPersonaeBuffer.Count == 0)
            {
                return;
            }

            HediffDef laborProto = PersonaDefOf.PP_ArchiviumDirective_Labor_Proto
                ?? DefDatabase<HediffDef>.GetNamedSilentFail("PP_ArchiviumDirective_Labor_Proto");
            HediffDef laborCore = PersonaDefOf.PP_ArchiviumDirective_Labor_Core
                ?? DefDatabase<HediffDef>.GetNamedSilentFail("PP_ArchiviumDirective_Labor_Core");
            HediffDef aegisProto = PersonaDefOf.PP_ArchiviumDirective_Aegis_Proto
                ?? DefDatabase<HediffDef>.GetNamedSilentFail("PP_ArchiviumDirective_Aegis_Proto");
            HediffDef aegisCore = PersonaDefOf.PP_ArchiviumDirective_Aegis_Core
                ?? DefDatabase<HediffDef>.GetNamedSilentFail("PP_ArchiviumDirective_Aegis_Core");

            HediffDef desiredDef = null;
            if (HasAnyActiveHub && storedSkillPoints > 0f)
            {
                if (activeDirective == ArchiviumDirectiveMode.LaborOverclock)
                {
                    desiredDef = HasActiveCore ? laborCore : laborProto;
                }
                else if (activeDirective == ArchiviumDirectiveMode.CombatAegis)
                {
                    desiredDef = HasActiveCore ? aegisCore : aegisProto;
                }
            }

            HediffDef[] allDirectiveDefs = { laborProto, laborCore, aegisProto, aegisCore };
            for (int i = 0; i < allPlayerPersonaeBuffer.Count; i++)
            {
                (Pawn p, int tier) = allPlayerPersonaeBuffer[i];
                HediffSet hs = p?.health?.hediffSet;
                if (hs == null)
                {
                    continue;
                }

                bool linked = tier >= 4 || linkedPawnIds.Contains(p.thingIDNumber);
                HediffDef targetForPawn = linked ? desiredDef : null;

                for (int d = 0; d < allDirectiveDefs.Length; d++)
                {
                    HediffDef def = allDirectiveDefs[d];
                    if (def == null)
                    {
                        continue;
                    }

                    Hediff existing = hs.GetFirstHediffOfDef(def);
                    if (def == targetForPawn)
                    {
                        if (existing == null)
                        {
                            p.health.AddHediff(def);
                        }
                    }
                    else if (existing != null)
                    {
                        p.health.RemoveHediff(existing);
                    }
                }
            }
        }

        private void AllocateFieldGroup(List<Pawn> groupPawns, List<(Pawn, int)> allPlayerPersonae)
        {
            if (groupPawns == null || groupPawns.Count == 0)
            {
                return;
            }

            int relayCap = 0;
            var groupCandidates = new List<(int, int, bool)>();
            for (int i = 0; i < groupPawns.Count; i++)
            {
                Pawn p = groupPawns[i];
                if (p == null || p.Dead || p.Faction != Faction.OfPlayer || !PersonaUtility.TryGetCoreTier(p, out int tier))
                {
                    continue;
                }

                allPlayerPersonae.Add((p, tier));
                groupCandidates.Add((p.thingIDNumber, tier, PeskyPersonae.Health.PersonaUtilityBionics.HasArchiviumTransponder(p)));
                if (tier >= 4 && !p.Downed)
                {
                    relayCap += ArchiviumMath.LegatusMobileRelayNodes;
                }
            }

            if (groupCandidates.Count > 0)
            {
                AllocateNodeLinks(groupCandidates, relayCap, linkedPawnIds);
            }
        }

        public static bool ShouldApplyUnlinkedHediff(int coreTier, bool isLinked, out float targetSeverity)
        {
            if (coreTier >= 1 && coreTier <= 3 && !isLinked)
            {
                targetSeverity = coreTier;
                return true;
            }

            targetSeverity = 0f;
            return false;
        }

        public static void SyncUnlinkedHediff(Pawn pawn, int coreTier, bool isLinked, HediffDef unlinkedDef)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            if (hediffSet == null || unlinkedDef == null)
            {
                return;
            }

            bool shouldHave = ShouldApplyUnlinkedHediff(coreTier, isLinked, out float targetSeverity);
            Hediff existing = hediffSet.GetFirstHediffOfDef(unlinkedDef);
            if (shouldHave)
            {
                if (existing == null)
                {
                    existing = pawn.health.AddHediff(unlinkedDef);
                }

                if (existing != null)
                {
                    existing.Severity = targetSeverity;
                }
            }
            else if (existing != null)
            {
                pawn.health.RemoveHediff(existing);
            }
        }

        public float AddSkillPoints(float amount)
        {
            if (amount <= 0f)
            {
                return 0f;
            }

            float cap = MaxCapacity > 0f ? MaxCapacity : ArchiviumMath.BaseCoreCapacity;
            float before = storedSkillPoints;
            float next = before + amount;
            storedSkillPoints = next > cap ? cap : next;
            return Math.Max(0f, storedSkillPoints - before);
        }

        public float TryConsumeSkillPoints(float amount)
        {
            if (amount <= 0f || storedSkillPoints <= 0f)
            {
                return 0f;
            }

            float taken = amount > storedSkillPoints ? storedSkillPoints : amount;
            storedSkillPoints -= taken;
            if (storedSkillPoints < 0.0001f)
            {
                storedSkillPoints = 0f;
            }

            return taken;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref storedSkillPoints, "storedSkillPoints", 0f);
            Scribe_Values.Look(ref activeDirective, "activeDirective", ArchiviumDirectiveMode.Idle);
            Scribe_Values.Look(ref nextCounterPulseTick, "nextCounterPulseTick", 0);
            Scribe_Values.Look(ref nextAegisSurgeTick, "nextAegisSurgeTick", 0);
        }
    }
}
