using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PeskyPersonae.Core
{
    public static partial class PersonaUtility
    {
        public static bool ShouldStripGeneratedHediff(Hediff hediff)
        {
            return PersonaHediffPolicy.ShouldStripGeneratedHediff(hediff);
        }

        public static int SanitizeGeneratedHediffs(Pawn pawn)
        {
            if (pawn?.health?.hediffSet?.hediffs == null || !HasMechanicalPhysiology(pawn))
            {
                return 0;
            }

            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            int removed = 0;
            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                Hediff hediff = hediffs[i];
                if (!PersonaHediffPolicy.CanApplyHediff(pawn, hediff, null, isGeneratingPawn: true))
                {
                    pawn.health.RemoveHediff(hediff);
                    removed++;
                }
            }

            return removed;
        }

        public static bool IsFleshOrPersonaApparelRace(RaceProperties raceProps)
        {
            if (raceProps == null)
            {
                return false;
            }

            if (raceProps.IsFlesh)
            {
                return true;
            }

            return (PersonaDefOf.PP_PersonaFlesh != null && raceProps.FleshType == PersonaDefOf.PP_PersonaFlesh)
                || (PersonaDefOf.PP_PersonaBody != null && raceProps.body == PersonaDefOf.PP_PersonaBody)
                || string.Equals(raceProps.FleshType?.defName, "PP_PersonaFlesh", StringComparison.Ordinal)
                || string.Equals(raceProps.body?.defName, "PP_PersonaBody", StringComparison.Ordinal);
        }

        public static bool IsNonPersonaMechanoidKind(PawnKindDef kindDef)
        {
            if (kindDef == null || TryGetTierExtension(kindDef.race, out _))
            {
                return false;
            }

            if (kindDef.race?.race != null && kindDef.race.race.IsMechanoid)
            {
                return true;
            }

            return kindDef.defName != null && kindDef.defName.StartsWith("Mech_", StringComparison.Ordinal);
        }

        public static bool TryGetRequestedPersonaTier(PawnGenerationRequest request, out int tier)
        {
            if (IsNonPersonaMechanoidKind(request.KindDef))
            {
                tier = 0;
                return false;
            }

            if (TryGetTierExtension(request.KindDef?.race, out PersonaTierExtension ext))
            {
                tier = (int)ext.TierKind;
                return true;
            }

            if (TryParseFrameTierFromDefName(request.ForcedXenotype?.defName, out tier))
            {
                return true;
            }

            List<GeneDef> customGenes = request.ForcedCustomXenotype?.genes;
            if (customGenes != null)
            {
                for (int i = 0; i < customGenes.Count; i++)
                {
                    if (TryParseFrameTierFromDefName(customGenes[i]?.defName, out tier))
                    {
                        return true;
                    }
                }
            }

            tier = 0;
            return false;
        }

        public static bool IsMechlinkThingDef(ThingDef def)
        {
            return def != null
                && (def == PersonaDefOf.Mechlink || string.Equals(def.defName, "Mechlink", StringComparison.Ordinal));
        }

        public static bool RequiresMechlink(PawnKindDef kindDef)
        {
            if (kindDef == null)
            {
                return false;
            }

            List<ThingDef> required = kindDef.techHediffsRequired;
            if (required != null)
            {
                for (int i = 0; i < required.Count; i++)
                {
                    if (IsMechlinkThingDef(required[i]))
                    {
                        return true;
                    }
                }
            }

            return string.Equals(kindDef.defName, "Mechanitor", StringComparison.Ordinal)
                || string.Equals(kindDef.defName, "Mechanitor_Basic", StringComparison.Ordinal);
        }

        public static bool CanTierSatisfyPawnKind(PawnKindDef kindDef, int tier)
        {
            if (kindDef == null)
            {
                return false;
            }

            if (RequiresMechlink(kindDef) && !CanTierUseMechlink(tier))
            {
                return false;
            }

            ThingDef race = GetFrameRaceForTier(tier);
            if (TryGetTierExtension(race, out PersonaTierExtension ext))
            {
                if ((ext.disabledWorkTags & kindDef.requiredWorkTags) != WorkTags.None)
                {
                    return false;
                }

                List<SkillRange> requiredSkills = kindDef.skills;
                if (requiredSkills != null)
                {
                    for (int i = 0; i < requiredSkills.Count; i++)
                    {
                        SkillDef skill = requiredSkills[i]?.Skill;
                        if (skill != null && (skill.disablingWorkTags & ext.disabledWorkTags) != WorkTags.None)
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        public static bool ShouldPreservePawnKindForPersona(PawnKindDef originalKind, int tier)
        {
            if (originalKind == null || TryGetTierExtension(originalKind.race, out _))
            {
                return false;
            }

            return CanTierSatisfyPawnKind(originalKind, tier);
        }

        public static ThingDef ResolveGeneratedPawnRace(ThingDef defaultRace, ref PawnGenerationRequest request)
        {
            if (IsNonPersonaMechanoidKind(request.KindDef) || (defaultRace?.race != null && defaultRace.race.IsMechanoid))
            {
                return defaultRace;
            }

            if (!TryGetTierExtension(defaultRace, out _) && TryGetRequestedPersonaTier(request, out int tier))
            {
                ThingDef frameRace = GetFrameRaceForTier(tier);
                if (frameRace != null)
                {
                    return frameRace;
                }
            }

            return defaultRace;
        }

        public static bool IsAllowedTechHediffOnPersona(Pawn pawn, ThingDef partDef)
        {
            if (partDef == null)
            {
                return false;
            }

            if (partDef.defName != null && partDef.defName.StartsWith("PP_", StringComparison.Ordinal))
            {
                return true;
            }

            return IsMechlinkThingDef(partDef) && CanInstallMechlink(pawn);
        }

        public static bool IsMechanitorImplant(CompUseEffect_InstallImplant comp)
        {
            if (comp == null)
            {
                return false;
            }

            if (comp is CompUseEffect_InstallImplantMechlink || PersonaHediffPolicy.IsMechanitorHediffDef(comp.Props?.hediffDef))
            {
                return true;
            }

            CompProperties_Usable usable = comp.parent?.def?.GetCompProperties<CompProperties_Usable>();
            return usable?.userMustHaveHediff != null && PersonaHediffPolicy.IsMechanitorHediffDef(usable.userMustHaveHediff);
        }

        public static bool TryInstallRequiredTechHediffs(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return false;
            }

            bool installedAny = false;
            List<ThingDef> required = pawn.kindDef?.techHediffsRequired;
            if (required != null)
            {
                for (int i = 0; i < required.Count; i++)
                {
                    ThingDef partDef = required[i];
                    if (!IsAllowedTechHediffOnPersona(pawn, partDef))
                    {
                        continue;
                    }

                    CompProperties_UseEffectInstallImplant implantProps =
                        partDef.GetCompProperties<CompProperties_UseEffectInstallImplant>();
                    HediffDef hediffDef = implantProps?.hediffDef;
                    BodyPartDef bodyPartDef = implantProps?.bodyPart;

                    if (hediffDef == null && IsMechlinkThingDef(partDef))
                    {
                        hediffDef = ResolveMechlinkHediffDef();
                        bodyPartDef = bodyPartDef ?? DefDatabase<BodyPartDef>.GetNamedSilentFail("Brain");
                    }
                    else if (hediffDef == null
                        && partDef.defName != null
                        && (partDef.defName.StartsWith("PP_Implant_", StringComparison.Ordinal)
                            || partDef.defName.StartsWith("PP_Governor_", StringComparison.Ordinal)))
                    {
                        ResolvePersonaImplantHediffAndPart(partDef, out hediffDef, out bodyPartDef);
                    }

                    if (hediffDef == null || pawn.health.hediffSet.HasHediff(hediffDef))
                    {
                        continue;
                    }

                    pawn.health.AddHediff(hediffDef, ResolveImplantTargetPart(pawn, bodyPartDef));
                    installedAny = true;
                }
            }
            else if (RequiresMechlink(pawn.kindDef) && CanInstallMechlink(pawn))
            {
                HediffDef mechlinkHediff = ResolveMechlinkHediffDef();
                if (mechlinkHediff != null && !pawn.health.hediffSet.HasHediff(mechlinkHediff))
                {
                    BodyPartRecord brain = ResolveImplantTargetPart(pawn, DefDatabase<BodyPartDef>.GetNamedSilentFail("Brain"));
                    pawn.health.AddHediff(mechlinkHediff, brain);
                    installedAny = true;
                }
            }

            if (installedAny && pawn.mechanitor == null && MechanitorUtility.ShouldBeMechanitor(pawn))
            {
                PawnComponentsUtility.AddAndRemoveDynamicComponents(pawn);
            }

            return installedAny;
        }

        private static void ResolvePersonaImplantHediffAndPart(ThingDef partDef, out HediffDef hediffDef, out BodyPartDef bodyPartDef)
        {
            hediffDef = partDef?.defName != null
                ? DefDatabase<HediffDef>.GetNamedSilentFail(partDef.defName)
                : null;
            bodyPartDef = null;
            if (hediffDef == null)
            {
                return;
            }

            List<RecipeDef> allRecipes = DefDatabase<RecipeDef>.AllDefsListForReading;
            if (allRecipes != null)
            {
                for (int i = 0; i < allRecipes.Count; i++)
                {
                    RecipeDef r = allRecipes[i];
                    if (r != null && r.addsHediff == hediffDef && r.appliedOnFixedBodyParts != null && r.appliedOnFixedBodyParts.Count > 0)
                    {
                        bodyPartDef = r.appliedOnFixedBodyParts[0];
                        return;
                    }
                }
            }

            bodyPartDef = DefDatabase<BodyPartDef>.GetNamedSilentFail("Torso");
        }

        private static HediffDef ResolveMechlinkHediffDef()
        {
            return PersonaDefOf.MechlinkImplant
                ?? HediffDefOf.MechlinkImplant
                ?? DefDatabase<HediffDef>.GetNamedSilentFail("MechlinkImplant");
        }

        private static BodyPartRecord ResolveImplantTargetPart(Pawn pawn, BodyPartDef bodyPartDef)
        {
            if (pawn == null)
            {
                return null;
            }

            if (bodyPartDef != null && pawn.RaceProps?.body != null)
            {
                List<BodyPartRecord> parts = pawn.RaceProps.body.GetPartsWithDef(bodyPartDef);
                if (parts != null && parts.Count > 0)
                {
                    return parts[0];
                }
            }

            return pawn.health?.hediffSet?.GetBrain();
        }
    }
}
