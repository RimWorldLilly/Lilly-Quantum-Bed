using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Lilly.QuantumBed
{
    [StaticConstructorOnStartup]
    public static class QuantumStartup
    {
        private sealed class CareCellCache
        {
            public Map Map;
            public IntVec3 BedPosition;
            public Rot4 Rotation;
            public int NextRadius = 1;
            public readonly List<IntVec3> Cells = new List<IntVec3>();

            public void Reset(Building_Bed bed)
            {
                Map = bed.Map;
                BedPosition = bed.Position;
                Rotation = bed.Rotation;
                NextRadius = 1;
                Cells.Clear();
            }
        }

        private static readonly ConditionalWeakTable<Building_Bed, CareCellCache> careCellCaches =
            new ConditionalWeakTable<Building_Bed, CareCellCache>();

        static QuantumStartup() { new Harmony("Lilly.QuantumBed").PatchAll(); }
        public static int Slots => QuantumMod.Settings?.slots ?? 32;
        public static bool IsQuantum(Building_Bed bed) => bed != null && bed.def.defName == "Lilly_QuantumBed";

        // Keep one deterministic service cell per virtual occupant. Temporary pawns and
        // dropped items must not change the mapping while a doctor or warden is travelling.
        public static bool TryGetCareCell(Building_Bed bed, int slotIndex, out IntVec3 result)
        {
            result = IntVec3.Invalid;
            if (!IsQuantum(bed) || !bed.Spawned || slotIndex < 0) return false;

            CareCellCache cache = careCellCaches.GetValue(bed, _ => new CareCellCache());
            if (cache.Map != bed.Map || cache.BedPosition != bed.Position || cache.Rotation != bed.Rotation)
                cache.Reset(bed);

            EnsureCareCells(bed, cache, slotIndex + 1);
            if (slotIndex >= cache.Cells.Count) return false;

            IntVec3 candidate = cache.Cells[slotIndex];
            if (!IsCareCellCandidate(bed, candidate))
            {
                // Rebuild only when static map geometry invalidates the assigned cell.
                // Pawn and item occupancy is deliberately ignored to keep the cell stable.
                cache.Reset(bed);
                EnsureCareCells(bed, cache, slotIndex + 1);
                if (slotIndex >= cache.Cells.Count) return false;
                candidate = cache.Cells[slotIndex];
                if (!IsCareCellCandidate(bed, candidate)) return false;
            }

            result = candidate;
            return true;
        }

        private static void EnsureCareCells(Building_Bed bed, CareCellCache cache, int requiredCount)
        {
            CellRect bedRect = bed.OccupiedRect();
            const int MaximumSearchRadius = 64;

            while (cache.Cells.Count < requiredCount && cache.NextRadius <= MaximumSearchRadius)
            {
                int radius = cache.NextRadius++;
                int minX = bedRect.minX - radius;
                int maxX = bedRect.maxX + radius;
                int minZ = bedRect.minZ - radius;
                int maxZ = bedRect.maxZ + radius;

                // Walk the perimeter of each expanding ring. The order is deterministic
                // and does not depend on which workers or item stacks currently occupy it.
                for (int z = minZ; z <= maxZ && cache.Cells.Count < requiredCount; z++)
                {
                    for (int x = minX; x <= maxX && cache.Cells.Count < requiredCount; x++)
                    {
                        if (x != minX && x != maxX && z != minZ && z != maxZ) continue;

                        IntVec3 cell = new IntVec3(x, 0, z);
                        if (IsCareCellCandidate(bed, cell))
                            cache.Cells.Add(cell);
                    }
                }
            }
        }

        private static bool IsCareCellCandidate(Building_Bed bed, IntVec3 cell)
        {
            Map map = bed.Map;
            if (!cell.InBounds(map) || bed.OccupiedRect().Contains(cell) ||
                !cell.Standable(map) || cell.GetDoor(map) != null)
                return false;

            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
                if (things[i].def.IsBed) return false;

            return true;
        }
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

    // A patient's service cell stays fixed for its virtual slot, even while a worker stands on it.
    [HarmonyPatch(typeof(Pawn), "get_InteractionCell")]
    public static class QuantumTreatmentInteractionCell
    {
        public static bool Prefix(Pawn __instance, ref IntVec3 __result)
        {
            if (__instance == null || !__instance.Spawned) return true;

            Building_Bed bed = __instance.CurrentBed();
            if (!QuantumStartup.IsQuantum(bed)) return true;

            int slotIndex = bed.GetCurOccupantSlotIndex(__instance);
            IntVec3 cell;
            if (slotIndex < 0 || !QuantumStartup.TryGetCareCell(bed, slotIndex, out cell)) return true;

            __result = cell;
            return false;
        }
    }

    // Prisoner food deliveries use SpotToChewStandingNear to choose the drop-off cell.
    // Use the same per-occupant cell mapping so stacked prisoners do not share a delivery target.
    [HarmonyPatch(typeof(RCellFinder), nameof(RCellFinder.SpotToChewStandingNear))]
    public static class QuantumPrisonerFoodDeliveryCell
    {
        public static bool Prefix(Pawn pawn, Thing ingestible, ref IntVec3 __result)
        {
            if (pawn == null || !pawn.Spawned || ingestible == null || !ingestible.def.IsIngestible)
                return true;

            Building_Bed bed = pawn.CurrentBed();
            if (!QuantumStartup.IsQuantum(bed)) return true;

            int slotIndex = bed.GetCurOccupantSlotIndex(pawn);
            IntVec3 cell;
            if (slotIndex < 0 || !QuantumStartup.TryGetCareCell(bed, slotIndex, out cell))
                return true;

            Map map = pawn.Map;
            if ((pawn.Position - cell).LengthHorizontalSquared > 225) return true;

            Room rootRoom = pawn.GetRoom(RegionType.Set_Passable);
            if (pawn.HostFaction != null && cell.GetRoom(map) != rootRoom)
                return true;

            // Mirror vanilla's drop-cell validation. An occupied cell or another pawn's
            // destination reservation must not become a repeated delivery target.
            if (!map.pawnDestinationReservationManager.CanReserve(cell, pawn, false) ||
                GenPlace.HaulPlaceBlockerIn(null, cell, map, false) != null)
                return true;

            if (!cell.Standable(map) || cell.ContainsStaticFire(map) || cell.ContainsTrap(map) ||
                cell.GetDangerFor(pawn, map) != Danger.None)
                return true;

            Region region = cell.GetRegion(map, RegionType.Set_Passable);
            if (region == null || region.type == RegionType.Portal) return true;

            IntVec3 ingestionSpot;
            if (!Toils_Ingest.TryFindAdjacentIngestionPlaceSpot(cell, ingestible.def, pawn, out ingestionSpot))
                return true;

            __result = cell;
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

    // Bed assignment uses the bed-specific component. Patch its getters directly as well:
    // the owner dialog closes immediately when MaxAssignedPawnsCount still reports 1.
    [HarmonyPatch(typeof(CompAssignableToPawn_Bed), "get_MaxAssignedPawnsCount")]
    public static class QuantumBedOwners
    {
        public static void Postfix(CompAssignableToPawn __instance, ref int __result)
        {
            if (QuantumStartup.IsQuantum(__instance.parent as Building_Bed))
                __result = QuantumStartup.Slots;
        }
    }

    [HarmonyPatch(typeof(CompAssignableToPawn_Bed), "get_TotalSlots")]
    public static class QuantumBedTotalSlots
    {
        public static void Postfix(CompAssignableToPawn __instance, ref int __result)
        {
            if (QuantumStartup.IsQuantum(__instance.parent as Building_Bed))
                __result = QuantumStartup.Slots;
        }
    }

    [HarmonyPatch(typeof(CompAssignableToPawn_Bed), "get_HasFreeSlot")]
    public static class QuantumBedFreeSlots
    {
        public static void Postfix(CompAssignableToPawn __instance, ref bool __result)
        {
            if (QuantumStartup.IsQuantum(__instance.parent as Building_Bed))
                __result = __instance.AssignedPawnsForReading.Count < QuantumStartup.Slots;
        }
    }

    // Vanilla's bed-shortage alert treats every bed with more than one sleeping slot
    // as one double bed. Count each Quantum Bed virtual slot as an independent
    // colonist sleeping place instead, while preserving vanilla double-bed rules.
    [HarmonyPatch(typeof(Alert_NeedColonistBeds), "NeedColonistBeds")]
    public static class QuantumColonistBedAlert
    {
        public static bool Prefix(Map map, ref bool __result)
        {
            if (map == null || !map.IsPlayerHome)
            {
                __result = false;
                return false;
            }

            int singleBedCapacity = 0;
            int doubleBedCount = 0;
            List<Building> buildings = map.listerBuildings.allBuildingsColonist;
            for (int i = 0; i < buildings.Count; i++)
            {
                Building_Bed bed = buildings[i] as Building_Bed;
                if (bed == null || bed.ForPrisoners || bed.Medical ||
                    !bed.def.building.bed_humanlike)
                    continue;

                if (QuantumStartup.IsQuantum(bed))
                    singleBedCapacity += QuantumStartup.Slots;
                else if (bed.SleepingSlotsCount == 1)
                    singleBedCapacity++;
                else
                    doubleBedCount++;
            }

            int singleColonistCount = 0;
            int partneredColonistCount = 0;
            foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
            {
                Pawn partner = LovePartnerRelationUtility.ExistingMostLikedLovePartner(pawn, false);
                if (partner == null || !partner.Spawned || partner.Map != pawn.Map ||
                    partner.Faction != Faction.OfPlayer || partner.HostFaction != null)
                    singleColonistCount++;
                else
                    partneredColonistCount++;
            }

            // Couples may share ordinary vanilla double beds. A Quantum Bed instead
            // contributes one independent virtual place per occupant, including couples.
            for (int i = 0; i < partneredColonistCount / 2; i++)
            {
                if (doubleBedCount > 0)
                    doubleBedCount--;
                else
                    singleBedCapacity -= 2;
            }

            for (int i = 0; i < singleColonistCount; i++)
            {
                if (doubleBedCount > 0)
                    doubleBedCount--;
                else
                    singleBedCapacity--;
            }

            __result = singleBedCapacity < 0 || doubleBedCount < 0;
            return false;
        }
    }

}
