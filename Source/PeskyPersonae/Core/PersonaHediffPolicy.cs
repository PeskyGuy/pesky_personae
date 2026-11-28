using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PeskyPersonae.Core
{
    public static class PersonaHediffPolicy
    {
        private static readonly HashSet<string> MechanitorHediffDefNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "MechlinkImplant",
            "BandNode",
            "ControlSublinkImplant",
            "RemoteRepairerImplant",
            "RemoteShielderImplant",
            "MechGestatorAcceleratorImplant",
            "MechRepairerImplant"
        };

        private static readonly HashSet<string> BlockedBiologicalDefNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "BloodLoss",
            "Hypothermia",
            "Heatstroke",
            "Malnutrition",
            "ToxicBuildup",
            "ToxGasExposure",
            "PollutionStimulus",
            "VacuumExposure",
            "GravNausea",
            "VolcanicAsh",
            "FoodPoisoning",
            "CryptosleepSickness",
            "Anesthetic",
            "BiosculptingSickness",
            "ScanningSickness",
            "BioStarvation",
            "LungRot",
            "LungRotExposure",
            "Scaria",
            "ScariaInfection",
            "WoundInfection",
            "Plague",
            "Scarification",
            "Blindness",
            "Carcinoma",
            "Dementia",
            "OrganDecay",
            "OrganDecayCreepjoiner",
            "OrganDecayUndiagnosedDuplicaton",
            "BloodfeederMark",
            "Pregnant",
            "PregnantHuman",
            "MorningSickness",
            "PregnancyMood",
            "PregnancyLabor",
            "PregnancyLaborPushing",
            "PostpartumExhaustion",
            "Lactating",
            "Sterilized",
            "Vasectomy",
            "ImplantedIUD",
            "OvumExtracted",
            "VatLearning",
            "VatGrowing",
            "InfantIllness",
            "Stillborn",
            "AlcoholHigh",
            "Hangover",
            "DrugOverdose",
            "PsilocapHigh",
            "GeneticDrugNeed",
            "XenogermLossShock",
            "XenogermReplicating",
            "XenogerminationComa",
            "Deathrest",
            "DeathrestExhaustion",
            "InterruptedDeathrest",
            "HemogenCraving",
            "MetalhorrorImplant",
            "MetalhorrorSpeedBoost",
            "DuplicateSickness",
            "MeatHunger",
            "Shambler",
            "ShamblerCorpse",
            "Tentacle",
            "FleshWhip",
            "GhoulBarbs",
            "GhoulPlating",
            "AdrenalHeart",
            "FleshmassStomach",
            "FleshmassLung",
            "Metalblood"
        };

        public static bool IsMechanitorHediff(Hediff hediff)
        {
            if (hediff == null)
            {
                return false;
            }

            if (hediff is Hediff_Mechlink || hediff is Hediff_BandNode)
            {
                return true;
            }

            return IsMechanitorHediffDef(hediff.def);
        }

        public static bool IsMechanitorHediffDef(HediffDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (def.hediffClass == typeof(Hediff_Mechlink) || def.hediffClass == typeof(Hediff_BandNode))
            {
                return true;
            }

            string defName = def.defName;
            if (string.IsNullOrEmpty(defName))
            {
                return false;
            }

            return MechanitorHediffDefNames.Contains(defName)
                || defName.IndexOf("Mechlink", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsBiologicalHediff(Hediff hediff)
        {
            HediffDef def = hediff?.def;
            if (def == null)
            {
                return false;
            }

            string defName = def.defName ?? string.Empty;
            if (defName.StartsWith("PP_", StringComparison.Ordinal) || IsMechanitorHediff(hediff))
            {
                return false;
            }

            if (hediff is Hediff_Addiction
                || hediff is Hediff_ChemicalDependency
                || hediff is Hediff_High
                || hediff is Hediff_Alcohol
                || hediff is Hediff_Hangover
                || hediff is Hediff_Pregnant
                || hediff is Hediff_Labor
                || hediff is Hediff_LaborPushing
                || hediff is Hediff_HeartAttack
                || hediff is Hediff_RotStinkExposure
                || hediff is Hediff_MetalhorrorImplant
                || hediff is Hediff_Scaria
                || hediff is Hediff_Shambler
                || hediff is Hediff_DuplicateSickness
                || hediff is Hediff_MeatHunger
                || hediff is Hediff_HemogenCraving
                || hediff is Hediff_Deathrest
                || hediff is Hediff_DeathrestEffect
                || hediff is Hediff_VatLearning)
            {
                return true;
            }

            if (def.IsAddiction
                || def.chemicalNeed != null
                || def.chronic
                || def.makesSickThought
                || def.HasComp(typeof(HediffComp_Immunizable)))
            {
                return true;
            }

            if (BlockedBiologicalDefNames.Contains(defName))
            {
                return true;
            }

            if (defName.IndexOf("Tolerance", StringComparison.OrdinalIgnoreCase) >= 0
                || defName.IndexOf("Addiction", StringComparison.OrdinalIgnoreCase) >= 0
                || defName.IndexOf("Luciferium", StringComparison.OrdinalIgnoreCase) >= 0
                || defName.IndexOf("Hangover", StringComparison.OrdinalIgnoreCase) >= 0
                || defName.IndexOf("Pregnant", StringComparison.OrdinalIgnoreCase) >= 0
                || defName.IndexOf("Postpartum", StringComparison.OrdinalIgnoreCase) >= 0
                || defName.IndexOf("Scar", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return false;
        }

        public static bool CanApplyHediff(Pawn pawn, Hediff hediff, DamageInfo? dinfo, bool isGeneratingPawn)
        {
            if (pawn == null || hediff?.def == null || !PersonaUtility.HasMechanicalPhysiology(pawn))
            {
                return true;
            }

            string defName = hediff.def.defName ?? string.Empty;
            if (defName.StartsWith("PP_", StringComparison.Ordinal))
            {
                return true;
            }

            if (IsMechanitorHediff(hediff))
            {
                return PersonaUtility.CanInstallMechlink(pawn);
            }

            if (hediff is Hediff_AddedPart)
            {
                return false;
            }

            if (hediff is Hediff_Injury || hediff is Hediff_MissingPart)
            {
                return !isGeneratingPawn;
            }

            if (IsBiologicalHediff(hediff))
            {
                return false;
            }

            if (isGeneratingPawn && hediff.def.isBad)
            {
                return false;
            }

            return true;
        }

        public static bool ShouldStripGeneratedHediff(Hediff hediff)
        {
            if (hediff?.def == null)
            {
                return false;
            }

            string defName = hediff.def.defName ?? string.Empty;
            if (defName.StartsWith("PP_", StringComparison.Ordinal) || IsMechanitorHediff(hediff))
            {
                return false;
            }

            if (hediff is Hediff_Injury
                || hediff is Hediff_MissingPart
                || hediff is Hediff_AddedPart)
            {
                return true;
            }

            return IsBiologicalHediff(hediff) || hediff.def.isBad;
        }
    }
}
