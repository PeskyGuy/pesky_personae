using Verse;

namespace PeskyPersonae.Core
{
    public class PersonaSettings : ModSettings
    {
        public bool generateWastepacks = true;
        public bool collapseLowTierColonistBar = false;
        public int t1WorkScanBackoffTicks = 150;
        public int lowTierApparelCooldownTicks = 2500;
        public float npcCoreSalvageMultiplier = 1.0f;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref generateWastepacks, "generateWastepacks", true);
            Scribe_Values.Look(ref collapseLowTierColonistBar, "collapseLowTierColonistBar", false);
            Scribe_Values.Look(ref t1WorkScanBackoffTicks, "t1WorkScanBackoffTicks", 150);
            Scribe_Values.Look(ref lowTierApparelCooldownTicks, "lowTierApparelCooldownTicks", 2500);
            Scribe_Values.Look(ref npcCoreSalvageMultiplier, "npcCoreSalvageMultiplier", 1.0f);
        }
    }
}
