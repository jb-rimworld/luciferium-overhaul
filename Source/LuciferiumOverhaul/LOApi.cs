using System;
using RimWorld;
using Verse;

namespace LuciferiumOverhaul
{
    // Shared helpers + a small public surface other mods can soft-reference by name if they want.
    public static class LOApi
    {
        private static HediffDef regrowingDef;
        private static readonly Type LhmRegrowType = GenTypes.GetTypeInAnyAssembly("LHM.Hediff_RegrowingBodyPart");

        public static bool Active => true; // present iff this assembly is loaded

        public static HediffDef RegrowingDef =>
            regrowingDef ?? (regrowingDef = DefDatabase<HediffDef>.GetNamedSilentFail("LO_RegrowingBodypart"));

        // A limb currently growing back (ours or LHM's) — never strip it.
        public static bool IsRegrowing(Hediff h)
        {
            if (h?.def == null) return false;
            if (h is Hediff_LORegrowing) return true;
            if (h.def.defName == "LO_RegrowingBodypart" || h.def.defName == "RegrowingBodypart") return true;
            return LhmRegrowType != null && LhmRegrowType.IsInstanceOfType(h);
        }

        public static BodyPartRecord FindBiggestMissingPart(Pawn pawn)
        {
            BodyPartRecord best = null;
            foreach (Hediff_MissingPart mp in pawn.health.hediffSet.GetMissingPartsCommonAncestors())
            {
                if (mp.Part == null) continue;
                if (pawn.health.hediffSet.PartOrAnyAncestorHasDirectlyAddedParts(mp.Part)) continue;
                if (best == null || mp.Part.coverageAbsWithChildren > best.coverageAbsWithChildren)
                    best = mp.Part;
            }
            return best;
        }
    }
}
