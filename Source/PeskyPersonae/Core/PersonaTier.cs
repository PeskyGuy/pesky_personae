using Verse;

namespace PeskyPersonae.Core
{
    public enum PersonaTierKind
    {
        Classifier = 1,
        Emulator = 2,
        Subpersona = 3,
        Persona = 4
    }

    public enum PersonaMoodMode
    {
        Disabled = 0,
        Operational = 1,
        Synthetic = 2,
        Full = 3
    }

    public enum PersonaSocialMode
    {
        None = 0,
        HollowEcho = 1,
        Full = 2
    }

    public readonly struct PersonaTierSpec
    {
        public PersonaTierKind Tier { get; }
        public string CoreLabel { get; }
        public int BaselineSkillLevel { get; }
        public int MaxSkillLevel { get; }
        public float LearningFactor { get; }
        public float WorkSpeedGlobal { get; }
        public float MoveSpeed { get; }
        public float PowerDrainMultiplier { get; }
        public float EmpStunMultiplier { get; }
        public float PsychicSensitivity { get; }
        public PersonaMoodMode MoodMode { get; }
        public PersonaSocialMode SocialMode { get; }
        public bool AllowTraits { get; }
        public bool AllowPassions { get; }
        public bool AllowInspirations { get; }
        public bool AllowMechlink { get; }
        public bool PreserveCoreOnDeath { get; }
        public bool SkipWorldPawnRetention { get; }
        public int DefaultWorkScanBackoffTicks { get; }
        public WorkTags DisabledWorkTags { get; }

        public PersonaTierSpec(
            PersonaTierKind tier,
            string coreLabel,
            int baselineSkillLevel,
            int maxSkillLevel,
            float learningFactor,
            float workSpeedGlobal,
            float moveSpeed,
            float powerDrainMultiplier,
            float empStunMultiplier,
            float psychicSensitivity,
            PersonaMoodMode moodMode,
            PersonaSocialMode socialMode,
            bool allowTraits,
            bool allowPassions,
            bool allowInspirations,
            bool allowMechlink,
            bool preserveCoreOnDeath,
            bool skipWorldPawnRetention,
            int defaultWorkScanBackoffTicks,
            WorkTags disabledWorkTags)
        {
            Tier = tier;
            CoreLabel = coreLabel;
            BaselineSkillLevel = baselineSkillLevel;
            MaxSkillLevel = maxSkillLevel;
            LearningFactor = learningFactor;
            WorkSpeedGlobal = workSpeedGlobal;
            MoveSpeed = moveSpeed;
            PowerDrainMultiplier = powerDrainMultiplier;
            EmpStunMultiplier = empStunMultiplier;
            PsychicSensitivity = psychicSensitivity;
            MoodMode = moodMode;
            SocialMode = socialMode;
            AllowTraits = allowTraits;
            AllowPassions = allowPassions;
            AllowInspirations = allowInspirations;
            AllowMechlink = allowMechlink;
            PreserveCoreOnDeath = preserveCoreOnDeath;
            SkipWorldPawnRetention = skipWorldPawnRetention;
            DefaultWorkScanBackoffTicks = defaultWorkScanBackoffTicks;
            DisabledWorkTags = disabledWorkTags;
        }
    }

    public static class PersonaTierMetrics
    {
        private static readonly PersonaTierSpec[] Specs =
        {
            new PersonaTierSpec(
                PersonaTierKind.Classifier,
                "Classifier Core",
                baselineSkillLevel: 4,
                maxSkillLevel: 10,
                learningFactor: 0.35f,
                workSpeedGlobal: 0.75f,
                moveSpeed: 4.3f,
                powerDrainMultiplier: 0.85f,
                empStunMultiplier: 1.25f,
                psychicSensitivity: 0.25f,
                PersonaMoodMode.Disabled,
                PersonaSocialMode.None,
                allowTraits: true,
                allowPassions: false,
                allowInspirations: false,
                allowMechlink: false,
                preserveCoreOnDeath: false,
                skipWorldPawnRetention: true,
                defaultWorkScanBackoffTicks: 150,
                WorkTags.Caring | WorkTags.Social | WorkTags.Artistic | WorkTags.Intellectual),
            new PersonaTierSpec(
                PersonaTierKind.Emulator,
                "Emulator Core",
                baselineSkillLevel: 6,
                maxSkillLevel: 15,
                learningFactor: 0.70f,
                workSpeedGlobal: 0.95f,
                moveSpeed: 4.55f,
                powerDrainMultiplier: 1.00f,
                empStunMultiplier: 1.00f,
                psychicSensitivity: 0.50f,
                PersonaMoodMode.Operational,
                PersonaSocialMode.HollowEcho,
                allowTraits: true,
                allowPassions: true,
                allowInspirations: false,
                allowMechlink: false,
                preserveCoreOnDeath: true,
                skipWorldPawnRetention: false,
                defaultWorkScanBackoffTicks: 0,
                WorkTags.Artistic),
            new PersonaTierSpec(
                PersonaTierKind.Subpersona,
                "Sub-persona Core",
                baselineSkillLevel: 8,
                maxSkillLevel: 20,
                learningFactor: 1.00f,
                workSpeedGlobal: 1.08f,
                moveSpeed: 4.8f,
                powerDrainMultiplier: 1.20f,
                empStunMultiplier: 0.65f,
                psychicSensitivity: 0.85f,
                PersonaMoodMode.Synthetic,
                PersonaSocialMode.Full,
                allowTraits: true,
                allowPassions: true,
                allowInspirations: false,
                allowMechlink: false,
                preserveCoreOnDeath: true,
                skipWorldPawnRetention: false,
                defaultWorkScanBackoffTicks: 0,
                WorkTags.None),
            new PersonaTierSpec(
                PersonaTierKind.Persona,
                "Persona Core",
                baselineSkillLevel: 10,
                maxSkillLevel: 20,
                learningFactor: 1.20f,
                workSpeedGlobal: 1.18f,
                moveSpeed: 5.0f,
                powerDrainMultiplier: 1.40f,
                empStunMultiplier: 0.35f,
                psychicSensitivity: 1.10f,
                PersonaMoodMode.Full,
                PersonaSocialMode.Full,
                allowTraits: true,
                allowPassions: true,
                allowInspirations: true,
                allowMechlink: true,
                preserveCoreOnDeath: true,
                skipWorldPawnRetention: false,
                defaultWorkScanBackoffTicks: 0,
                WorkTags.None)
        };

        public static PersonaTierSpec GetDefaultSpec(PersonaTierKind tier)
        {
            int index = (int)tier - 1;
            if (index < 0 || index >= Specs.Length)
            {
                return Specs[0];
            }
            return Specs[index];
        }

        public static int GetBaselineSkillLevel(PersonaTierKind tier)
        {
            return GetDefaultSpec(tier).BaselineSkillLevel;
        }

        public static int ResolveBaselineSkillLevel(PersonaTierExtension ext)
        {
            if (ext == null)
            {
                return GetDefaultSpec(PersonaTierKind.Classifier).BaselineSkillLevel;
            }

            int raw = ext.baselineSkillLevel >= 0
                ? ext.baselineSkillLevel
                : GetDefaultSpec(ext.TierKind).BaselineSkillLevel;
            return ClampSkillLevel(raw, ext.maxSkillLevel);
        }

        public static int ClampSkillLevel(int rawLevel, int maxSkillLevel)
        {
            int upper = maxSkillLevel < 0 ? 0 : (maxSkillLevel > 20 ? 20 : maxSkillLevel);
            if (rawLevel < 0)
            {
                return 0;
            }
            return rawLevel > upper ? upper : rawLevel;
        }

        public static float ComputePowerDrainPerTick(
            float baseDrainPerTick,
            float tierMultiplier,
            bool inStandby,
            float standbyMultiplier = 0.25f)
        {
            if (baseDrainPerTick <= 0f || tierMultiplier <= 0f)
            {
                return 0f;
            }
            float activityScale = inStandby ? standbyMultiplier : 1f;
            return baseDrainPerTick * tierMultiplier * activityScale;
        }

        public static bool CanPreserveIdentity(PersonaTierKind tier)
        {
            return GetDefaultSpec(tier).PreserveCoreOnDeath;
        }

        public static string GetChassisArmorName(int tier)
        {
            ThingDef raceDef = PersonaUtility.GetFrameRaceForTier(tier);
            PersonaTierExtension ext = raceDef?.GetModExtension<PersonaTierExtension>();
            if (!string.IsNullOrEmpty(ext?.chassisArmorLabel))
            {
                return ext.chassisArmorLabel;
            }

            switch (tier)
            {
                case 1:
                    return "Tiro";
                case 2:
                    return "Optio";
                case 3:
                    return "Centurio";
                case 4:
                    return "Legatus";
                default:
                    return "Tiro";
            }
        }

        public static string GetCoreDisplayName(int tier)
        {
            int clamped = tier < 1 ? 1 : (tier > 4 ? 4 : tier);
            ThingDef coreDef = PersonaUtility.GetCoreDefForTier((PersonaTierKind)clamped);
            if (!string.IsNullOrEmpty(coreDef?.label))
            {
                return coreDef.label;
            }

            switch (tier)
            {
                case 1:
                    return "Classifier disk";
                case 2:
                    return "Emulator protocore";
                case 3:
                    return "Sub-persona core";
                case 4:
                    return "AI persona core";
                default:
                    return "Classifier disk";
            }
        }
    }
}
