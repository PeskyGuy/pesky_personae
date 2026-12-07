using RimWorld;
using Verse;

namespace PeskyPersonae.Core
{
    [DefOf]
    public static class PersonaDefOf
    {
        public static ThingDef AIPersonaCore;

        public static ThingDef PP_Frame_T1_Classifier;
        public static ThingDef PP_Frame_T2_Emulator;
        public static ThingDef PP_Frame_T3_Subpersona;
        public static ThingDef PP_Frame_T4_Persona;

        public static PawnKindDef PP_PawnKind_T1;
        public static PawnKindDef PP_PawnKind_T2;
        public static PawnKindDef PP_PawnKind_T3;
        public static PawnKindDef PP_PawnKind_T4;
        public static PawnKindDef PP_Persona_MechanitorOverseer;

        public static FactionDef PP_PersonaCollective;
        public static PawnGroupKindDef PP_OverseerAssault;
        public static RaidStrategyDef PP_OverseerAssaultStrategy;
        public static RaidStrategyDef PP_MechanoidAuxiliaStrategy;
        public static IncidentDef PP_PersonaOverseerRaid;

        public static BodyDef PP_PersonaBody;
        public static BodyPartDef PP_DorsalMount;
        public static FleshTypeDef PP_PersonaFlesh;

        public static HeadTypeDef PP_Head_Agri;
        public static HeadTypeDef PP_Head_Centi;
        public static HeadTypeDef PP_Head_Clean;
        public static HeadTypeDef PP_Head_Construct;
        public static HeadTypeDef PP_Head_Fabri;
        public static HeadTypeDef PP_Head_Hauler;
        public static HeadTypeDef PP_Head_Lancer;
        public static HeadTypeDef PP_Head_Mili;
        public static HeadTypeDef PP_Head_Sentry;

        public static ThingDef PP_Chassis_T1_Classifier;
        public static ThingDef PP_Chassis_T2_Emulator;
        public static ThingDef PP_Chassis_T3_Subpersona;
        public static ThingDef PP_Chassis_T4_Persona;

        public static ThingDef PP_Core_T1_Classifier;
        public static ThingDef PP_Core_T2_Emulator;
        public static ThingDef PP_Core_T3_Subpersona;

        public static ThingDef PP_RepairKit;
        public static ThingDef PP_PowerCell;

        public static ThingDef PP_Telemetry_Classifier;
        public static ThingDef PP_Telemetry_Emulator;
        public static ThingDef PP_Telemetry_Subpersona;
        public static ThingDef PP_Telemetry_Persona;

        public static SpecialThingFilterDef PP_AllowImprintedCores;
        public static SpecialThingFilterDef PP_AllowBlankCores;

        public static ResearchProjectDef PP_Research_Classifier;
        public static ResearchProjectDef PP_Research_ProtoArchivium;
        public static ResearchProjectDef PP_Research_Emulator;
        public static ResearchProjectDef PP_Research_Augments;
        public static ResearchProjectDef PP_Research_AutoGestation;
        public static ResearchProjectDef PP_Research_Subpersona;
        public static ResearchProjectDef PP_Research_Amalgamation;
        public static ResearchProjectDef PP_Research_Archivium;
        public static ResearchProjectDef PP_Research_Persona;

        public static ThingDef PP_Implant_OpticalSensor;
        public static ThingDef PP_Implant_ServoArm;
        public static ThingDef PP_Implant_StriderLeg;
        public static ThingDef PP_Implant_GyroSpine;
        public static ThingDef PP_Implant_OverclockedCapacitor;
        public static ThingDef PP_Implant_CryoCoolantLoop;
        public static ThingDef PP_Implant_AudioSensor;
        public static ThingDef PP_Implant_HarmonicVocalizer;
        public static ThingDef PP_Implant_ExtraLimb;
        public static ThingDef PP_Implant_ExtraLimbBlade;
        public static ThingDef PP_Implant_ExtraLimbTurret;
        public static ThingDef PP_Implant_ArmorChest;
        public static ThingDef PP_Implant_ArmorHip;
        public static ThingDef PP_Implant_ArmorShoulder;
        public static ThingDef PP_Implant_InductionConduit;
        public static ThingDef PP_Implant_BandwidthArray;
        public static ThingDef PP_Implant_MechOverclock;
        public static ThingDef PP_Part_StandardArm;
        public static ThingDef PP_Part_StandardLeg;
        public static ThingDef PP_Part_StandardSensorEye;
        public static ThingDef PP_Part_StandardAudioEar;
        public static ThingDef PP_Part_StandardVoxJaw;
        public static ThingDef PP_Part_StandardSpine;
        public static ThingDef PP_Part_StandardCapacitor;
        public static ThingDef PP_Part_StandardCoolantLoop;
        public static ThingDef PP_Gun_DorsalTurret;
        public static RecipeDef PP_RemovePersonaImplant;

        public static ThingDef PP_Governor_Logistical;
        public static ThingDef PP_Governor_Artisan;
        public static ThingDef PP_Governor_Vanguard;
        public static ThingDef PP_Governor_Bastion;

        public static AbilityDef PP_Ability_ChestBeam;
        public static AbilityDef PP_Ability_HipJump;
        public static AbilityDef PP_Ability_TransferMechEnergy;
        public static AbilityDef PP_Ability_MechOverclock;
        public static AbilityDef PP_Ability_Redline;

        public static ThingDef PP_ChassisGantry;
        public static ThingDef PP_AssemblyBay;
        public static ThingDef PP_PersonaAutoGestator;
        public static ThingDef PP_ChargingPad;
        public static ThingDef PP_RechargeDock;
        public static ThingDef PP_Amalgamator;
        public static ThingDef PP_Chunk_MechanoidSubstrate;
        public static ThingDef PP_Blocks_MechanoidSubstrate;
        public static ThingDef PP_MechanoidSubstrateRock;
        public static ThingDef PP_SubstrateConduitWall;
        public static ThingDef PP_SubstrateBarricade;
        public static TerrainDef PP_MechanoidSubstrate;
        public static TerrainDef PP_Tile_MechanoidSubstrate;
        public static TerrainDef PP_Tile_SubstrateCauseway;
        public static RecipeDef PP_Sinter_SubstrateBlocks;
        public static RecipeDef PP_Sinter_SubstrateBlocks_Bulk;
        public static RecipeDef PP_Make_RepairKit_Substrate;
        public static BiomeDef PP_Biome_MechanoidSubstrate;

        public static ThingDef PP_Scriptorium;
        public static ThingDef PP_UplinkBooster;
        public static ThingDef PP_ProtoArchivium;
        public static ThingDef PP_ConduitSpire;
        public static ThingDef PP_ArchiviumCore;
        public static ThingDef PP_CogitatorRack;
        public static ThingDef PP_ArchiviumUploadPod;
        public static ThingDef PP_NeuralSiphon;
        public static ThingDef PP_SynapticAmplifier;
        public static ThingDef PP_CryoStabilizer;

        public static NeedDef PP_Need_Power;
        public static NeedDef Mood;
        public static NeedDef Comfort;
        public static NeedDef DrugDesire;

        public static HediffDef PP_LowPower;
        public static HediffDef PP_PowerDormancy;
        public static HediffDef PP_EmpShock;
        public static HediffDef PP_ArchiviumUnlinked;
        public static HediffDef PP_ArchiviumDirective_Labor_Proto;
        public static HediffDef PP_ArchiviumDirective_Labor_Core;
        public static HediffDef PP_ArchiviumDirective_Aegis_Proto;
        public static HediffDef PP_ArchiviumDirective_Aegis_Core;
        public static HediffDef PP_ArchiviumAegisSurge;
        public static HediffDef PP_Hediff_MechOverclock;
        public static HediffDef PP_CollectiveEncryption;
        public static HediffDef PP_Hediff_RedlineOverdrive;
        public static HediffDef PP_Implant_KineticDynamo;
        public static HediffDef PP_Implant_AutorepairWelders;
        public static HediffDef PP_Implant_TelemetryBlackbox;
        public static HediffDef PP_Implant_ArchiviumTransponder;
        public static HediffDef PP_Implant_ArcDischargeCoil;

        public static JobDef PP_Standby;
        public static JobDef PP_RechargeAtPad;
        public static JobDef PP_UsePowerCell;
        public static JobDef PP_CarryToCharger;
        public static JobDef PP_RepairPersona;
        public static JobDef PP_RefitAtAssemblyBay;
        public static JobDef PP_MaintainCogitatorRack;
        public static JobDef PP_AssimilateTelemetry;

        public static ThoughtDef PP_ArchiviumHarvestedHuman;
        public static ThoughtDef PP_Thought_CollectiveEncryption;

        public static BackstoryDef PP_BS_Colony_Childhood;
        public static BackstoryDef PP_BS_Colony_Adult_Classifier;
        public static BackstoryDef PP_BS_Colony_Adult_Emulator;
        public static BackstoryDef PP_BS_Colony_Adult_Subpersona;
        public static BackstoryDef PP_BS_Colony_Adult_Persona;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_MechanicalPhysiology;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Frame_T1;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Frame_T2;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Frame_T3;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Frame_T4;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Emp_T1;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Emp_T2;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Emp_T3;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Emp_T4;

        [MayRequireBiotech]
        public static XenotypeDef PP_Xenotype_T1;

        [MayRequireBiotech]
        public static XenotypeDef PP_Xenotype_T2;

        [MayRequireBiotech]
        public static XenotypeDef PP_Xenotype_T3;

        [MayRequireBiotech]
        public static XenotypeDef PP_Xenotype_T4;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Core_T1;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Core_T2;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Core_T3;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Core_T4;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Body_Standard;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Body_Gynoid;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Body_Spindly;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Body_Hulking;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Body_Bulky;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Gov_Logistical;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Gov_Artisan;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Gov_Vanguard;

        [MayRequireBiotech]
        public static GeneDef PP_Gene_Gov_Bastion;

        public static HairDef Bald;
        public static BeardDef NoBeard;

        [MayRequireBiotech]
        public static ThingDef Wastepack;

        [MayRequireBiotech]
        public static ThingDef Mechlink;

        [MayRequireBiotech]
        public static HediffDef MechlinkImplant;

        static PersonaDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(PersonaDefOf));
        }
    }
}
