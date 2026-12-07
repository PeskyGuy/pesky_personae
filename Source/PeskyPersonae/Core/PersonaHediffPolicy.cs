using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PeskyPersonae.Core
{
    public class PersonaAllowedHediffExtension : DefModExtension
    {
    }

    public class PersonaHediffPolicyExtension : DefModExtension
    {
        public List<string> allowedHediffPrefixes;
        public List<string> mechanitorHediffs;
        public List<string> blockedBiologicalHediffs;
        public List<string> blockedBiologicalSubstrings;
    }

    public static class PersonaHediffPolicy
    {
        private static readonly string[] DefaultAllowedPrefixes = { "PP_" };

        private static readonly string[] DefaultBlockedSubstrings =
        {
            "Tolerance",
            "Addiction",
            "Luciferium",
            "Hangover",
            "Pregnant",
            "Postpartum",
            "Scar"
        };

        private static readonly HashSet<string> DefaultMechanitorHediffDefNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "MechlinkImplant",
            "BandNode",
            "ControlSublinkImplant",
            "RemoteRepairerImplant",
            "RemoteShielderImplant",
            "MechGestatorAcceleratorImplant",
            "MechRepairerImplant"
        };

        private static readonly HashSet<string> DefaultBlockedBiologicalDefNames = new HashSet<string>(StringComparer.Ordinal)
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

        private static PersonaHediffPolicyExtension GetPolicyExtension()
        {
            GeneDef gene = PersonaDefOf.PP_Gene_MechanicalPhysiology
                ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_MechanicalPhysiology");
            return gene?.GetModExtension<PersonaHediffPolicyExtension>();
        }

        public static bool IsAllowedMechanicalHediffDef(HediffDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (def.HasModExtension<PersonaAllowedHediffExtension>())
            {
                return true;
            }

            string defName = def.defName;
            if (string.IsNullOrEmpty(defName))
            {
                return false;
            }

            PersonaHediffPolicyExtension ext = GetPolicyExtension();
            if (ext?.allowedHediffPrefixes != null && ext.allowedHediffPrefixes.Count > 0)
            {
                for (int i = 0; i < ext.allowedHediffPrefixes.Count; i++)
                {
                    string prefix = ext.allowedHediffPrefixes[i];
                    if (!string.IsNullOrEmpty(prefix) && defName.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
                return false;
            }

            for (int i = 0; i < DefaultAllowedPrefixes.Length; i++)
            {
                if (defName.StartsWith(DefaultAllowedPrefixes[i], StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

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

            PersonaHediffPolicyExtension ext = GetPolicyExtension();
            if (ext?.mechanitorHediffs != null && ext.mechanitorHediffs.Count > 0)
            {
                if (ext.mechanitorHediffs.Contains(defName))
                {
                    return true;
                }
            }
            else if (DefaultMechanitorHediffDefNames.Contains(defName))
            {
                return true;
            }

            return defName.IndexOf("Mechlink", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsBiologicalHediff(Hediff hediff)
        {
            HediffDef def = hediff?.def;
            if (def == null)
            {
                return false;
            }

            string defName = def.defName ?? string.Empty;
            if (IsAllowedMechanicalHediffDef(def) || IsMechanitorHediff(hediff))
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

            PersonaHediffPolicyExtension ext = GetPolicyExtension();
            if (ext?.blockedBiologicalHediffs != null && ext.blockedBiologicalHediffs.Count > 0)
            {
                if (ext.blockedBiologicalHediffs.Contains(defName))
                {
                    return true;
                }
            }
            else if (DefaultBlockedBiologicalDefNames.Contains(defName))
            {
                return true;
            }

            if (ext?.blockedBiologicalSubstrings != null && ext.blockedBiologicalSubstrings.Count > 0)
            {
                for (int i = 0; i < ext.blockedBiologicalSubstrings.Count; i++)
                {
                    string sub = ext.blockedBiologicalSubstrings[i];
                    if (!string.IsNullOrEmpty(sub) && defName.IndexOf(sub, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
                return false;
            }

            for (int i = 0; i < DefaultBlockedSubstrings.Length; i++)
            {
                if (defName.IndexOf(DefaultBlockedSubstrings[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool CanApplyHediff(Pawn pawn, Hediff hediff, DamageInfo? dinfo, bool isGeneratingPawn)
        {
            if (pawn == null || hediff?.def == null || !PersonaUtility.HasMechanicalPhysiology(pawn))
            {
                return true;
            }

            if (IsAllowedMechanicalHediffDef(hediff.def))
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

            if (IsAllowedMechanicalHediffDef(hediff.def) || IsMechanitorHediff(hediff))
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
