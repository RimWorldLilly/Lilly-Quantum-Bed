using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Lilly.QuantumBed
{
    [StaticConstructorOnStartup]
    public static class QuantumStartup
    {
        static QuantumStartup() { new Harmony("Lilly.QuantumBed").PatchAll(); }
        public static int Slots => QuantumMod.Settings?.slots ?? 32;
        public static bool IsQuantum(Building_Bed bed) => bed != null && bed.def.defName == "Lilly_QuantumBed";
    }

    [HarmonyPatch(typeof(Building_Bed), "get_SleepingSlotsCount")]
    public static class QuantumSlots
    {
        public static void Postfix(Building_Bed __instance, ref int __result)
        {
            if (QuantumStartup.IsQuantum(__instance)) __result = QuantumStartup.Slots;
        }
    }

    // All virtual slots share the same physical head and foot positions.
    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.GetSleepingSlotPos))]
    public static class QuantumHead
    {
        public static bool Prefix(Building_Bed __instance, int index, ref IntVec3 __result)
        {
            if (!QuantumStartup.IsQuantum(__instance)) return true;
            __result = BedUtility.GetSleepingSlotPos(0, __instance.Position, __instance.Rotation, __instance.def.size);
            return false;
        }
    }

    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.GetFootSlotPos))]
    public static class QuantumFeet
    {
        public static bool Prefix(Building_Bed __instance, int index, ref IntVec3 __result)
        {
            if (!QuantumStartup.IsQuantum(__instance)) return true;
            __result = BedUtility.GetFeetSlotPos(0, __instance.Position, __instance.Rotation, __instance.def.size);
            return false;
        }
    }

    [HarmonyPatch(typeof(Building_Bed), nameof(Building_Bed.GetCurOccupant))]
    public static class QuantumOccupant
    {
        public static bool Prefix(Building_Bed __instance, int slotIndex, ref Pawn __result)
        {
            if (!QuantumStartup.IsQuantum(__instance)) return true;
            __result = null;
            if (!__instance.Spawned || slotIndex < 0 || slotIndex >= QuantumStartup.Slots) return false;

            // All virtual slots share one cell, so return the next eligible pawn for each slot.
            // Patients can temporarily switch away from LayDown while being tended. Only reject
            // a pawn when its current job explicitly points to a different bed.
            List<Thing> things = __instance.Map.thingGrid.ThingsListAt(__instance.GetSleepingSlotPos(0));
            int index = 0;
            for (int i = 0; i < things.Count; i++)
            {
                Pawn p = things[i] as Pawn;
                if (p == null || p.CurJob == null || !p.GetPosture().InBed()) continue;

                Building_Bed targetABed = p.CurJob.targetA.Thing as Building_Bed;
                Building_Bed targetBBed = p.CurJob.targetB.Thing as Building_Bed;
                if ((targetABed != null && targetABed != __instance) ||
                    (targetBBed != null && targetBBed != __instance)) continue;

                if (index++ == slotIndex) { __result = p; break; }
            }
            return false;
        }
    }

    // Give each overlapping patient a separate cardinal interaction cell.
    // This prevents multiple doctors from trying to stand on the same tile.
    [HarmonyPatch(typeof(Pawn), "get_InteractionCell")]
    public static class QuantumTreatmentInteractionCell
    {
        private static readonly IntVec3[] HorizontalOffsets =
        {
            new IntVec3(0, 0, 1),
            new IntVec3(0, 0, -1),
            new IntVec3(-1, 0, 0),
            new IntVec3(1, 0, 0)
        };

        private static readonly IntVec3[] VerticalOffsets =
        {
            new IntVec3(-1, 0, 0),
            new IntVec3(1, 0, 0),
            new IntVec3(0, 0, 1),
            new IntVec3(0, 0, -1)
        };

        public static bool Prefix(Pawn __instance, ref IntVec3 __result)
        {
            if (__instance == null || !__instance.Spawned) return true;

            Building_Bed bed = __instance.CurrentBed();
            if (!QuantumStartup.IsQuantum(bed)) return true;

            Map map = __instance.Map;
            CellRect bedRect = bed.OccupiedRect();
            IntVec3[] offsets = bed.Rotation.IsHorizontal ? HorizontalOffsets : VerticalOffsets;
            // There are at most four cardinal candidates. Keep them in locals rather
            // than allocating a temporary List every time InteractionCell is queried.
            IntVec3 candidate0 = default(IntVec3);
            IntVec3 candidate1 = default(IntVec3);
            IntVec3 candidate2 = default(IntVec3);
            IntVec3 candidate3 = default(IntVec3);
            int candidateCount = 0;

            for (int i = 0; i < offsets.Length; i++)
            {
                IntVec3 cell = __instance.Position + offsets[i];
                if (!cell.InBounds(map) || !cell.Standable(map) || bedRect.Contains(cell)) continue;
                if (cell.GetDoor(map) != null) continue;

                List<Thing> things = cell.GetThingList(map);
                bool blocked = false;
                for (int j = 0; j < things.Count; j++)
                {
                    Thing thing = things[j];
                    if (thing.def.IsBed)
                    {
                        blocked = true;
                        break;
                    }

                    Pawn otherPawn = thing as Pawn;
                    if (otherPawn != null && otherPawn != __instance)
                    {
                        blocked = true;
                        break;
                    }
                }

                if (blocked) continue;

                switch (candidateCount)
                {
                    case 0: candidate0 = cell; break;
                    case 1: candidate1 = cell; break;
                    case 2: candidate2 = cell; break;
                    default: candidate3 = cell; break;
                }
                candidateCount++;
            }

            if (candidateCount == 0) return true;

            int slotIndex = bed.GetCurOccupantSlotIndex(__instance);
            if (slotIndex < 0) return true;

            switch (slotIndex % candidateCount)
            {
                case 0: __result = candidate0; break;
                case 1: __result = candidate1; break;
                case 2: __result = candidate2; break;
                default: __result = candidate3; break;
            }
            return false;
        }
    }

    // Pawns assigned to the same Quantum Bed may occupy its shared sleeping cell.
    // Keep normal collision rules for every other cell and for unrelated pawns.
    [HarmonyPatch(typeof(PawnUtility), nameof(PawnUtility.PawnBlockingPathAt))]
    public static class QuantumBedPawnStacking
    {
        private static Building_Bed QuantumBedFor(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned) return null;

            Building_Bed currentBed = pawn.CurrentBed();
            if (QuantumStartup.IsQuantum(currentBed)) return currentBed;

            if (pawn.CurJob != null && pawn.CurJob.def == JobDefOf.LayDown)
            {
                Building_Bed targetBed = pawn.CurJob.targetA.Thing as Building_Bed;
                if (QuantumStartup.IsQuantum(targetBed)) return targetBed;
            }

            return null;
        }

        public static bool Prefix(IntVec3 c, Pawn forPawn, ref Pawn __result)
        {
            if (forPawn == null || !forPawn.Spawned) return true;

            Building_Bed bed = QuantumBedFor(forPawn);
            if (!QuantumStartup.IsQuantum(bed) || c != bed.GetSleepingSlotPos(0)) return true;

            List<Thing> things = c.GetThingList(forPawn.Map);
            bool foundOtherPatient = false;
            for (int i = 0; i < things.Count; i++)
            {
                Pawn otherPawn = things[i] as Pawn;
                if (otherPawn == null || otherPawn == forPawn || otherPawn.Downed) continue;
                if (otherPawn.HostileTo(forPawn)) return true;
                if (QuantumBedFor(otherPawn) != bed) return true;
                foundOtherPatient = true;
            }

            if (!foundOtherPatient) return true;

            __result = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(CompAssignableToPawn), "get_MaxAssignedPawnsCount")]
    public static class QuantumOwners
    {
        public static void Postfix(CompAssignableToPawn __instance, ref int __result)
        {
            if (QuantumStartup.IsQuantum(__instance.parent as Building_Bed)) __result = QuantumStartup.Slots;
        }
    }
}

namespace Lilly.QuantumBed
{
    [HarmonyPatch(typeof(CompAssignableToPawn), "get_TotalSlots")]
    public static class QuantumTotalSlots
    {
        public static void Postfix(CompAssignableToPawn __instance, ref int __result)
        {
            if (QuantumStartup.IsQuantum(__instance.parent as Building_Bed)) __result = QuantumStartup.Slots;
        }
    }

    [HarmonyPatch(typeof(CompAssignableToPawn), "get_HasFreeSlot")]
    public static class QuantumFreeSlots
    {
        public static void Postfix(CompAssignableToPawn __instance, ref bool __result)
        {
            if (QuantumStartup.IsQuantum(__instance.parent as Building_Bed))
                __result = __instance.AssignedPawnsForReading.Count < QuantumStartup.Slots;
        }
    }
}
