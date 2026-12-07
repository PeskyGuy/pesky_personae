using System.Collections.Generic;
using Verse;

namespace PeskyPersonae.Core
{
    public class PersonaTierExtension : DefModExtension
    {
        public int tier = 1;
        public string chassisArmorLabel;
        public WorkTags disabledWorkTags = WorkTags.None;
        public List<string> disallowedWorkTypeDefNames;
        public int maxSkillLevel = 20;
        // -1 = use PersonaTierMetrics tier default (T1=4, T2=6, T3=8, T4=10); 0-20 = explicit baseline.
        public int baselineSkillLevel = -1;
        public float learningFactor = 1f;
        public PersonaMoodMode moodMode = PersonaMoodMode.Full;
        public PersonaSocialMode socialMode = PersonaSocialMode.Full;
        public bool allowTraits = true;
        public int maxTraits = 4;
        public bool allowPassions = true;
        public bool allowInspirations = false;
        public bool allowMechlink = false;
        public bool preserveCoreOnDeath = false;
        public float empStunMultiplier = 1f;
        public float powerDrainMultiplier = 1f;
        public int workScanBackoffTicks = 0;
        public int apparelScanCooldownTicks = 600;
        public bool skipWorldPawnRetention = false;
        public bool useSimpleRenderNodes = false;
        public float baseCorpseCoreSalvageChance = 0f;
        public float burnedCoreTelemetryChance = 0f;
        public List<ThingDefCountClass> burnedCoreSalvageProducts;
        public List<ThingDefCountClass> reshellSalvageProducts;

        public PersonaTierKind TierKind
        {
            get
            {
                int clamped = tier < 1 ? 1 : (tier > 4 ? 4 : tier);
                return (PersonaTierKind)clamped;
            }
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string err in base.ConfigErrors())
            {
                yield return err;
            }

            if (tier < 1 || tier > 4)
            {
                yield return $"PersonaTierExtension tier {tier} must be between 1 and 4.";
            }

            if (maxSkillLevel < 0 || maxSkillLevel > 20)
            {
                yield return $"PersonaTierExtension maxSkillLevel {maxSkillLevel} must be between 0 and 20.";
            }

            if (baselineSkillLevel < -1 || baselineSkillLevel > 20)
            {
                yield return $"PersonaTierExtension baselineSkillLevel {baselineSkillLevel} must be -1 (tier default) or between 0 and 20.";
            }
            else if (baselineSkillLevel >= 0 && maxSkillLevel >= 0 && maxSkillLevel <= 20 && baselineSkillLevel > maxSkillLevel)
            {
                yield return $"PersonaTierExtension baselineSkillLevel {baselineSkillLevel} cannot exceed maxSkillLevel {maxSkillLevel}.";
            }

            if (maxTraits < 0)
            {
                yield return $"PersonaTierExtension maxTraits {maxTraits} cannot be negative.";
            }

            if (learningFactor < 0f)
            {
                yield return $"PersonaTierExtension learningFactor {learningFactor} cannot be negative.";
            }

            if (powerDrainMultiplier <= 0f)
            {
                yield return $"PersonaTierExtension powerDrainMultiplier {powerDrainMultiplier} must be positive.";
            }

            if (empStunMultiplier < 0f)
            {
                yield return $"PersonaTierExtension empStunMultiplier {empStunMultiplier} cannot be negative.";
            }

            if (workScanBackoffTicks < 0)
            {
                yield return $"PersonaTierExtension workScanBackoffTicks {workScanBackoffTicks} cannot be negative.";
            }

            if (apparelScanCooldownTicks < 0)
            {
                yield return $"PersonaTierExtension apparelScanCooldownTicks {apparelScanCooldownTicks} cannot be negative.";
            }
        }
    }
}
