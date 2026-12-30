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

    // Each virtual patient slot needs its own reachable approach cell for tending.
    // Without this, all overlapping patients expose the same Pawn.InteractionCell and
    // multiple doctors converge on one tile.
    [HarmonyPatch(typeof(Pawn), "get_InteractionCell")]
    public static class QuantumTreatmentInteractionCell
    {
        private static readonly IntVec3[] AdjacentOffsets =
        {
            new IntVec3(0, 0, 1),
            new IntVec3(1, 0, 1),
            new IntVec3(1, 0, 0),
            new IntVec3(1, 0, -1),
            new IntVec3(0, 0, -1),
            new IntVec3(-1, 0, -1),
            new IntVec3(-1, 0, 0),
            new IntVec3(-1, 0, 1)
        };

        public static bool Prefix(Pawn __instance, ref IntVec3 __result)
        {
            if (__instance == null || !__instance.Spawned) return true;

            Building_Bed bed = __instance.CurrentBed();
            if (!QuantumStartup.IsQuantum(bed)) return true;

            Map map = __instance.Map;
            CellRect bedRect = bed.OccupiedRect();
            LocalTargetInfo target = new LocalTargetInfo(__instance);
            List<IntVec3> candidates = new List<IntVec3>(AdjacentOffsets.Length);

            for (int i = 0; i < AdjacentOffsets.Length; i++)
            {
                IntVec3 cell = __instance.Position + AdjacentOffsets[i];
                if (!cell.InBounds(map) || !cell.Standable(map) || bedRect.Contains(cell)) continue;
                if (cell.GetDoor(map) != null) continue;
                if (!TouchPathEndModeUtility.IsAdjacentOrInsideAndAllowedToTouch(cell, target, map)) continue;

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
                    if (otherPawn != null && otherPawn != __instance &&
                        otherPawn.GetPosture() != PawnPosture.LayingInBed)
                    {
                        blocked = true;
                        break;
                    }
                }

                if (!blocked) candidates.Add(cell);
            }

            if (candidates.Count == 0) return true;

            int slotIndex = bed.GetCurOccupantSlotIndex(__instance);
            __result = candidates[slotIndex % candidates.Count];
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
