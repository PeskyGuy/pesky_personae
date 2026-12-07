using PeskyPersonae.Archivium;
using PeskyPersonae.Core;
using RimWorld;
using Verse;

namespace PeskyPersonae.Needs
{
    public class ThoughtWorker_EmulatorOperationalContentment : ThoughtWorker
    {
        public const int ContentStageIndex = 0;
        public const int LowPowerStageIndex = 1;
        public const int UnlinkedStageIndex = 2;
        public const int UnlinkedLowPowerStageIndex = 3;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            return EvaluateState(p);
        }

        public static ThoughtState EvaluateState(Pawn pawn)
        {
            if (pawn == null
                || !PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext)
                || ext.moodMode != PersonaMoodMode.Operational)
            {
                return ThoughtState.Inactive;
            }

            Need_PersonaPower power = pawn.needs?.TryGetNeed<Need_PersonaPower>();
            bool lowPower = power != null && power.IsLowPower;
            bool linked = GameComponent_Archivium.IsPawnLinked(pawn);
            return ResolveStage(lowPower, linked);
        }

        public static ThoughtState ResolveStage(bool isLowPower)
        {
            return ResolveStage(isLowPower, isLinked: true);
        }

        public static ThoughtState ResolveStage(bool isLowPower, bool isLinked)
        {
            if (isLowPower)
            {
                return ThoughtState.ActiveAtStage(isLinked ? LowPowerStageIndex : UnlinkedLowPowerStageIndex);
            }

            return ThoughtState.ActiveAtStage(isLinked ? ContentStageIndex : UnlinkedStageIndex);
        }
    }

    public class ThoughtWorker_SubpersonaOperationalContentment : ThoughtWorker
    {
        public const int ContentStageIndex = 0;
        public const int LowPowerStageIndex = 1;
        public const int UnlinkedStageIndex = 2;
        public const int UnlinkedLowPowerStageIndex = 3;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            return EvaluateState(p);
        }

        public static ThoughtState EvaluateState(Pawn pawn)
        {
            if (pawn == null
                || !PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext)
                || ext.moodMode != PersonaMoodMode.Synthetic)
            {
                return ThoughtState.Inactive;
            }

            Need_PersonaPower power = pawn.needs?.TryGetNeed<Need_PersonaPower>();
            bool lowPower = power != null && power.IsLowPower;
            bool linked = GameComponent_Archivium.IsPawnLinked(pawn);
            return ResolveStage(lowPower, linked);
        }

        public static ThoughtState ResolveStage(bool isLowPower)
        {
            return ResolveStage(isLowPower, isLinked: true);
        }

        public static ThoughtState ResolveStage(bool isLowPower, bool isLinked)
        {
            if (isLowPower)
            {
                return ThoughtState.ActiveAtStage(isLinked ? LowPowerStageIndex : UnlinkedLowPowerStageIndex);
            }

            return ThoughtState.ActiveAtStage(isLinked ? ContentStageIndex : UnlinkedStageIndex);
        }
    }
}
