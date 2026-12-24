using RimWorld;
using UnityEngine;
using Verse;

namespace Lilly.QuantumBed
{
    public class QuantumSettings : ModSettings
    {
        public bool heal = true;
        public bool allNeeds = true;
        public bool mood = true;
        public bool rest = true;
        public bool restoreParts = true;
        public int slots = 32;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref heal, "heal", true);
            Scribe_Values.Look(ref allNeeds, "allNeeds", true);
            Scribe_Values.Look(ref mood, "mood", true);
            Scribe_Values.Look(ref rest, "rest", true);
            Scribe_Values.Look(ref restoreParts, "restoreParts", true);
            Scribe_Values.Look(ref slots, "slots", 32);
            slots = Mathf.Clamp(slots, 1, 256);
        }
    }

    public class QuantumMod : Mod
    {
        public static QuantumSettings Settings;
        public QuantumMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<QuantumSettings>();
        }

        public override string SettingsCategory() => "Lilly Quantum Bed";

        public override void DoSettingsWindowContents(Rect rect)
        {
            var list = new Listing_Standard();
            list.Begin(rect);
            list.CheckboxLabeled("LQB_Heal".Translate(), ref Settings.heal);
            list.CheckboxLabeled("LQB_RestoreParts".Translate(), ref Settings.restoreParts);
            list.CheckboxLabeled("LQB_AllNeeds".Translate(), ref Settings.allNeeds);
            list.CheckboxLabeled("LQB_Mood".Translate(), ref Settings.mood);
            list.CheckboxLabeled("LQB_Rest".Translate(), ref Settings.rest);
            list.Label("LQB_Slots".Translate() + ": " + Settings.slots);
            Settings.slots = Mathf.RoundToInt(list.Slider(Settings.slots, 1f, 256f));
            list.End();
        }
    }
}
