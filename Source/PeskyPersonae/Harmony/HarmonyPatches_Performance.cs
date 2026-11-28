using System;
using System.Collections.Generic;
using HarmonyLib;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace PeskyPersonae.HarmonyPatches
{
    public static class HarmonyPatches_Performance
    {
        private const sbyte ThingStateDestroyed = -2;

        private static readonly AccessTools.FieldRef<Thing, sbyte> ThingMapIndexOrState =
            AccessTools.FieldRefAccess<Thing, sbyte>("mapIndexOrState");

        private static readonly AccessTools.FieldRef<WorldPawns, HashSet<Pawn>> WorldPawnsDead =
            AccessTools.FieldRefAccess<WorldPawns, HashSet<Pawn>>("pawnsDead");

        private static readonly AccessTools.FieldRef<Map, List<Thing>> MapLoadedFullThings =
            AccessTools.FieldRefAccess<Map, List<Thing>>("loadedFullThings");

        private static readonly AccessTools.FieldRef<MentalBreaker, Pawn> MentalBreakerPawn =
            AccessTools.FieldRefAccess<MentalBreaker, Pawn>("pawn");

        private static readonly AccessTools.FieldRef<ColonistBar, List<ColonistBar.Entry>> ColonistBarEntries =
            AccessTools.FieldRefAccess<ColonistBar, List<ColonistBar.Entry>>("cachedEntries");

        [HarmonyPatch(typeof(MentalBreaker), nameof(MentalBreaker.CanDoRandomMentalBreaks), MethodType.Getter)]
        public static class Patch_MentalBreaker_CanDoRandomMentalBreaks
        {
            public static void Postfix(MentalBreaker __instance, ref bool __result)
            {
                if (!__result)
                {
                    return;
                }

                Pawn pawn = MentalBreakerPawn(__instance);
                if (PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext)
                    && ext.moodMode == PersonaMoodMode.Disabled)
                {
                    __result = false;
                }
            }
        }

        public static bool IsPersonaCorpseDef(ThingDef corpseDef)
        {
            if (corpseDef == null)
            {
                return false;
            }

            if (corpseDef.ingestible?.sourceDef != null && PersonaUtility.TryGetTierExtension(corpseDef.ingestible.sourceDef, out _))
            {
                return true;
            }

            return corpseDef.defName != null && corpseDef.defName.StartsWith("Corpse_PP_Frame_", StringComparison.Ordinal);
        }

        public static string ResolveLowTierDeadCriticalReason(Pawn pawn, string currentReason)
        {
            if (currentReason != "Colonist"
                || pawn == null
                || !pawn.Dead
                || !PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext)
                || !ext.skipWorldPawnRetention)
            {
                return currentReason;
            }

            // Never let WorldPawnGC discard a dead Persona while its corpse or any live reference still exists.
            if (!pawn.Corpse.DestroyedOrNull())
            {
                return "CorpseExists";
            }

            if (pawn.SpawnedOrAnyParentSpawned)
            {
                return "Spawned";
            }

            if (pawn.relations != null && pawn.relations.RelatedToAnyoneOrAnyoneRelatedToMe)
            {
                return "Colonist";
            }

            if (Current.Game == null)
            {
                return null;
            }

            if (PawnGenerator.IsBeingGenerated(pawn))
            {
                return "Generating";
            }

            if (PawnUtility.IsFactionLeader(pawn))
            {
                return "FactionLeader";
            }

            if (PawnUtility.IsKidnappedPawn(pawn))
            {
                return "Kidnapped";
            }

            if (CaravanUtility.IsCaravanMember(pawn))
            {
                return "CaravanMember";
            }

            if (PawnUtility.IsTravelingInTransportPodWorldObject(pawn))
            {
                return "TransportPod";
            }

            if (PawnUtility.ForSaleBySettlement(pawn))
            {
                return "ForSale";
            }

            WorldPawns worldPawns = Find.WorldPawns;
            if (worldPawns != null)
            {
                if (worldPawns.ForcefullyKeptPawns.Contains(pawn))
                {
                    return "ForceKept";
                }

                if (worldPawns.PawnSourced(pawn))
                {
                    return "CompPawnSource";
                }
            }

            if (Current.ProgramState == ProgramState.Playing)
            {
                if (Find.PlayLog != null && Find.PlayLog.AnyEntryConcerns(pawn))
                {
                    return "InPlayLog";
                }

                if (Find.BattleLog != null && Find.BattleLog.AnyEntryConcerns(pawn))
                {
                    return "InBattleLog";
                }

                if (Find.TaleManager != null && Find.TaleManager.AnyActiveTaleConcerns(pawn))
                {
                    return "InActiveTale";
                }
            }

            if (QuestUtility.IsReservedByQuestOrQuestBeingGenerated(pawn))
            {
                return "ReservedByQuest";
            }

            return null;
        }

        public static bool RecoverDiscardedPersonaPawn(Pawn pawn, WorldPawns worldPawns)
        {
            if (pawn == null || worldPawns == null || !PersonaUtility.IsPersonaPawn(pawn))
            {
                return false;
            }

            if (!pawn.Discarded && (!pawn.Dead || worldPawns.Contains(pawn)))
            {
                return false;
            }

            if (pawn.Discarded)
            {
                ThingMapIndexOrState(pawn) = ThingStateDestroyed;
            }

            if (!worldPawns.Contains(pawn))
            {
                WorldPawnsDead(worldPawns)?.Add(pawn);
            }

            return true;
        }

        public static int RecoverDiscardedPersonaCorpses(Game game)
        {
            WorldPawns worldPawns = game?.World?.worldPawns;
            if (worldPawns == null)
            {
                return 0;
            }

            int recovered = 0;
            var buffer = new List<Corpse>();

            List<Map> maps = game.Maps;
            if (maps != null)
            {
                for (int i = 0; i < maps.Count; i++)
                {
                    Map map = maps[i];
                    if (map == null)
                    {
                        continue;
                    }

                    buffer.Clear();
                    ThingOwnerUtility.GetAllThingsRecursively(
                        map,
                        ThingRequest.ForGroup(ThingRequestGroup.Corpse),
                        buffer,
                        allowUnreal: true,
                        passCheck: null,
                        alsoGetSpawnedThings: true);
                    recovered += RecoverDiscardedCorpsesInList(buffer, worldPawns);
                }
            }

            List<WorldObject> worldObjects = game.World?.worldObjects?.AllWorldObjects;
            if (worldObjects != null)
            {
                var worldBuffer = new List<Thing>();
                for (int i = 0; i < worldObjects.Count; i++)
                {
                    if (!(worldObjects[i] is IThingHolder holder))
                    {
                        continue;
                    }

                    worldBuffer.Clear();
                    ThingOwnerUtility.GetAllThingsRecursively(holder, worldBuffer, allowUnreal: true);
                    for (int j = 0; j < worldBuffer.Count; j++)
                    {
                        if (worldBuffer[j] is Corpse corpse && !corpse.Bugged && RecoverDiscardedPersonaPawn(corpse.InnerPawn, worldPawns))
                        {
                            recovered++;
                        }
                    }
                }
            }

            return recovered;
        }

        private static int RecoverDiscardedCorpsesInList(List<Corpse> corpses, WorldPawns worldPawns)
        {
            int recovered = 0;
            for (int i = 0; i < corpses.Count; i++)
            {
                Corpse corpse = corpses[i];
                Pawn inner = corpse != null && !corpse.Bugged ? corpse.InnerPawn : null;
                if (inner != null && RecoverDiscardedPersonaPawn(inner, worldPawns))
                {
                    recovered++;
                }
            }

            return recovered;
        }

        [HarmonyPatch(typeof(WorldPawnGC), "GetCriticalPawnReason")]
        public static class Patch_WorldPawnGC_GetCriticalPawnReason
        {
            public static void Postfix(Pawn pawn, ref string __result)
            {
                __result = ResolveLowTierDeadCriticalReason(pawn, __result);
            }
        }

        [HarmonyPatch(typeof(Game), nameof(Game.ExposeData))]
        public static class Patch_Game_ExposeData_RecoverDiscardedPersonaCorpses
        {
            public static void Prefix(Game __instance)
            {
                if (Scribe.mode == LoadSaveMode.Saving)
                {
                    RecoverDiscardedPersonaCorpses(__instance);
                }
            }
        }

        public static bool IsBuggedPersonaCorpse(Thing thing)
        {
            if (!(thing is Corpse corpse) || !IsPersonaCorpseDef(corpse.def))
            {
                return false;
            }

            ThingOwner held = corpse.GetDirectlyHeldThings();
            return held == null || corpse.Bugged;
        }

        public static int StripBuggedPersonaCorpses(List<Thing> loadedThings)
        {
            if (loadedThings == null || loadedThings.Count == 0)
            {
                return 0;
            }

            int removed = 0;
            for (int i = loadedThings.Count - 1; i >= 0; i--)
            {
                Thing thing = loadedThings[i];
                if (!IsBuggedPersonaCorpse(thing))
                {
                    continue;
                }

                loadedThings.RemoveAt(i);
                if (!thing.Destroyed)
                {
                    if (Current.Game != null
                        && Find.Maps != null
                        && (!(thing is Corpse c) || c.GetDirectlyHeldThings() != null))
                    {
                        thing.Destroy(DestroyMode.Vanish);
                    }
                    else
                    {
                        thing.holdingOwner?.Remove(thing);
                        ThingMapIndexOrState(thing) = ThingStateDestroyed;
                    }
                }

                removed++;
            }

            return removed;
        }

        [HarmonyPatch(typeof(Map), nameof(Map.FinalizeLoading))]
        public static class Patch_Map_FinalizeLoading_StripBuggedPersonaCorpses
        {
            public static void Prefix(Map __instance)
            {
                if (__instance == null)
                {
                    return;
                }

                StripBuggedPersonaCorpses(MapLoadedFullThings(__instance));
            }
        }

        [HarmonyPatch(typeof(Corpse), nameof(Corpse.SpawnSetup))]
        public static class Patch_Corpse_SpawnSetup_SuppressBuggedPersonaCorpse
        {
            public static bool Prefix(Corpse __instance, bool respawningAfterLoad)
            {
                return !respawningAfterLoad || !IsBuggedPersonaCorpse(__instance);
            }
        }

        [HarmonyPatch(typeof(Corpse), nameof(Corpse.ExposeData))]
        public static class Patch_Corpse_ExposeData_SanitizeBuggedPersonaCorpse
        {
            public static void Postfix(Corpse __instance)
            {
                if (Scribe.mode == LoadSaveMode.PostLoadInit
                    && __instance != null
                    && !__instance.Destroyed
                    && IsBuggedPersonaCorpse(__instance))
                {
                    __instance.Destroy(DestroyMode.Vanish);
                }
            }
        }

        [HarmonyPatch(typeof(ColonistBar), "CheckRecacheEntries")]
        public static class Patch_ColonistBar_CheckRecacheEntries
        {
            public static void Postfix(ColonistBar __instance)
            {
                if (PersonaMod.Settings == null || !PersonaMod.Settings.collapseLowTierColonistBar)
                {
                    return;
                }

                List<ColonistBar.Entry> entries = ColonistBarEntries(__instance);
                if (entries == null || entries.Count == 0)
                {
                    return;
                }

                entries.RemoveAll(entry => entry.pawn != null && PersonaUtility.IsSimplePerformanceTier(entry.pawn));
            }
        }

        public static bool ShouldThrottleWorkScan(Pawn pawn, bool isEmergency, int ticksGame, out CompPersonaFrame frameComp, out int backoffTicks)
        {
            frameComp = null;
            backoffTicks = 0;

            if (isEmergency
                || pawn == null
                || pawn.Drafted
                || (pawn.mindState?.priorityWork != null && pawn.mindState.priorityWork.IsPrioritized)
                || !PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext))
            {
                return false;
            }

            backoffTicks = PersonaUtility.GetEffectiveWorkScanBackoffTicks(ext, PersonaMod.Settings);
            if (backoffTicks <= 0)
            {
                return false;
            }

            frameComp = pawn.TryGetComp<CompPersonaFrame>();
            if (frameComp == null)
            {
                return false;
            }

            return ticksGame < frameComp.nextWorkScanTick;
        }

        [HarmonyPatch(typeof(JobGiver_Work), nameof(JobGiver_Work.TryIssueJobPackage), new[] { typeof(Pawn), typeof(JobIssueParams) })]
        public static class Patch_JobGiver_Work_TryIssueJobPackage
        {
            public struct WorkScanState
            {
                public CompPersonaFrame Comp;
                public int BackoffTicks;
                public int TicksGame;
            }

            public static bool Prefix(JobGiver_Work __instance, Pawn pawn, ref ThinkResult __result, out WorkScanState __state)
            {
                __state = default;
                int ticksGame = Find.TickManager?.TicksGame ?? 0;
                bool emergency = __instance != null && __instance.emergency;

                if (ShouldThrottleWorkScan(pawn, emergency, ticksGame, out CompPersonaFrame comp, out int backoff))
                {
                    __result = ThinkResult.NoJob;
                    return false;
                }

                if (comp != null && backoff > 0)
                {
                    __state.Comp = comp;
                    __state.BackoffTicks = backoff;
                    __state.TicksGame = ticksGame;
                }

                return true;
            }

            public static void Postfix(ThinkResult __result, WorkScanState __state)
            {
                if (__state.Comp == null || __state.BackoffTicks <= 0)
                {
                    return;
                }

                if (__result.Job == null)
                {
                    __state.Comp.nextWorkScanTick = __state.TicksGame + __state.BackoffTicks;
                }
                else
                {
                    __state.Comp.nextWorkScanTick = 0;
                }
            }
        }

        public static bool ShouldThrottleApparelOptimize(Pawn pawn, int ticksGame, out CompPersonaFrame frameComp, out int cooldownTicks)
        {
            frameComp = null;
            cooldownTicks = 0;

            if (pawn == null || !PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext))
            {
                return false;
            }

            cooldownTicks = PersonaUtility.GetEffectiveApparelScanCooldownTicks(ext, PersonaMod.Settings);
            if (cooldownTicks <= 0)
            {
                return false;
            }

            frameComp = pawn.TryGetComp<CompPersonaFrame>();
            if (frameComp == null)
            {
                return false;
            }

            return ticksGame < frameComp.nextApparelCheckTick;
        }

        [HarmonyPatch(typeof(JobGiver_OptimizeApparel), "TryGiveJob", new[] { typeof(Pawn) })]
        public static class Patch_JobGiver_OptimizeApparel_TryGiveJob
        {
            public struct ApparelScanState
            {
                public Pawn Pawn;
                public CompPersonaFrame Comp;
                public int CooldownTicks;
                public int TicksGame;
            }

            public static bool Prefix(Pawn pawn, ref Job __result, out ApparelScanState __state)
            {
                __state = default;
                int ticksGame = Find.TickManager?.TicksGame ?? 0;

                if (ShouldThrottleApparelOptimize(pawn, ticksGame, out CompPersonaFrame comp, out int cooldown))
                {
                    __result = null;
                    return false;
                }

                if (comp != null && cooldown > 0)
                {
                    __state.Pawn = pawn;
                    __state.Comp = comp;
                    __state.CooldownTicks = cooldown;
                    __state.TicksGame = ticksGame;
                }

                return true;
            }

            public static void Postfix(Job __result, ApparelScanState __state)
            {
                if (__state.Comp == null || __state.CooldownTicks <= 0)
                {
                    return;
                }

                if (__result == null)
                {
                    int nextTick = __state.TicksGame + __state.CooldownTicks;
                    __state.Comp.nextApparelCheckTick = nextTick;
                    if (__state.Pawn?.mindState != null && __state.Pawn.mindState.nextApparelOptimizeTick < nextTick)
                    {
                        __state.Pawn.mindState.nextApparelOptimizeTick = nextTick;
                    }
                }
            }
        }
    }
}
