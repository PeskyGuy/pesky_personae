using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Core
{
    public class PersonaMod : Mod
    {
        public static PersonaSettings Settings { get; private set; }

        public PersonaMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<PersonaSettings>();
            Log.Message("[PeskyPersonae] Initialized.");
        }

        public override string SettingsCategory() => "Pesky's Personae";

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var listing = new Listing_Standard();
            listing.Begin(inRect);

            bool prevCollapse = Settings.collapseLowTierColonistBar;

            listing.CheckboxLabeled(
                "Generate Biotech toxic wastepacks during fabrication and charging",
                ref Settings.generateWastepacks);
            listing.CheckboxLabeled(
                "Collapse Tier 1 (Classifier) units in top colonist bar",
                ref Settings.collapseLowTierColonistBar);

            listing.Gap(8f);
            listing.Label("PP_SettingNpcCoreSalvage".Translate(Settings.npcCoreSalvageMultiplier.ToStringPercent()));
            Settings.npcCoreSalvageMultiplier = Mathf.Round(listing.Slider(Settings.npcCoreSalvageMultiplier, 0f, 2.5f) * 20f) / 20f;

            if (prevCollapse != Settings.collapseLowTierColonistBar && Current.ProgramState == ProgramState.Playing)
            {
                Find.ColonistBar?.MarkColonistsDirty();
            }

            listing.End();
        }
    }

    [StaticConstructorOnStartup]
    public static class HarmonyBootstrap
    {
        static HarmonyBootstrap()
        {
            var harmony = new Harmony("pesky.personae");
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            HarmonyPatches.HarmonyPatches_GeneUI.ApplyOptionalCustomGeneIcons();
            HarmonyPatches.HarmonyPatches_ModCompat.ApplyModCompatibilityPatches(harmony);
        }
    }
}
