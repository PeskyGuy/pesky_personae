using System.Collections.Generic;
using System.Linq;
using System.Text;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Production
{
    public class CompProperties_PersonaIdentity : CompProperties
    {
        public CompProperties_PersonaIdentity()
        {
            compClass = typeof(CompPersonaIdentity);
        }
    }

    public class PersonaSavedSkill : IExposable
    {
        public string skillDefName;
        public int level;
        public Passion passion;
        public float xpSinceLastLevel;

        public PersonaSavedSkill()
        {
        }

        public PersonaSavedSkill(string skillDefName, int level, Passion passion, float xpSinceLastLevel)
        {
            this.skillDefName = skillDefName;
            this.level = level;
            this.passion = passion;
            this.xpSinceLastLevel = xpSinceLastLevel;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref skillDefName, "skillDefName");
            Scribe_Values.Look(ref level, "level", 0);
            Scribe_Values.Look(ref passion, "passion", Passion.None);
            Scribe_Values.Look(ref xpSinceLastLevel, "xpSinceLastLevel", 0f);
        }
    }

    public class PersonaSavedTrait : IExposable
    {
        public string traitDefName;
        public int degree;

        public PersonaSavedTrait()
        {
        }

        public PersonaSavedTrait(string traitDefName, int degree)
        {
            this.traitDefName = traitDefName;
            this.degree = degree;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref traitDefName, "traitDefName");
            Scribe_Values.Look(ref degree, "degree", 0);
        }
    }

    public class CompPersonaIdentity : ThingComp
    {
        private bool hasIdentity;
        private bool isEncryptedForeign;
        private PersonaTierKind sourceTier = PersonaTierKind.Emulator;
        private bool isTripleName;
        private string nameFirst;
        private string nameNick;
        private string nameLast;
        private string nameSingle;
        private Gender gender = Gender.None;
        private string bodyTypeDefName;
        private string headTypeDefName;
        private string childhoodDefName;
        private string adulthoodDefName;
        private Color? accentColor;
        private List<PersonaSavedSkill> savedSkills = new List<PersonaSavedSkill>();
        private List<PersonaSavedTrait> savedTraits = new List<PersonaSavedTrait>();

        public bool HasIdentity => hasIdentity;

        public bool IsEncryptedForeign => isEncryptedForeign;

        public PersonaTierKind SourceTier => sourceTier;

        public void SetEncryptedForeign(bool encrypted)
        {
            isEncryptedForeign = encrypted;
        }

        public void WipeIdentity()
        {
            hasIdentity = false;
            isEncryptedForeign = false;
            isTripleName = false;
            nameFirst = null;
            nameNick = null;
            nameLast = null;
            nameSingle = null;
            gender = Gender.None;
            bodyTypeDefName = null;
            headTypeDefName = null;
            childhoodDefName = null;
            adulthoodDefName = null;
            accentColor = null;
            savedSkills?.Clear();
            savedTraits?.Clear();
        }

        public string HeadTypeDefName => headTypeDefName;

        public IReadOnlyList<PersonaSavedSkill> SavedSkills => savedSkills;

        public IReadOnlyList<PersonaSavedTrait> SavedTraits => savedTraits;

        public string DisplayName
        {
            get
            {
                if (!hasIdentity)
                {
                    return string.Empty;
                }

                if (isTripleName)
                {
                    return !string.IsNullOrEmpty(nameNick) ? nameNick : $"{nameFirst} {nameLast}".Trim();
                }

                return !string.IsNullOrEmpty(nameSingle) ? nameSingle : "Persona";
            }
        }

        public void CaptureFrom(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            hasIdentity = true;
            sourceTier = PersonaUtility.TryGetCoreTierExtension(pawn, out PersonaTierExtension ext)
                ? ext.TierKind
                : PersonaTierKind.Emulator;
            gender = pawn.gender;

            if (pawn.Name is NameTriple triple)
            {
                isTripleName = true;
                nameFirst = triple.First;
                nameNick = triple.Nick;
                nameLast = triple.Last;
                nameSingle = null;
            }
            else if (pawn.Name != null)
            {
                isTripleName = false;
                nameSingle = pawn.Name.ToStringFull;
                nameFirst = null;
                nameNick = null;
                nameLast = null;
            }

            if (pawn.story != null)
            {
                bodyTypeDefName = pawn.story.bodyType?.defName;
                headTypeDefName = pawn.story.headType?.defName;
                childhoodDefName = pawn.story.Childhood?.defName;
                adulthoodDefName = pawn.story.Adulthood?.defName;
            }

            accentColor = pawn.TryGetComp<CompPersonaFrame>()?.accentColor;

            savedSkills = new List<PersonaSavedSkill>();
            if (pawn.skills?.skills != null)
            {
                for (int i = 0; i < pawn.skills.skills.Count; i++)
                {
                    SkillRecord rec = pawn.skills.skills[i];
                    if (rec?.def != null)
                    {
                        savedSkills.Add(new PersonaSavedSkill(rec.def.defName, rec.levelInt, rec.passion, rec.xpSinceLastLevel));
                    }
                }
            }

            savedTraits = new List<PersonaSavedTrait>();
            if (pawn.story?.traits?.allTraits != null)
            {
                for (int i = 0; i < pawn.story.traits.allTraits.Count; i++)
                {
                    Trait tr = pawn.story.traits.allTraits[i];
                    if (tr?.def != null)
                    {
                        savedTraits.Add(new PersonaSavedTrait(tr.def.defName, tr.Degree));
                    }
                }
            }
        }

        public void ApplyTo(Pawn target, PersonaTierExtension targetExt)
        {
            if (!hasIdentity || target == null)
            {
                return;
            }

            int maxSkill = targetExt != null ? targetExt.maxSkillLevel : 20;
            bool allowPassions = targetExt == null || targetExt.allowPassions;
            bool allowTraits = targetExt == null || targetExt.allowTraits;
            int maxTraits = targetExt != null ? targetExt.maxTraits : 4;

            if (isTripleName && !string.IsNullOrEmpty(nameFirst))
            {
                target.Name = new NameTriple(nameFirst, nameNick ?? nameFirst, nameLast ?? string.Empty);
            }
            else if (!string.IsNullOrEmpty(nameSingle))
            {
                target.Name = new NameSingle(nameSingle);
            }

            if (gender != Gender.None)
            {
                target.gender = gender;
            }

            if (target.story != null)
            {
                if (!string.IsNullOrEmpty(bodyTypeDefName))
                {
                    BodyTypeDef bt = DefDatabase<BodyTypeDef>.GetNamedSilentFail(bodyTypeDefName);
                    if (bt != null)
                    {
                        target.story.bodyType = bt;
                    }
                }

                if (!string.IsNullOrEmpty(headTypeDefName))
                {
                    HeadTypeDef ht = DefDatabase<HeadTypeDef>.GetNamedSilentFail(headTypeDefName);
                    if (ht != null && PersonaUtility.IsUniversalPersonaHead(ht))
                    {
                        target.story.headType = ht;
                    }
                }

                if (!string.IsNullOrEmpty(childhoodDefName))
                {
                    BackstoryDef child = DefDatabase<BackstoryDef>.GetNamedSilentFail(childhoodDefName);
                    if (child != null)
                    {
                        target.story.Childhood = child;
                    }
                }

                if (!string.IsNullOrEmpty(adulthoodDefName))
                {
                    BackstoryDef adult = (targetExt != null && PersonaUtility.IsColonyBuiltAdulthood(adulthoodDefName))
                        ? PersonaUtility.GetColonyAdulthoodForTier(targetExt.TierKind)
                        : DefDatabase<BackstoryDef>.GetNamedSilentFail(adulthoodDefName);
                    if (adult != null)
                    {
                        target.story.Adulthood = adult;
                    }
                }

                if (target.story.traits != null)
                {
                    target.story.traits.allTraits.Clear();
                    if (allowTraits && savedTraits != null)
                    {
                        int added = 0;
                        for (int i = 0; i < savedTraits.Count && added < maxTraits; i++)
                        {
                            PersonaSavedTrait st = savedTraits[i];
                            TraitDef tDef = DefDatabase<TraitDef>.GetNamedSilentFail(st.traitDefName);
                            if (tDef != null)
                            {
                                target.story.traits.GainTrait(new Trait(tDef, st.degree, forced: true), suppressConflicts: true);
                                added++;
                            }
                        }
                    }
                }
            }

            if (target.skills?.skills != null)
            {
                ApplyIdentitySkills(target.skills.skills, savedSkills, maxSkill, allowPassions);
            }

            CompPersonaFrame targetFrame = target.TryGetComp<CompPersonaFrame>();
            if (targetFrame != null && accentColor.HasValue)
            {
                targetFrame.accentColor = accentColor;
            }

            if (isEncryptedForeign && target.health != null)
            {
                HediffDef encDef = PersonaDefOf.PP_CollectiveEncryption
                    ?? DefDatabase<HediffDef>.GetNamedSilentFail("PP_CollectiveEncryption");
                if (encDef != null && target.health.hediffSet?.GetFirstHediffOfDef(encDef) == null)
                {
                    target.health.AddHediff(encDef);
                }
            }
        }

        public static void ApplyIdentitySkills(
            List<SkillRecord> targetSkills,
            List<PersonaSavedSkill> sourceSkills,
            int maxSkillLevel,
            bool allowPassions)
        {
            if (targetSkills == null || sourceSkills == null)
            {
                return;
            }

            for (int i = 0; i < targetSkills.Count; i++)
            {
                SkillRecord rec = targetSkills[i];
                if (rec?.def == null)
                {
                    continue;
                }

                PersonaSavedSkill match = null;
                for (int j = 0; j < sourceSkills.Count; j++)
                {
                    if (sourceSkills[j].skillDefName == rec.def.defName)
                    {
                        match = sourceSkills[j];
                        break;
                    }
                }

                if (match == null)
                {
                    continue;
                }

                rec.levelInt = PersonaTierMetrics.ClampSkillLevel(match.level, maxSkillLevel);
                rec.passion = allowPassions ? match.passion : Passion.None;
                rec.xpSinceLastLevel = rec.levelInt >= maxSkillLevel ? 0f : match.xpSinceLastLevel;
            }
        }

        public override bool AllowStackWith(Thing other)
        {
            if (HasIdentity || isEncryptedForeign)
            {
                return false;
            }

            CompPersonaIdentity otherComp = other?.TryGetComp<CompPersonaIdentity>();
            if (otherComp != null && (otherComp.HasIdentity || otherComp.IsEncryptedForeign))
            {
                return false;
            }

            return base.AllowStackWith(other);
        }

        public override string TransformLabel(string label)
        {
            if (!HasIdentity && !isEncryptedForeign)
            {
                return base.TransformLabel(label);
            }

            if (isEncryptedForeign)
            {
                string namePart = !string.IsNullOrEmpty(DisplayName) ? DisplayName : "Collective";
                return $"{label} (encrypted: {namePart})";
            }

            return $"{label} ({DisplayName})";
        }

        public override string CompInspectStringExtra()
        {
            if (!HasIdentity && !isEncryptedForeign)
            {
                return null;
            }

            var sb = new StringBuilder();
            if (HasIdentity)
            {
                sb.Append("PP_IdentityStoredHeader".Translate(DisplayName, sourceTier.ToString()));

                if (savedSkills != null && savedSkills.Count > 0)
                {
                    List<PersonaSavedSkill> top = savedSkills
                        .Where(s => s.level > 0)
                        .OrderByDescending(s => s.level)
                        .Take(3)
                        .ToList();
                    if (top.Count > 0)
                    {
                        sb.AppendLine();
                        sb.Append("PP_IdentityTopSkills".Translate(
                            string.Join(", ", top.Select(s => $"{s.skillDefName} {s.level}"))));
                    }
                }
            }

            if (isEncryptedForeign)
            {
                if (sb.Length > 0)
                {
                    sb.AppendLine();
                }

                sb.Append("PP_EncryptedCoreInspect".Translate());
            }

            return sb.ToString();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref hasIdentity, "hasIdentity", false);
            Scribe_Values.Look(ref isEncryptedForeign, "isEncryptedForeign", false);
            Scribe_Values.Look(ref sourceTier, "sourceTier", PersonaTierKind.Emulator);
            Scribe_Values.Look(ref isTripleName, "isTripleName", false);
            Scribe_Values.Look(ref nameFirst, "nameFirst");
            Scribe_Values.Look(ref nameNick, "nameNick");
            Scribe_Values.Look(ref nameLast, "nameLast");
            Scribe_Values.Look(ref nameSingle, "nameSingle");
            Scribe_Values.Look(ref gender, "gender", Gender.None);
            Scribe_Values.Look(ref bodyTypeDefName, "bodyTypeDefName");
            Scribe_Values.Look(ref headTypeDefName, "headTypeDefName");
            Scribe_Values.Look(ref childhoodDefName, "childhoodDefName");
            Scribe_Values.Look(ref adulthoodDefName, "adulthoodDefName");
            Scribe_Values.Look(ref accentColor, "accentColor");
            Scribe_Collections.Look(ref savedSkills, "savedSkills", LookMode.Deep);
            Scribe_Collections.Look(ref savedTraits, "savedTraits", LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                savedSkills ??= new List<PersonaSavedSkill>();
                savedTraits ??= new List<PersonaSavedTrait>();
            }
        }
    }

    public class SpecialThingFilterWorker_ImprintedCore : SpecialThingFilterWorker
    {
        public override bool Matches(Thing t)
        {
            CompPersonaIdentity comp = t?.TryGetComp<CompPersonaIdentity>();
            return comp != null && (comp.HasIdentity || comp.IsEncryptedForeign);
        }

        public override bool CanEverMatch(ThingDef def)
        {
            return def?.HasComp(typeof(CompPersonaIdentity)) == true;
        }
    }

    public class SpecialThingFilterWorker_BlankCore : SpecialThingFilterWorker
    {
        public override bool Matches(Thing t)
        {
            CompPersonaIdentity comp = t?.TryGetComp<CompPersonaIdentity>();
            return comp != null && !comp.HasIdentity && !comp.IsEncryptedForeign;
        }

        public override bool CanEverMatch(ThingDef def)
        {
            return def?.HasComp(typeof(CompPersonaIdentity)) == true;
        }
    }
}
