using System;
using System.Collections.Generic;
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

        // True when the pawn carries Luciferium mechanites: the drug's high or the mechanite host gene.
        public static bool HasMechanites(Pawn p)
        {
            var hs = p?.health?.hediffSet;
            if (hs == null) return false;
            if (LOHealEngine.LuciHigh != null && hs.HasHediff(LOHealEngine.LuciHigh)) return true;
            return LOGenes.HostHediff != null && hs.HasHediff(LOGenes.HostHediff);
        }

        // ---------------------------------------------------------------- Ideology guards (M3)
        private static IssueDef scarIssue;
        private static bool scarIssueLooked;

        private static bool IdeoHas(Pawn p, Func<Precept, bool> pred)
        {
            if (!ModsConfig.IdeologyActive) return false;
            var ideo = p?.Ideo;
            if (ideo == null) return false;
            var list = ideo.PreceptsListForReading;
            for (int i = 0; i < list.Count; i++) if (pred(list[i])) return true;
            return false;
        }

        public static bool IdeoApprovesBlindness(Pawn p) => IdeoHas(p, x => x.def.approvesOfBlindness);

        public static bool IdeoValuesScarification(Pawn p)
        {
            if (!scarIssueLooked) { scarIssue = DefDatabase<IssueDef>.GetNamedSilentFail("Scarification"); scarIssueLooked = true; }
            // only an ideoligion that asks for scars (requiredScars > 0); "scarification: horrible" wants them gone
            return scarIssue != null && IdeoHas(p, x => x.def.issue == scarIssue && x.def.requiredScars > 0);
        }

        // A ritual scar the pawn's ideoligion asked for: never healed while "respect Ideology" is on.
        public static bool IsRitualMark(Pawn p, Hediff h)
        {
            if (h?.def == null || h.def.defName != "Scarification") return false;
            return IdeoValuesScarification(p);
        }

        // Ideoligion approves of (or asks for) body modification: the issue BodyModification with any precept but the two that dislike it,
        // or the Transhumanist meme. Such pawns keep their prosthetics.
        public static bool IdeoApprovesBodyMod(Pawn p)
        {
            if (!ModsConfig.IdeologyActive) return false;
            var ideo = p?.Ideo;
            if (ideo == null) return false;
            if (ideo.memes != null)
                for (int i = 0; i < ideo.memes.Count; i++) if (ideo.memes[i]?.defName == "Transhumanist") return true;
            return IdeoHas(p, x => x.def.issue != null && x.def.issue.defName == "BodyModification"
                                   && x.def.defName != "BodyMod_Disapproved" && x.def.defName != "BodyMod_Abhorrent");
        }

        public static bool IsTranshumanist(Pawn p)
        {
            var t = DefDatabase<TraitDef>.GetNamedSilentFail("Transhumanist");
            return t != null && p?.story?.traits != null && p.story.traits.HasTrait(t);
        }

        // 2.2: is this installed artificial part WORSE than the natural part it replaces, with nothing else to it? True only when every
        // rule of LOProsthetics holds for the def (efficiency below 1, no bonus of any kind, an item to drop), the part is a limb or a
        // sense (never a vital organ) and the swap would wipe nothing else. Anything unknown or unusual is "not inferior" (why says
        // which rule). No side effects.
        public static bool IsInferiorProsthetic(Hediff h, out string why)
        {
            why = null;
            if (h?.def == null) { why = "no hediff"; return false; }
            if (h.GetType() != typeof(Hediff_AddedPart)) { why = "not a plain added part (" + h.GetType().Name + ")"; return false; }
            if (h.Part == null) { why = "no body part"; return false; }
            if (!LOProsthetics.IsInferiorDef(h.def, out why)) return false;
            if (!LOProsthetics.PartTagsOk(h.Part, out why)) return false;
            return LOProsthetics.NothingElseLost(h, out why);
        }

        // Why a missing part must stay missing (null = may regrow).
        public static string RegrowBlockReason(Pawn pawn, Hediff_MissingPart mp, LOCfg s)
        {
            if (mp?.Part == null) return "no part";
            if (pawn.health.hediffSet.PartOrAnyAncestorHasDirectlyAddedParts(mp.Part)) return "prosthetic";
            if (s.regrowSkipSurgical && mp.lastInjury == HediffDefOf.SurgicalCut) return "surgical";
            if (s.respectIdeology && mp.Part.def.tags != null && mp.Part.def.tags.Contains(BodyPartTagDefOf.SightSource) && IdeoApprovesBlindness(pawn))
                return "ideology";
            return null;
        }

        // The biggest missing part that may regrow under the current rules.
        public static BodyPartRecord FindRegrowablePart(Pawn pawn, LOCfg s)
        {
            BodyPartRecord best = null;
            foreach (Hediff_MissingPart mp in pawn.health.hediffSet.GetMissingPartsCommonAncestors())
            {
                if (s != null ? RegrowBlockReason(pawn, mp, s) != null : (mp.Part == null || pawn.health.hediffSet.PartOrAnyAncestorHasDirectlyAddedParts(mp.Part)))
                    continue;
                if (best == null || mp.Part.coverageAbsWithChildren > best.coverageAbsWithChildren)
                    best = mp.Part;
            }
            return best;
        }

        // Kept for external callers of the 1.x API (ignores the M3 rules).
        public static BodyPartRecord FindBiggestMissingPart(Pawn pawn) => FindRegrowablePart(pawn, null);
    }
}
