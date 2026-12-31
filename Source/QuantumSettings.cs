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
        public int maximumSlots = 256;
        public override void ExposeData()
        {
            Scribe_Values.Look(ref heal, "heal", true);
            Scribe_Values.Look(ref allNeeds, "allNeeds", true);
            Scribe_Values.Look(ref mood, "mood", true);
            Scribe_Values.Look(ref rest, "rest", true);
            Scribe_Values.Look(ref restoreParts, "restoreParts", true);
            Scribe_Values.Look(ref slots, "slots", 32);
            Scribe_Values.Look(ref maximumSlots, "maximumSlots", 256);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                maximumSlots = Mathf.Clamp(maximumSlots, 1, 4096);
                slots = Mathf.Clamp(slots, 1, maximumSlots);
            }
        }
    }

    public class QuantumMod : Mod
    {
        public static QuantumSettings Settings;
        private string slotsBuffer = "32";
        private string maximumSlotsBuffer = "256";

        public QuantumMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<QuantumSettings>();
            slotsBuffer = Settings.slots.ToString();
            maximumSlotsBuffer = Settings.maximumSlots.ToString();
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
            list.Label("LQB_MaximumSlots".Translate() + ": " + Settings.maximumSlots);
            Rect maximumRow = list.GetRect(30f);
            Rect maximumSlider = new Rect(maximumRow.x, maximumRow.y, maximumRow.width * 0.65f, maximumRow.height);
            Rect maximumInput = new Rect(maximumSlider.xMax + 8f, maximumRow.y,
                maximumRow.width - maximumSlider.width - 8f, maximumRow.height);
            int previousMaximum = Settings.maximumSlots;
            Settings.maximumSlots = Mathf.RoundToInt(Widgets.HorizontalSlider(
                maximumSlider, Settings.maximumSlots, 1f, 4096f, false, null, null, null, 1f));
            if (Settings.maximumSlots != previousMaximum)
                maximumSlotsBuffer = Settings.maximumSlots.ToString();
            Widgets.TextFieldNumeric<int>(maximumInput, ref Settings.maximumSlots,
                ref maximumSlotsBuffer, 1, 4096);
            Settings.maximumSlots = Mathf.Clamp(Settings.maximumSlots, 1, 4096);
            if (Settings.slots > Settings.maximumSlots)
            {
                Settings.slots = Settings.maximumSlots;
                slotsBuffer = Settings.slots.ToString();
            }

            list.Label("LQB_Slots".Translate() + ": " + Settings.slots);
            Rect slotsRow = list.GetRect(30f);
            Rect slotsSlider = new Rect(slotsRow.x, slotsRow.y, slotsRow.width * 0.65f, slotsRow.height);
            Rect slotsInput = new Rect(slotsSlider.xMax + 8f, slotsRow.y,
                slotsRow.width - slotsSlider.width - 8f, slotsRow.height);
            int previousSlots = Settings.slots;
            Settings.slots = Mathf.RoundToInt(Widgets.HorizontalSlider(
                slotsSlider, Settings.slots, 1f, Settings.maximumSlots, false, null, null, null, 1f));
            if (Settings.slots != previousSlots)
                slotsBuffer = Settings.slots.ToString();
            Widgets.TextFieldNumeric<int>(slotsInput, ref Settings.slots,
                ref slotsBuffer, 1, Settings.maximumSlots);
            Settings.slots = Mathf.Clamp(Settings.slots, 1, Settings.maximumSlots);
            list.End();
        }
    }
}
