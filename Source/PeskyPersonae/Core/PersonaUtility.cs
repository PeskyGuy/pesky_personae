using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PeskyPersonae.Core
{
    public static partial class PersonaUtility
    {
        public static bool TryGetTierExtension(Pawn pawn, out PersonaTierExtension ext)
        {
            return TryGetTierExtension(pawn?.def, out ext);
        }

        public static bool TryGetTierExtension(ThingDef def, out PersonaTierExtension ext)
        {
            List<DefModExtension> exts = def?.modExtensions;
            if (exts != null)
            {
                for (int i = 0; i < exts.Count; i++)
                {
                    if (exts[i] is PersonaTierExtension found)
                    {
                        ext = found;
                        return true;
                    }
                }
            }

            ext = null;
            return false;
        }

        public static bool IsPersonaPawn(Pawn pawn)
        {
            return TryGetTierExtension(pawn, out _);
        }

        public static bool TryResolveTierExtension(Pawn pawn, out PersonaTierExtension ext)
        {
            if (TryGetTierExtension(pawn, out ext))
            {
                return true;
            }

            if (TryGetVisualFrameTier(pawn, out int tier))
            {
                ThingDef frameRace = GetFrameRaceForTier(tier);
                if (TryGetTierExtension(frameRace, out ext))
                {
                    return true;
                }
            }

            ext = null;
            return false;
        }

        public static bool TryGetCoreTier(Pawn pawn, out int coreTier)
        {
            if (pawn != null)
            {
                PeskyPersonae.Needs.CompPersonaFrame frameComp = pawn.TryGetComp<PeskyPersonae.Needs.CompPersonaFrame>();
                if (frameComp != null && frameComp.installedCoreTier >= 1 && frameComp.installedCoreTier <= 4)
                {
                    coreTier = frameComp.installedCoreTier;
                    return true;
                }

                List<Gene> genes = pawn.genes?.GenesListForReading;
                if (genes != null)
                {
                    for (int i = 0; i < genes.Count; i++)
                    {
                        Gene gene = genes[i];
                        if (gene != null && gene.Active && TryParseCoreTierFromDefName(gene.def?.defName, out coreTier))
                        {
                            return true;
                        }
                    }
                }

                if (TryGetTierExtension(pawn, out PersonaTierExtension chassisExt))
                {
                    coreTier = (int)chassisExt.TierKind;
                    return true;
                }

                if (TryGetVisualFrameTier(pawn, out coreTier))
                {
                    return true;
                }
            }

            coreTier = 0;
            return false;
        }

        public static bool TryGetCoreTierExtension(Pawn pawn, out PersonaTierExtension ext)
        {
            if (pawn != null)
            {
                PeskyPersonae.Needs.CompPersonaFrame frameComp = pawn.TryGetComp<PeskyPersonae.Needs.CompPersonaFrame>();
                if (frameComp != null && frameComp.installedCoreTier >= 1 && frameComp.installedCoreTier <= 4)
                {
                    if (TryGetTierExtension(GetFrameRaceForTier(frameComp.installedCoreTier), out ext))
                    {
                        return true;
                    }
                }

                List<Gene> genes = pawn.genes?.GenesListForReading;
                if (genes != null)
                {
                    for (int i = 0; i < genes.Count; i++)
                    {
                        Gene gene = genes[i];
                        if (gene != null && gene.Active && TryParseCoreTierFromDefName(gene.def?.defName, out int geneTier))
                        {
                            if (TryGetTierExtension(GetFrameRaceForTier(geneTier), out ext))
                            {
                                return true;
                            }
                        }
                    }
                }
            }

            return TryResolveTierExtension(pawn, out ext);
        }

        public static bool TryParseCoreTierFromDefName(string defName, out int tier)
        {
            switch (defName)
            {
                case "PP_Gene_Core_T1":
                case "PP_Core_T1_Classifier":
                    tier = 1;
                    return true;
                case "PP_Gene_Core_T2":
                case "PP_Core_T2_Emulator":
                    tier = 2;
                    return true;
                case "PP_Gene_Core_T3":
                case "PP_Core_T3_Subpersona":
                    tier = 3;
                    return true;
                case "PP_Gene_Core_T4":
                case "AIPersonaCore":
                    tier = 4;
                    return true;
                default:
                    tier = 0;
                    return false;
            }
        }

        public static GeneDef GetCoreGeneForTier(int tier)
        {
            switch (tier)
            {
                case 1:
                    return PersonaDefOf.PP_Gene_Core_T1 ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_Core_T1");
                case 2:
                    return PersonaDefOf.PP_Gene_Core_T2 ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_Core_T2");
                case 3:
                    return PersonaDefOf.PP_Gene_Core_T3 ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_Core_T3");
                case 4:
                    return PersonaDefOf.PP_Gene_Core_T4 ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_Core_T4");
                default:
                    return null;
            }
        }

        public static void SyncInstalledCoreState(Pawn pawn, int coreTier)
        {
            if (pawn == null || coreTier < 1 || coreTier > 4)
            {
                return;
            }

            PeskyPersonae.Needs.CompPersonaFrame frameComp = pawn.TryGetComp<PeskyPersonae.Needs.CompPersonaFrame>();
            if (frameComp != null)
            {
                if (frameComp.installedCoreTier != 0 && frameComp.installedCoreTier != coreTier)
                {
                    frameComp.ResetFieldTelemetry();
                }

                frameComp.installedCoreTier = coreTier;
            }

            if (pawn.genes != null && ModsConfig.BiotechActive)
            {
                GeneDef targetGene = GetCoreGeneForTier(coreTier);
                List<Gene> genes = pawn.genes.GenesListForReading;
                if (genes != null)
                {
                    for (int i = genes.Count - 1; i >= 0; i--)
                    {
                        Gene g = genes[i];
                        if (g?.def != null
                            && TryParseCoreTierFromDefName(g.def.defName, out int existingTier)
                            && existingTier != coreTier)
                        {
                            pawn.genes.RemoveGene(g);
                        }
                    }
                }

                if (targetGene != null && pawn.genes.GetGene(targetGene) == null)
                {
                    pawn.genes.AddGene(targetGene, xenogene: false);
                }

                SyncXenotypeToTier(pawn.genes, coreTier, onlyIfUnset: false);
            }

            if (TryGetCoreTierExtension(pawn, out PersonaTierExtension coreExt))
            {
                if (pawn.story?.traits?.allTraits != null)
                {
                    List<RimWorld.Trait> traits = pawn.story.traits.allTraits;
                    if (!coreExt.allowTraits)
                    {
                        traits.Clear();
                    }
                    else
                    {
                        while (traits.Count > coreExt.maxTraits)
                        {
                            traits.RemoveAt(traits.Count - 1);
                        }
                    }
                }

                if (pawn.skills?.skills != null)
                {
                    List<RimWorld.SkillRecord> skills = pawn.skills.skills;
                    for (int i = 0; i < skills.Count; i++)
                    {
                        RimWorld.SkillRecord rec = skills[i];
                        rec.levelInt = PersonaTierMetrics.ClampSkillLevel(rec.levelInt, coreExt.maxSkillLevel);
                        if (!coreExt.allowPassions)
                        {
                            rec.passion = RimWorld.Passion.None;
                        }
                        if (rec.levelInt >= coreExt.maxSkillLevel)
                        {
                            rec.xpSinceLastLevel = 0f;
                        }
                    }
                }
            }

            pawn.needs?.AddOrRemoveNeedsAsAppropriate();
        }

        public static void ApplyNewlyCreatedBaselineSkills(Pawn pawn, PersonaTierExtension coreExtOverride = null)
        {
            List<RimWorld.SkillRecord> skills = pawn?.skills?.skills;
            if (skills == null || skills.Count == 0)
            {
                return;
            }

            PersonaTierExtension coreExt = coreExtOverride;
            if (coreExt == null && !TryGetCoreTierExtension(pawn, out coreExt))
            {
                return;
            }

            int baseline = PersonaTierMetrics.ResolveBaselineSkillLevel(coreExt);
            for (int i = 0; i < skills.Count; i++)
            {
                RimWorld.SkillRecord rec = skills[i];
                if (rec == null)
                {
                    continue;
                }

                rec.levelInt = baseline;
                rec.xpSinceLastLevel = 0f;
                if (!coreExt.allowPassions
                    || (rec.def != null && (rec.def.disablingWorkTags & coreExt.disabledWorkTags) != WorkTags.None))
                {
                    rec.passion = RimWorld.Passion.None;
                }
            }
        }

        public static bool HasMechanicalPhysiology(Pawn pawn)
        {
            if (TryGetTierExtension(pawn, out _))
            {
                return true;
            }

            RimWorld.Pawn_GeneTracker geneTracker = pawn?.genes;
            if (geneTracker == null)
            {
                return false;
            }

            if (TryParseFrameTierFromDefName(geneTracker.Xenotype?.defName, out _))
            {
                return true;
            }

            List<Gene> genes = geneTracker.GenesListForReading;
            if (genes != null)
            {
                for (int i = 0; i < genes.Count; i++)
                {
                    Gene gene = genes[i];
                    if (gene == null || !gene.Active)
                    {
                        continue;
                    }

                    string defName = gene.def?.defName;
                    if (defName == "PP_Gene_MechanicalPhysiology" || TryParseFrameTierFromDefName(defName, out _))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool TryParseFrameTierFromDefName(string defName, out int tier)
        {
            switch (defName)
            {
                case "PP_Gene_Frame_T1":
                case "PP_Xenotype_T1":
                    tier = 1;
                    return true;
                case "PP_Gene_Frame_T2":
                case "PP_Xenotype_T2":
                    tier = 2;
                    return true;
                case "PP_Gene_Frame_T3":
                case "PP_Xenotype_T3":
                    tier = 3;
                    return true;
                case "PP_Gene_Frame_T4":
                case "PP_Xenotype_T4":
                    tier = 4;
                    return true;
                default:
                    tier = 0;
                    return false;
            }
        }

        public static PawnKindDef GetPawnKindForTier(int tier)
        {
            switch (tier)
            {
                case 1:
                    return PersonaDefOf.PP_PawnKind_T1 ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("PP_PawnKind_T1");
                case 2:
                    return PersonaDefOf.PP_PawnKind_T2 ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("PP_PawnKind_T2");
                case 3:
                    return PersonaDefOf.PP_PawnKind_T3 ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("PP_PawnKind_T3");
                case 4:
                    return PersonaDefOf.PP_PawnKind_T4 ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("PP_PawnKind_T4");
                default:
                    return null;
            }
        }

        public static ThingDef GetFrameRaceForTier(int tier)
        {
            switch (tier)
            {
                case 1:
                    return PersonaDefOf.PP_Frame_T1_Classifier ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Frame_T1_Classifier");
                case 2:
                    return PersonaDefOf.PP_Frame_T2_Emulator ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Frame_T2_Emulator");
                case 3:
                    return PersonaDefOf.PP_Frame_T3_Subpersona ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Frame_T3_Subpersona");
                case 4:
                    return PersonaDefOf.PP_Frame_T4_Persona ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Frame_T4_Persona");
                default:
                    return null;
            }
        }

        public static ThingDef GetCoreDefForTier(PersonaTierKind tier)
        {
            switch (tier)
            {
                case PersonaTierKind.Classifier:
                    return PersonaDefOf.PP_Core_T1_Classifier;
                case PersonaTierKind.Emulator:
                    return PersonaDefOf.PP_Core_T2_Emulator;
                case PersonaTierKind.Subpersona:
                    return PersonaDefOf.PP_Core_T3_Subpersona;
                case PersonaTierKind.Persona:
                    return PersonaDefOf.AIPersonaCore;
                default:
                    return PersonaDefOf.PP_Core_T1_Classifier;
            }
        }

        public static bool IsSimplePerformanceTier(Pawn pawn)
        {
            return TryGetCoreTierExtension(pawn, out PersonaTierExtension ext)
                && ext.TierKind <= PersonaTierKind.Classifier;
        }

        public static bool ShouldShowSocialTab(PersonaTierExtension ext)
        {
            return ext != null
                && ext.TierKind >= PersonaTierKind.Subpersona
                && ext.socialMode == PersonaSocialMode.Full;
        }

        public static bool CanParticipateInRandomSocial(PersonaTierExtension ext)
        {
            return ext == null || ext.socialMode != PersonaSocialMode.None;
        }

        public static bool CanTierUseMechlink(int tier)
        {
            ThingDef race = GetFrameRaceForTier(tier);
            if (TryGetTierExtension(race, out PersonaTierExtension ext))
            {
                return ext.allowMechlink;
            }

            return tier >= (int)PersonaTierKind.Persona;
        }

        public static bool CanInstallMechlink(Pawn pawn)
        {
            if (TryResolveTierExtension(pawn, out PersonaTierExtension chassisExt))
            {
                if (!chassisExt.allowMechlink)
                {
                    return false;
                }

                return !TryGetCoreTierExtension(pawn, out PersonaTierExtension coreExt) || coreExt.allowMechlink;
            }

            if (TryGetVisualFrameTier(pawn, out int tier))
            {
                return CanTierUseMechlink(tier);
            }

            return true;
        }

        public static bool IsWorkTypeAllowed(PersonaTierExtension ext, WorkTypeDef workType)
        {
            if (ext == null || workType == null)
            {
                return true;
            }

            if ((workType.workTags & ext.disabledWorkTags) != WorkTags.None)
            {
                return false;
            }

            return ext.disallowedWorkTypeDefNames == null
                || !ext.disallowedWorkTypeDefNames.Contains(workType.defName);
        }

        public static int GetEffectiveWorkScanBackoffTicks(PersonaTierExtension ext, PersonaSettings settings = null)
        {
            if (ext == null)
            {
                return 0;
            }

            if (settings != null && settings.t1WorkScanBackoffTicks >= 0 && ext.TierKind == PersonaTierKind.Classifier)
            {
                return settings.t1WorkScanBackoffTicks;
            }

            return ext.workScanBackoffTicks;
        }

        public static int GetEffectiveApparelScanCooldownTicks(PersonaTierExtension ext, PersonaSettings settings = null)
        {
            if (ext == null)
            {
                return 0;
            }

            if (settings != null && settings.lowTierApparelCooldownTicks >= 0 && ext.TierKind == PersonaTierKind.Classifier)
            {
                return settings.lowTierApparelCooldownTicks;
            }

            return ext.apparelScanCooldownTicks;
        }

        public static bool TryParseEmpTierFromDefName(string defName, out int tier)
        {
            switch (defName)
            {
                case "PP_Gene_Emp_T1":
                    tier = 1;
                    return true;
                case "PP_Gene_Emp_T2":
                    tier = 2;
                    return true;
                case "PP_Gene_Emp_T3":
                    tier = 3;
                    return true;
                case "PP_Gene_Emp_T4":
                    tier = 4;
                    return true;
                default:
                    tier = 0;
                    return false;
            }
        }

        public static GeneDef GetFrameGeneForTier(int tier)
        {
            switch (tier)
            {
                case 1:
                    return PersonaDefOf.PP_Gene_Frame_T1 ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_Frame_T1");
                case 2:
                    return PersonaDefOf.PP_Gene_Frame_T2 ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_Frame_T2");
                case 3:
                    return PersonaDefOf.PP_Gene_Frame_T3 ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_Frame_T3");
                case 4:
                    return PersonaDefOf.PP_Gene_Frame_T4 ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_Frame_T4");
                default:
                    return null;
            }
        }

        public static GeneDef GetEmpGeneForTier(int tier)
        {
            switch (tier)
            {
                case 1:
                    return PersonaDefOf.PP_Gene_Emp_T1 ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_Emp_T1");
                case 2:
                    return PersonaDefOf.PP_Gene_Emp_T2 ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_Emp_T2");
                case 3:
                    return PersonaDefOf.PP_Gene_Emp_T3 ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_Emp_T3");
                case 4:
                    return PersonaDefOf.PP_Gene_Emp_T4 ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_Emp_T4");
                default:
                    return null;
            }
        }

        public static RimWorld.XenotypeDef GetXenotypeForTier(int tier)
        {
            switch (tier)
            {
                case 1:
                    return PersonaDefOf.PP_Xenotype_T1 ?? DefDatabase<RimWorld.XenotypeDef>.GetNamedSilentFail("PP_Xenotype_T1");
                case 2:
                    return PersonaDefOf.PP_Xenotype_T2 ?? DefDatabase<RimWorld.XenotypeDef>.GetNamedSilentFail("PP_Xenotype_T2");
                case 3:
                    return PersonaDefOf.PP_Xenotype_T3 ?? DefDatabase<RimWorld.XenotypeDef>.GetNamedSilentFail("PP_Xenotype_T3");
                case 4:
                    return PersonaDefOf.PP_Xenotype_T4 ?? DefDatabase<RimWorld.XenotypeDef>.GetNamedSilentFail("PP_Xenotype_T4");
                default:
                    return null;
            }
        }

        public static void SyncFrameHardwareGenes(Pawn pawn, int targetFrameTier)
        {
            if (pawn?.genes == null || targetFrameTier < 1 || targetFrameTier > 4 || !ModsConfig.BiotechActive)
            {
                return;
            }

            GeneDef targetFrameGene = GetFrameGeneForTier(targetFrameTier);
            GeneDef targetEmpGene = GetEmpGeneForTier(targetFrameTier);
            GeneDef mechPhysGene = PersonaDefOf.PP_Gene_MechanicalPhysiology
                ?? DefDatabase<GeneDef>.GetNamedSilentFail("PP_Gene_MechanicalPhysiology");

            List<Gene> genes = pawn.genes.GenesListForReading;
            if (genes != null)
            {
                for (int i = genes.Count - 1; i >= 0; i--)
                {
                    Gene g = genes[i];
                    string defName = g?.def?.defName;
                    if (string.IsNullOrEmpty(defName))
                    {
                        continue;
                    }

                    if ((TryParseFrameTierFromDefName(defName, out int existingFrameTier) && existingFrameTier != targetFrameTier)
                        || (TryParseEmpTierFromDefName(defName, out int existingEmpTier) && existingEmpTier != targetFrameTier))
                    {
                        pawn.genes.RemoveGene(g);
                    }
                }
            }

            if (targetFrameGene != null && pawn.genes.GetGene(targetFrameGene) == null)
            {
                pawn.genes.AddGene(targetFrameGene, xenogene: false);
            }

            if (mechPhysGene != null && pawn.genes.GetGene(mechPhysGene) == null)
            {
                pawn.genes.AddGene(mechPhysGene, xenogene: false);
            }

            if (targetEmpGene != null && pawn.genes.GetGene(targetEmpGene) == null)
            {
                pawn.genes.AddGene(targetEmpGene, xenogene: false);
            }

            int fallbackXenoTier = TryGetCoreTier(pawn, out int resolvedCoreTier) ? resolvedCoreTier : targetFrameTier;
            SyncXenotypeToTier(pawn.genes, fallbackXenoTier, onlyIfUnset: true);
        }

        public static RimWorld.XenotypeDef ResolveSyncedXenotype(RimWorld.XenotypeDef currentXeno, int tier, bool onlyIfUnset)
        {
            if (tier < 1 || tier > 4)
            {
                return null;
            }

            if (onlyIfUnset && currentXeno != null)
            {
                return null;
            }

            if (currentXeno != null && !TryParseFrameTierFromDefName(currentXeno.defName, out _))
            {
                return null;
            }

            return GetXenotypeForTier(tier);
        }

        public static void SyncXenotypeToTier(RimWorld.Pawn_GeneTracker genes, int tier, bool onlyIfUnset)
        {
            if (genes == null)
            {
                return;
            }

            RimWorld.XenotypeDef targetXeno = ResolveSyncedXenotype(genes.Xenotype, tier, onlyIfUnset);
            if (targetXeno != null)
            {
                genes.SetXenotypeDirect(targetXeno);
            }
        }

        public static bool IsAllowedPersonaSurgery(RecipeDef recipe)
        {
            if (recipe == null)
            {
                return false;
            }

            return recipe.HasModExtension<PeskyPersonae.Health.PersonaSurgeryExtension>()
                || recipe.workerClass == typeof(PeskyPersonae.Production.RecipeWorker_ExtractPersonaCore)
                || recipe.workerClass == typeof(PeskyPersonae.Production.RecipeWorker_ReshellPersona)
                || recipe.workerClass == typeof(PeskyPersonae.Production.RecipeWorker_UpgradePersonaCore);
        }

        public static bool IsFleshOrPersonaSocialRace(RaceProperties raceProps)
        {
            if (raceProps == null)
            {
                return false;
            }

            if (raceProps.IsFlesh)
            {
                return true;
            }

            return raceProps.Humanlike
                && (raceProps.FleshType == PersonaDefOf.PP_PersonaFlesh
                    || raceProps.FleshType?.defName == "PP_PersonaFlesh");
        }

        public static int SanitizeStalePersonaLoveRelations(Pawn pawn)
        {
            List<DirectPawnRelation> direct = pawn?.relations?.DirectRelations;
            if (direct == null || direct.Count <= 1)
            {
                return 0;
            }

            PawnRelationDef loverDef = PawnRelationDefOf.Lover;
            PawnRelationDef fianceDef = PawnRelationDefOf.Fiance;
            PawnRelationDef exLoverDef = PawnRelationDefOf.ExLover;
            if (loverDef == null || exLoverDef == null)
            {
                return 0;
            }

            var loveRels = new List<DirectPawnRelation>();
            for (int i = 0; i < direct.Count; i++)
            {
                DirectPawnRelation rel = direct[i];
                if (rel?.otherPawn != null && (rel.def == loverDef || (fianceDef != null && rel.def == fianceDef)))
                {
                    loveRels.Add(rel);
                }
            }

            if (loveRels.Count <= 1)
            {
                return 0;
            }

            // If pawn has an Ideo that explicitly permits multiple love partners, keep them.
            if (Current.Game != null && pawn.Ideo != null)
            {
                HistoryEvent ev = new HistoryEvent(
                    LovePartnerRelationUtility.GetHistoryEventForLoveRelationCountPlusOne(pawn),
                    pawn.Named(HistoryEventArgsNames.Doer));
                if (IdeoUtility.DoerWillingToDo(ev))
                {
                    return 0;
                }
            }

            // Keep the newest lover/fiance relation (or highest opinion if startTicks tie) and convert older stale ones to ExLover.
            DirectPawnRelation keep = loveRels[0];
            for (int i = 1; i < loveRels.Count; i++)
            {
                DirectPawnRelation candidate = loveRels[i];
                if (candidate.startTicks > keep.startTicks
                    || (candidate.startTicks == keep.startTicks
                        && pawn.relations.OpinionOf(candidate.otherPawn) > pawn.relations.OpinionOf(keep.otherPawn)))
                {
                    keep = candidate;
                }
            }

            int converted = 0;
            for (int i = 0; i < loveRels.Count; i++)
            {
                DirectPawnRelation rel = loveRels[i];
                if (rel == keep || rel.otherPawn == null)
                {
                    continue;
                }

                Pawn oldPartner = rel.otherPawn;
                pawn.relations.TryRemoveDirectRelation(rel.def, oldPartner);
                if (!pawn.relations.DirectRelationExists(exLoverDef, oldPartner))
                {
                    pawn.relations.AddDirectRelation(exLoverDef, oldPartner);
                }
                converted++;
            }

            return converted;
        }
    }
}
