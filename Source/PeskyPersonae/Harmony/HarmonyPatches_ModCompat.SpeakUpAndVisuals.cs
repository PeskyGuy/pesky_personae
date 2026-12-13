using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using PeskyPersonae.Core;
using RimWorld;
using Verse;

namespace PeskyPersonae.HarmonyPatches
{
    public static partial class HarmonyPatches_ModCompat
    {
        private static FieldInfo speakUpTempRulesField;
        private static FieldInfo speakUpTalkBackField;
        private static FieldInfo speakUpToggleTalkBackField;
        private static FieldInfo speakUpInitiatorField;
        private static FieldInfo speakUpRecipientField;
        private static FieldInfo speakUpCurrentTalksField;
        private static FieldInfo speakUpTalkInitiatorField;
        private static FieldInfo speakUpTalkRecipientField;
        private static FieldInfo playLogInitiatorField;
        private static FieldInfo playLogRecipientField;
        private static int drawingInteractionsLogDepth;
        private static FieldInfo thoughtsMemoryField;
        private static FieldInfo thoughtsSituationalField;
        private static FieldInfo needsTrackerPawnField;
        private static FieldInfo needsTrackerAllNeedsField;
        private static readonly FieldInfo NeedPawnField = AccessTools.Field(typeof(Need), "pawn");
        private static readonly FieldInfo NeedCurLevelField = AccessTools.Field(typeof(Need), "curLevelInt");
        private static readonly FieldInfo NeedThreshPercentsField = AccessTools.Field(typeof(Need), "threshPercents");

        public struct SpeakUpTalkBackState
        {
            public bool saved;
            public bool prevToggleTalkBack;
            public bool prevTalkBack;
        }

        public struct SpeakUpFallbackState
        {
            public bool createdNeeds;
            public bool createdMood;
            public bool createdPather;
            public bool createdMindState;
        }

        public static int ApplySpeakUpPatches(Harmony harmony, Assembly speakUpAssembly)
        {
            if (harmony == null || speakUpAssembly == null)
            {
                return 0;
            }

            int patchedCount = 0;

            Type extraGrammarType = speakUpAssembly.GetType("SpeakUp.ExtraGrammarUtility", throwOnError: false);
            if (extraGrammarType != null)
            {
                speakUpTempRulesField = AccessTools.Field(extraGrammarType, "tempRules");
                MethodInfo extraRulesForPawn = AccessTools.Method(extraGrammarType, "ExtraRulesForPawn");
                if (extraRulesForPawn != null)
                {
                    harmony.Patch(
                        extraRulesForPawn,
                        prefix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(SpeakUpExtraRulesForPawnPrefix)),
                        finalizer: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(SpeakUpExtraRulesForPawnFinalizer)));
                    patchedCount++;
                }
            }

            Type dialogManagerType = speakUpAssembly.GetType("SpeakUp.DialogManager", throwOnError: false);
            Type talkType = speakUpAssembly.GetType("SpeakUp.Talk", throwOnError: false);
            Type settingsType = speakUpAssembly.GetType("SpeakUp.SpeakUpSettings", throwOnError: false);
            speakUpTalkBackField = dialogManagerType != null ? AccessTools.Field(dialogManagerType, "talkBack") : null;
            speakUpInitiatorField = dialogManagerType != null ? AccessTools.Field(dialogManagerType, "Initiator") : null;
            speakUpRecipientField = dialogManagerType != null ? AccessTools.Field(dialogManagerType, "Recipient") : null;
            speakUpCurrentTalksField = dialogManagerType != null ? AccessTools.Field(dialogManagerType, "CurrentTalks") : null;
            if (talkType != null)
            {
                speakUpTalkInitiatorField = AccessTools.Field(talkType, "nextInitiator")
                    ?? AccessTools.Field(talkType, "Initiator")
                    ?? AccessTools.Field(talkType, "initiator");
                speakUpTalkRecipientField = AccessTools.Field(talkType, "nextRecipient")
                    ?? AccessTools.Field(talkType, "Recipient")
                    ?? AccessTools.Field(talkType, "recipient");

                if (speakUpTalkInitiatorField == null || speakUpTalkRecipientField == null)
                {
                    FieldInfo[] talkFields = talkType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    for (int i = 0; i < talkFields.Length; i++)
                    {
                        if (talkFields[i].FieldType != typeof(Pawn))
                        {
                            continue;
                        }

                        if (speakUpTalkInitiatorField == null)
                        {
                            speakUpTalkInitiatorField = talkFields[i];
                        }
                        else if (speakUpTalkRecipientField == null && talkFields[i] != speakUpTalkInitiatorField)
                        {
                            speakUpTalkRecipientField = talkFields[i];
                            break;
                        }
                    }
                }
            }

            if (dialogManagerType != null)
            {
                MethodInfo ensueMethod = AccessTools.Method(dialogManagerType, "Ensue");
                if (ensueMethod != null)
                {
                    try
                    {
                        harmony.Patch(
                            ensueMethod,
                            prefix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(SpeakUpDialogManagerEnsuePrefix)));
                        patchedCount++;
                    }
                    catch (TypeLoadException)
                    {
                        // SpeakUp 1.6 references 0Harmony 2.x DefaultInterpolatedStringHandler in Ensue locals;
                        // when loaded outside RimWorldWaylith's assembly rewriter, PlayLogInteractionPovWorkerPrefix handles suppression.
                    }
                }
            }

            speakUpToggleTalkBackField = settingsType != null ? AccessTools.Field(settingsType, "toggleTalkBack") : null;
            playLogInitiatorField = AccessTools.Field(typeof(PlayLogEntry_Interaction), "initiator");
            playLogRecipientField = AccessTools.Field(typeof(PlayLogEntry_Interaction), "recipient");

            if (speakUpTalkBackField != null && speakUpToggleTalkBackField != null)
            {
                MethodInfo drawLogMethod = AccessTools.Method(typeof(InteractionCardUtility), nameof(InteractionCardUtility.DrawInteractionsLog));
                if (drawLogMethod != null)
                {
                    harmony.Patch(
                        drawLogMethod,
                        prefix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(InteractionCardDrawLogPrefix)),
                        finalizer: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(InteractionCardDrawLogFinalizer)));
                    patchedCount++;
                }

                MethodInfo povWorkerMethod = AccessTools.Method(typeof(PlayLogEntry_Interaction), "ToGameStringFromPOV_Worker");
                if (povWorkerMethod != null)
                {
                    harmony.Patch(
                        povWorkerMethod,
                        prefix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(PlayLogInteractionPovWorkerPrefix)),
                        finalizer: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(PlayLogInteractionPovWorkerFinalizer)));
                    patchedCount++;
                }
            }

            return patchedCount;
        }

        private static SpeakUpTalkBackState SuppressSpeakUpTalkBack()
        {
            if (speakUpTalkBackField == null || speakUpToggleTalkBackField == null)
            {
                return default;
            }

            var state = new SpeakUpTalkBackState
            {
                saved = true,
                prevToggleTalkBack = (bool)speakUpToggleTalkBackField.GetValue(null),
                prevTalkBack = (bool)speakUpTalkBackField.GetValue(null)
            };
            speakUpToggleTalkBackField.SetValue(null, true);
            speakUpTalkBackField.SetValue(null, false);
            return state;
        }

        private static void RestoreSpeakUpTalkBack(SpeakUpTalkBackState state, bool consumeTalkBack)
        {
            if (!state.saved || speakUpTalkBackField == null || speakUpToggleTalkBackField == null)
            {
                return;
            }

            speakUpToggleTalkBackField.SetValue(null, state.prevToggleTalkBack);
            speakUpTalkBackField.SetValue(null, consumeTalkBack ? false : state.prevTalkBack);
        }

        public static bool IsPawnAlreadyInSpeakUpTalk(Pawn pawn)
        {
            if (pawn == null || speakUpCurrentTalksField == null || (speakUpTalkInitiatorField == null && speakUpTalkRecipientField == null))
            {
                return false;
            }

            if (!(speakUpCurrentTalksField.GetValue(null) is IList talks) || talks.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < talks.Count; i++)
            {
                object talk = talks[i];
                if (talk == null)
                {
                    continue;
                }

                if (speakUpTalkInitiatorField != null && ReferenceEquals(speakUpTalkInitiatorField.GetValue(talk), pawn))
                {
                    return true;
                }

                if (speakUpTalkRecipientField != null && ReferenceEquals(speakUpTalkRecipientField.GetValue(talk), pawn))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool SpeakUpDialogManagerEnsuePrefix()
        {
            Pawn initiator = speakUpInitiatorField?.GetValue(null) as Pawn;
            Pawn recipient = speakUpRecipientField?.GetValue(null) as Pawn;
            if (!ShouldAllowSpeakUpEnsue(initiator, recipient)
                || IsPawnAlreadyInSpeakUpTalk(initiator)
                || IsPawnAlreadyInSpeakUpTalk(recipient))
            {
                speakUpTalkBackField?.SetValue(null, false);
                return false;
            }

            return true;
        }

        public static void InteractionCardDrawLogPrefix(out SpeakUpTalkBackState __state)
        {
            drawingInteractionsLogDepth++;
            __state = SuppressSpeakUpTalkBack();
        }

        public static Exception InteractionCardDrawLogFinalizer(SpeakUpTalkBackState __state, Exception __exception)
        {
            RestoreSpeakUpTalkBack(__state, consumeTalkBack: false);
            if (drawingInteractionsLogDepth > 0)
            {
                drawingInteractionsLogDepth--;
            }

            return __exception;
        }

        public static void PlayLogInteractionPovWorkerPrefix(PlayLogEntry_Interaction __instance, out SpeakUpTalkBackState __state)
        {
            Pawn initiator = __instance != null ? playLogInitiatorField?.GetValue(__instance) as Pawn : null;
            Pawn recipient = __instance != null ? playLogRecipientField?.GetValue(__instance) as Pawn : null;
            Pawn activeSpeakUpInitiator = speakUpInitiatorField?.GetValue(null) as Pawn;
            bool blockEnsue = !ShouldAllowSpeakUpEnsue(initiator, recipient)
                || IsPawnAlreadyInSpeakUpTalk(initiator)
                || IsPawnAlreadyInSpeakUpTalk(recipient)
                || IsPawnAlreadyInSpeakUpTalk(activeSpeakUpInitiator);
            __state = blockEnsue
                ? SuppressSpeakUpTalkBack()
                : default;
        }

        public static Exception PlayLogInteractionPovWorkerFinalizer(SpeakUpTalkBackState __state, Exception __exception)
        {
            // Consume talkBack when suppressing an interaction so it never leaks into Interaction Bubbles' OnGUI redraw pass.
            RestoreSpeakUpTalkBack(__state, consumeTalkBack: true);
            return __exception;
        }

        public static bool ShouldAllowSpeakUpEnsue(Pawn initiator, Pawn recipient)
        {
            if (drawingInteractionsLogDepth > 0)
            {
                return false;
            }

            if (PersonaUtility.TryGetCoreTierExtension(initiator, out PersonaTierExtension initExt)
                && !PersonaUtility.CanParticipateInRandomSocial(initExt))
            {
                return false;
            }

            if (PersonaUtility.TryGetCoreTierExtension(recipient, out PersonaTierExtension reciExt)
                && !PersonaUtility.CanParticipateInRandomSocial(reciExt))
            {
                return false;
            }

            return true;
        }

        public static void SpeakUpExtraRulesForPawnPrefix([HarmonyArgument(1)] Pawn pawn, [HarmonyArgument(2)] Pawn other, out SpeakUpFallbackState __state)
        {
            __state = default;
            EnsureSocialTrackersForPawn(pawn);
            EnsureSocialTrackersForPawn(other);

            if (pawn == null || !PersonaUtility.IsPersonaPawn(pawn))
            {
                return;
            }

            if (pawn.needs == null)
            {
                pawn.needs = CreateTemporaryFallbackNeedsTracker(pawn);
                __state.createdNeeds = pawn.needs != null;
            }

            if (pawn.needs != null && pawn.needs.mood == null)
            {
                pawn.needs.mood = CreateTemporaryFallbackMood(pawn);
                __state.createdMood = pawn.needs.mood != null;
            }

            if (pawn.pather == null)
            {
                var fallbackPather = (Verse.AI.Pawn_PathFollower)RuntimeHelpers.GetUninitializedObject(typeof(Verse.AI.Pawn_PathFollower));
                pawn.pather = fallbackPather;
                __state.createdPather = true;
            }

            if (pawn.mindState == null)
            {
                var fallbackMindState = (Verse.AI.Pawn_MindState)RuntimeHelpers.GetUninitializedObject(typeof(Verse.AI.Pawn_MindState));
                fallbackMindState.pawn = pawn;
                fallbackMindState.lastAttackTargetTick = -99999;
                pawn.mindState = fallbackMindState;
                __state.createdMindState = true;
            }
        }

        public static Exception SpeakUpExtraRulesForPawnFinalizer([HarmonyArgument(1)] Pawn pawn, SpeakUpFallbackState __state, Exception __exception)
        {
            if (pawn != null)
            {
                if (__state.createdMood && pawn.needs != null)
                {
                    pawn.needs.mood = null;
                }

                if (__state.createdNeeds)
                {
                    pawn.needs = null;
                }

                if (__state.createdPather)
                {
                    pawn.pather = null;
                }

                if (__state.createdMindState)
                {
                    pawn.mindState = null;
                }
            }

            SanitizeSpeakUpTempRules();
            return __exception;
        }

        public static Pawn_NeedsTracker CreateTemporaryFallbackNeedsTracker(Pawn pawn)
        {
            if (pawn == null)
            {
                return null;
            }

            var tracker = (Pawn_NeedsTracker)RuntimeHelpers.GetUninitializedObject(typeof(Pawn_NeedsTracker));
            needsTrackerPawnField ??= AccessTools.Field(typeof(Pawn_NeedsTracker), "pawn");
            needsTrackerAllNeedsField ??= AccessTools.Field(typeof(Pawn_NeedsTracker), "allNeeds");
            needsTrackerPawnField?.SetValue(tracker, pawn);
            needsTrackerAllNeedsField?.SetValue(tracker, new List<Need>());
            return tracker;
        }

        public static void EnsureSocialTrackersForPawn(Pawn pawn)
        {
            if (pawn == null || !PersonaUtility.IsPersonaPawn(pawn))
            {
                return;
            }

            pawn.relations ??= new Pawn_RelationsTracker(pawn);
            pawn.interactions ??= new Pawn_InteractionsTracker(pawn);
        }

        public static Need_Mood CreateTemporaryFallbackMood(Pawn pawn)
        {
            if (pawn == null)
            {
                return null;
            }

            var mood = (Need_Mood)RuntimeHelpers.GetUninitializedObject(typeof(Need_Mood));
            mood.def = PersonaDefOf.Mood ?? new NeedDef { defName = "Mood" };
            NeedPawnField?.SetValue(mood, pawn);
            NeedCurLevelField?.SetValue(mood, 0.5f);
            NeedThreshPercentsField?.SetValue(mood, new List<float>());

            var thoughts = (ThoughtHandler)RuntimeHelpers.GetUninitializedObject(typeof(ThoughtHandler));
            thoughts.pawn = pawn;
            thoughtsMemoryField ??= AccessTools.Field(typeof(ThoughtHandler), "memories");
            thoughtsSituationalField ??= AccessTools.Field(typeof(ThoughtHandler), "situational");
            thoughtsMemoryField?.SetValue(thoughts, new MemoryThoughtHandler(pawn));
            thoughtsSituationalField?.SetValue(thoughts, new SituationalThoughtHandler(pawn));
            mood.thoughts = thoughts;
            mood.observer = new PawnObserver(pawn);
            mood.recentMemory = new PawnRecentMemory(pawn);
            return mood;
        }

        public static int SanitizeSpeakUpTempRules()
        {
            if (speakUpTempRulesField == null || !(speakUpTempRulesField.GetValue(null) is IList list))
            {
                return 0;
            }

            int removed = 0;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i] == null)
                {
                    list.RemoveAt(i);
                    removed++;
                }
            }

            return removed;
        }

        public static int ApplyFacialAnimationPatches(Harmony harmony, Assembly facialAnimAssembly)
        {
            if (harmony == null || facialAnimAssembly == null)
            {
                return 0;
            }

            int patchedCount = 0;
            Type drawCompType = facialAnimAssembly.GetType("FacialAnimation.DrawFaceGraphicsComp", throwOnError: false);
            MethodInfo checkEnable = drawCompType != null ? AccessTools.Method(drawCompType, "CheckEnableDrawing", new[] { typeof(Pawn) }) : null;
            if (checkEnable != null)
            {
                harmony.Patch(checkEnable, postfix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(FacialAnimationDisableForPersonaPostfix)));
                patchedCount++;
            }

            Type helperType = facialAnimAssembly.GetType("FacialAnimation.FAHelper", throwOnError: false);
            MethodInfo shouldDraw = helperType != null ? AccessTools.Method(helperType, "ShouldDrawPawn", new[] { typeof(Pawn) }) : null;
            if (shouldDraw != null)
            {
                harmony.Patch(shouldDraw, postfix: new HarmonyMethod(typeof(HarmonyPatches_ModCompat), nameof(FacialAnimationDisableForPersonaPostfix)));
                patchedCount++;
            }

            return patchedCount;
        }

        public static void FacialAnimationDisableForPersonaPostfix([HarmonyArgument(0)] Pawn pawn, ref bool __result)
        {
            if (__result && PersonaUtility.HasPersonaVisualIdentity(pawn))
            {
                __result = false;
            }
        }

        public static int StripFacialAnimationCompsFromPersonaRaces()
        {
            List<ThingDef> allDefs = DefDatabase<ThingDef>.AllDefsListForReading;
            if (allDefs == null)
            {
                return 0;
            }

            int removed = 0;
            for (int i = 0; i < allDefs.Count; i++)
            {
                ThingDef def = allDefs[i];
                if (def?.comps != null && PersonaUtility.TryGetTierExtension(def, out _))
                {
                    removed += StripFacialAnimationComps(def);
                }
            }

            return removed;
        }

        public static int StripFacialAnimationComps(ThingDef def)
        {
            if (def?.comps == null)
            {
                return 0;
            }

            int removed = 0;
            for (int i = def.comps.Count - 1; i >= 0; i--)
            {
                CompProperties cp = def.comps[i];
                string ns = cp?.compClass?.Namespace;
                string fullName = cp?.compClass?.FullName;
                if (string.Equals(ns, "FacialAnimation", StringComparison.Ordinal)
                    || (!string.IsNullOrEmpty(fullName) && fullName.StartsWith("FacialAnimation.", StringComparison.Ordinal)))
                {
                    def.comps.RemoveAt(i);
                    removed++;
                }
            }

            return removed;
        }
    }
}
