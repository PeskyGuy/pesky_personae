using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PeskyPersonae.Core
{
    public static partial class PersonaUtility
    {
        public static bool TryGetVisualFrameTier(Pawn pawn, out int tier)
        {
            if (TryGetTierExtension(pawn, out PersonaTierExtension ext))
            {
                tier = (int)ext.TierKind;
                return true;
            }

            Pawn_GeneTracker geneTracker = pawn?.genes;
            if (geneTracker != null)
            {
                List<Gene> genes = geneTracker.GenesListForReading;
                if (genes != null)
                {
                    for (int i = 0; i < genes.Count; i++)
                    {
                        Gene gene = genes[i];
                        if (gene != null && gene.Active && TryParseFrameTierFromDefName(gene.def?.defName, out tier))
                        {
                            return true;
                        }
                    }
                }

                if (TryParseFrameTierFromDefName(geneTracker.Xenotype?.defName, out tier))
                {
                    return true;
                }
            }

            tier = 0;
            return false;
        }

        public static bool HasPersonaVisualIdentity(Pawn pawn)
        {
            return TryGetVisualFrameTier(pawn, out _)
                || IsUniversalPersonaHead(pawn?.story?.headType);
        }

        public static HeadTypeDef[] GetUniversalHeadTypes()
        {
            return new[]
            {
                PersonaDefOf.PP_Head_Agri,
                PersonaDefOf.PP_Head_Centi,
                PersonaDefOf.PP_Head_Clean,
                PersonaDefOf.PP_Head_Construct,
                PersonaDefOf.PP_Head_Fabri,
                PersonaDefOf.PP_Head_Hauler,
                PersonaDefOf.PP_Head_Lancer,
                PersonaDefOf.PP_Head_Mili,
                PersonaDefOf.PP_Head_Sentry
            };
        }

        public static bool IsUniversalPersonaHead(HeadTypeDef headType)
        {
            return headType?.defName != null && headType.defName.StartsWith("PP_Head_", StringComparison.Ordinal);
        }

        public static HeadTypeDef PickRandomUniversalHead()
        {
            HeadTypeDef selected = null;
            int count = 0;

            List<HeadTypeDef> loaded = DefDatabase<HeadTypeDef>.AllDefsListForReading;
            if (loaded != null && loaded.Count > 0)
            {
                for (int i = 0; i < loaded.Count; i++)
                {
                    if (!IsUniversalPersonaHead(loaded[i]))
                    {
                        continue;
                    }
                    count++;
                    if (Rand.RangeInclusive(1, count) == 1)
                    {
                        selected = loaded[i];
                    }
                }
                if (selected != null)
                {
                    return selected;
                }
            }

            HeadTypeDef[] all = GetUniversalHeadTypes();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null)
                {
                    continue;
                }
                count++;
                if (Rand.RangeInclusive(1, count) == 1)
                {
                    selected = all[i];
                }
            }
            return selected;
        }

        public static GeneDef GetBodyFrameGeneFor(BodyTypeDef bodyType)
        {
            if (bodyType == null)
            {
                return PersonaDefOf.PP_Gene_Body_Standard;
            }

            switch (bodyType.defName)
            {
                case "Female":
                    return PersonaDefOf.PP_Gene_Body_Gynoid;
                case "Thin":
                    return PersonaDefOf.PP_Gene_Body_Spindly;
                case "Hulk":
                    return PersonaDefOf.PP_Gene_Body_Hulking;
                case "Fat":
                    return PersonaDefOf.PP_Gene_Body_Bulky;
                default:
                    return PersonaDefOf.PP_Gene_Body_Standard;
            }
        }

        public static bool IsBodyFrameGene(GeneDef geneDef)
        {
            return geneDef != null && geneDef.GetModExtension<PersonaBodyGeneExtension>() != null;
        }

        public static BodyTypeDef[] GetRefitBodyTypes()
        {
            return new[]
            {
                BodyTypeDefOf.Male,
                BodyTypeDefOf.Female,
                BodyTypeDefOf.Thin,
                BodyTypeDefOf.Hulk,
                BodyTypeDefOf.Fat
            };
        }

        public static string GetBodyFormLabel(BodyTypeDef bodyType)
        {
            if (bodyType == null)
            {
                return "Standard";
            }

            switch (bodyType.defName)
            {
                case "Female":
                    return "Gynoid";
                case "Thin":
                    return "Spindly";
                case "Hulk":
                    return "Hulking";
                case "Fat":
                    return "Bulky";
                default:
                    return "Standard";
            }
        }

        public static bool ApplyPersonaAppearanceRefit(Pawn pawn, HeadTypeDef newHead, BodyTypeDef newBody)
        {
            if (pawn?.story == null || !IsPersonaPawn(pawn))
            {
                return false;
            }

            bool changed = false;
            if (newHead != null && IsUniversalPersonaHead(newHead) && pawn.story.headType != newHead)
            {
                pawn.story.headType = newHead;
                changed = true;
            }

            if (newBody != null)
            {
                if (pawn.story.bodyType != newBody)
                {
                    pawn.story.bodyType = newBody;
                    changed = true;
                }

                if (pawn.genes != null && ModsConfig.BiotechActive)
                {
                    GeneDef targetGene = GetBodyFrameGeneFor(newBody);
                    List<Gene> genes = pawn.genes.GenesListForReading;
                    if (genes != null)
                    {
                        for (int i = genes.Count - 1; i >= 0; i--)
                        {
                            Gene g = genes[i];
                            if (g != null && IsBodyFrameGene(g.def) && g.def != targetGene)
                            {
                                pawn.genes.RemoveGene(g);
                                changed = true;
                            }
                        }
                    }

                    if (targetGene != null && pawn.genes.GetGene(targetGene) == null)
                    {
                        pawn.genes.AddGene(targetGene, xenogene: false);
                        changed = true;
                    }
                }
            }

            if (changed && Current.Game != null && pawn.RaceProps != null)
            {
                pawn.Drawer?.renderer?.SetAllGraphicsDirty();
            }

            return changed;
        }

        public static string GetBackstoryCategoryForTier(PersonaTierKind tier)
        {
            switch (tier)
            {
                case PersonaTierKind.Classifier:
                    return "PP_Backstory_Classifier";
                case PersonaTierKind.Emulator:
                    return "PP_Backstory_Emulator";
                case PersonaTierKind.Subpersona:
                    return "PP_Backstory_Subpersona";
                case PersonaTierKind.Persona:
                    return "PP_Backstory_Persona";
                default:
                    return "PP_Backstory_Classifier";
            }
        }

        public static BackstoryDef GetColonyAdulthoodForTier(PersonaTierKind tier)
        {
            switch (tier)
            {
                case PersonaTierKind.Classifier:
                    return PersonaDefOf.PP_BS_Colony_Adult_Classifier ?? DefDatabase<BackstoryDef>.GetNamedSilentFail("PP_BS_Colony_Adult_Classifier");
                case PersonaTierKind.Emulator:
                    return PersonaDefOf.PP_BS_Colony_Adult_Emulator ?? DefDatabase<BackstoryDef>.GetNamedSilentFail("PP_BS_Colony_Adult_Emulator");
                case PersonaTierKind.Subpersona:
                    return PersonaDefOf.PP_BS_Colony_Adult_Subpersona ?? DefDatabase<BackstoryDef>.GetNamedSilentFail("PP_BS_Colony_Adult_Subpersona");
                case PersonaTierKind.Persona:
                    return PersonaDefOf.PP_BS_Colony_Adult_Persona ?? DefDatabase<BackstoryDef>.GetNamedSilentFail("PP_BS_Colony_Adult_Persona");
                default:
                    return PersonaDefOf.PP_BS_Colony_Adult_Classifier ?? DefDatabase<BackstoryDef>.GetNamedSilentFail("PP_BS_Colony_Adult_Classifier");
            }
        }

        public static bool IsColonyBuiltAdulthood(string defName)
        {
            return !string.IsNullOrEmpty(defName)
                && defName.StartsWith("PP_BS_Colony_Adult_", StringComparison.Ordinal);
        }

        public static void AssignColonyBuiltBackstories(Pawn pawn)
        {
            if (pawn?.story == null || !TryGetCoreTierExtension(pawn, out PersonaTierExtension coreExt))
            {
                return;
            }

            BackstoryDef childhood = PersonaDefOf.PP_BS_Colony_Childhood
                ?? DefDatabase<BackstoryDef>.GetNamedSilentFail("PP_BS_Colony_Childhood");
            if (childhood != null)
            {
                pawn.story.Childhood = childhood;
            }

            BackstoryDef adulthood = GetColonyAdulthoodForTier(coreExt.TierKind);
            if (adulthood != null)
            {
                pawn.story.Adulthood = adulthood;
            }

            if (Current.Game != null)
            {
                pawn.Notify_DisabledWorkTypesChanged();
            }
        }

        public static void EnsurePersonaBackstories(Pawn pawn, int tierOverride = 0)
        {
            if (pawn?.story == null)
            {
                return;
            }

            PersonaTierKind tierKind;
            if (tierOverride >= 1 && tierOverride <= 4)
            {
                tierKind = (PersonaTierKind)tierOverride;
            }
            else if (TryGetCoreTierExtension(pawn, out PersonaTierExtension coreExt))
            {
                tierKind = coreExt.TierKind;
            }
            else if (TryResolveTierExtension(pawn, out PersonaTierExtension ext))
            {
                tierKind = ext.TierKind;
            }
            else if (TryGetVisualFrameTier(pawn, out int visualTier))
            {
                tierKind = (PersonaTierKind)visualTier;
            }
            else
            {
                return;
            }

            string category = GetBackstoryCategoryForTier(tierKind);
            WorkTags kindRequired = pawn.kindDef != null ? pawn.kindDef.requiredWorkTags : WorkTags.None;
            bool hasColonyChild = pawn.story.Childhood?.defName == "PP_BS_Colony_Childhood";
            if (!hasColonyChild && !HasBackstoryInCategory(pawn.story.Childhood, category))
            {
                BackstoryDef child = PickRandomBackstory(BackstorySlot.Childhood, category, kindRequired, pawn.story.Adulthood);
                if (child != null)
                {
                    pawn.story.Childhood = child;
                }
            }

            bool hasColonyAdult = IsColonyBuiltAdulthood(pawn.story.Adulthood?.defName);
            if (!hasColonyAdult && !HasBackstoryInCategory(pawn.story.Adulthood, category))
            {
                BackstoryDef adult = PickRandomBackstory(BackstorySlot.Adulthood, category, kindRequired, pawn.story.Childhood);
                if (adult != null)
                {
                    pawn.story.Adulthood = adult;
                }
            }
        }

        public static bool HasBackstoryInCategory(BackstoryDef backstory, string category)
        {
            return backstory?.spawnCategories != null && backstory.spawnCategories.Contains(category);
        }

        public static BackstoryDef PickRandomBackstory(
            BackstorySlot slot,
            string category,
            WorkTags requiredWorkTags = WorkTags.None,
            BackstoryDef pairedBackstory = null)
        {
            List<BackstoryDef> all = DefDatabase<BackstoryDef>.AllDefsListForReading;
            if (all == null || all.Count == 0)
            {
                return null;
            }

            BackstoryDef selected = null;
            BackstoryDef fallback = null;
            int matches = 0;
            int fallbackMatches = 0;
            WorkTags pairedRequired = pairedBackstory != null ? pairedBackstory.requiredWorkTags : WorkTags.None;
            WorkTags pairedDisables = pairedBackstory != null ? pairedBackstory.workDisables : WorkTags.None;

            for (int i = 0; i < all.Count; i++)
            {
                BackstoryDef candidate = all[i];
                if (candidate == null || candidate.slot != slot || !HasBackstoryInCategory(candidate, category))
                {
                    continue;
                }

                fallbackMatches++;
                if (Rand.RangeInclusive(1, fallbackMatches) == 1)
                {
                    fallback = candidate;
                }

                if ((candidate.workDisables & requiredWorkTags) != WorkTags.None
                    || (candidate.workDisables & pairedRequired) != WorkTags.None
                    || (pairedDisables & candidate.requiredWorkTags) != WorkTags.None)
                {
                    continue;
                }

                matches++;
                if (Rand.RangeInclusive(1, matches) == 1)
                {
                    selected = candidate;
                }
            }

            return selected ?? fallback;
        }
    }
}
