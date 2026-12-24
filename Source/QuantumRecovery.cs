using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Lilly.QuantumBed
{
    public class CompProperties_QuantumRecovery : CompProperties
    {
        public CompProperties_QuantumRecovery() { compClass = typeof(CompQuantumRecovery); }
    }

    public class CompQuantumRecovery : ThingComp
    {
        private readonly List<Hediff> removable = new List<Hediff>();

        public override void CompTickRare()
        {
            base.CompTickRare();
            var bed = parent as Building_Bed;
            if (bed == null || !bed.Spawned) return;
            foreach (Pawn pawn in bed.CurOccupants)
            {
                if (pawn == null || pawn.Dead || pawn.health == null) continue;
                Recover(pawn);
            }
        }

        private void Recover(Pawn pawn)
        {
            var settings = QuantumMod.Settings;
            if (pawn.needs != null)
            {
                if ((settings == null || settings.rest) && pawn.needs.rest != null) pawn.needs.rest.CurLevelPercentage = 1f;
                if ((settings == null || settings.mood) && pawn.needs.mood != null) pawn.needs.mood.CurLevelPercentage = 1f;
                if ((settings == null || settings.allNeeds) && pawn.needs.AllNeeds != null)
                    foreach (var need in pawn.needs.AllNeeds)
                        if (need != null && need != pawn.needs.rest && need != pawn.needs.mood) need.CurLevelPercentage = 1f;
            }

            if (settings != null && !settings.heal) return;
            var health = pawn.health;
            var set = health.hediffSet;
            removable.Clear();
            foreach (Hediff h in set.hediffs)
            {
                // Preserve implants and beneficial conditions.
                if (h.def.isBad && !(h is Hediff_AddedPart) && ((settings == null || settings.restoreParts) || !(h is Hediff_MissingPart)))
                    removable.Add(h);
            }
            foreach (Hediff h in removable)
            {
                if (!set.hediffs.Contains(h)) continue;
                if (h is Hediff_MissingPart && h.Part != null)
                    health.RestorePart(h.Part);
                else
                    health.RemoveHediff(h);
            }
            removable.Clear();
        }
    }
}
