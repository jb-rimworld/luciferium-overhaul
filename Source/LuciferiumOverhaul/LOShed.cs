using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace LuciferiumOverhaul
{
    // 2.2: an inferior prosthetic (LOApi.IsInferiorProsthetic) comes off while the pawn rests in bed, drops as an item and the natural limb
    // regrows through the ordinary regrowth path. One part per heal event, only when nothing else is regrowing and nothing else may.
    public static class LOShed
    {
        // Why this pawn may not shed anything right now (null = it may). Cheap checks first; English: tests and the diagnosis read it.
        public static string BlockReason(Pawn pawn, LOHealState st, LOCfg s)
        {
            if (s == null || !s.regrowShedInferior) return "setting off";
            if (pawn?.health?.hediffSet == null || pawn.Dead || pawn.Destroyed) return "no pawn";
            if (pawn.Faction != Faction.OfPlayer || pawn.IsPrisoner || pawn.IsQuestLodger()) return "not a colonist or slave of the player";
            if (!LOAreas.IsOn(LOArea.Regrowth)) return "regrowth area off";
            if (st != null && st.regrowBlocked) return "regrowth blocked by the watchdog";
            if (LOHealEngine.RegrowSourceFor(pawn) == null) return "no regrowth source";
            if (LORaceModes.ModeFor(pawn) != LORaceMode.Full) return "race does not use the full engine";
            if (!pawn.RaceProps.Humanlike || pawn.IsMutant) return "not an ordinary humanlike";
            if (pawn.Downed) return "downed";
            if (pawn.Drafted) return "drafted";
            if (!pawn.Spawned || pawn.MapHeld == null) return "not spawned";
            if (!pawn.InBed()) return "not in bed";
            if (IsSurgeryPatient(pawn)) return "a surgery is in progress on the pawn";
            if (!LOHealEngine.FoodOk(pawn, s)) return "food below the regrowth floor";
            if (pawn.health.summaryHealth != null && pawn.health.summaryHealth.SummaryHealthPercent < 0.5f) return "too hurt";
            var list = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < list.Count; i++) if (LOApi.IsRegrowing(list[i])) return "a part is regrowing";
            if (LOApi.FindRegrowablePart(pawn, s) != null) return "another missing part may regrow first";
            if (LOApi.IsTranshumanist(pawn)) return "transhumanist";
            if (s.respectIdeology && LOApi.IdeoApprovesBodyMod(pawn)) return "ideoligion approves of body modification";
            return null;
        }

        // A doctor's current job is a medical bill on this pawn.
        public static bool IsSurgeryPatient(Pawn pawn)
        {
            var map = pawn.MapHeld;
            if (map == null) return false;
            var all = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count; i++)
            {
                var job = all[i]?.CurJob;
                if (job != null && job.bill is Bill_Medical && (job.targetA.Thing == pawn || job.targetB.Thing == pawn)) return true;
            }
            return false;
        }

        // A queued (or suspended) surgery bill whose target part is the part, one below it or one above it.
        public static bool HasSurgeryBillOn(Pawn pawn, BodyPartRecord part)
        {
            var bills = pawn.health?.surgeryBills?.Bills;
            if (bills == null || part == null) return false;
            for (int i = 0; i < bills.Count; i++)
            {
                var bp = (bills[i] as Bill_Medical)?.Part;
                if (bp == null) continue;
                if (bp == part || part.GetPartAndAllChildParts().Contains(bp) || bp.GetPartAndAllChildParts().Contains(part)) return true;
            }
            return false;
        }

        // The prosthetic to take off: the worst one first, then the larger part. Null when none qualifies (why = the first reason).
        public static Hediff PickCandidate(Pawn pawn, LOCfg s, out string why)
        {
            why = "no artificial part";
            var found = new List<Hediff>();
            var hs = pawn.health.hediffSet;
            for (int i = 0; i < hs.hediffs.Count; i++)
            {
                var h = hs.hediffs[i];
                if (h?.def?.addedPartProps == null) continue;
                if (!LOApi.IsInferiorProsthetic(h, out string w)) { why = h.def.defName + ": " + w; continue; }
                if (!RegrowsAfter(pawn, h.Part, s, out w)) { why = h.def.defName + ": " + w; continue; }
                if (HasSurgeryBillOn(pawn, h.Part)) { why = h.def.defName + ": a surgery is queued on the part"; continue; }
                found.Add(h);
            }
            foreach (var h in found.OrderBy(x => x.def.addedPartProps.partEfficiency).ThenByDescending(x => x.Part.coverageAbsWithChildren))
            {
                if (SurvivesWithout(pawn, h.Part, out string w)) { why = null; return h; }
                why = h.def.defName + ": " + w;
            }
            return null;
        }

        // The natural part must be allowed to grow back under the ordinary rules, or the pawn would just lose its prosthetic.
        private static bool RegrowsAfter(Pawn pawn, BodyPartRecord part, LOCfg s, out string why)
        {
            why = null;
            if (s.respectIdeology && part.def.tags != null && part.def.tags.Contains(BodyPartTagDefOf.SightSource) && LOApi.IdeoApprovesBlindness(pawn))
            { why = "the ideoligion approves of blindness"; return false; }
            return true;
        }

        // With the part gone the pawn must neither die nor be downed (a downed pawn never starts regrowing, so it would stay without it).
        private static bool SurvivesWithout(Pawn pawn, BodyPartRecord part, out string why)
        {
            why = null;
            var hs = pawn.health.hediffSet;
            var probe = (Hediff_MissingPart)HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, pawn, part);
            probe.IsFresh = false;
            hs.hediffs.Add(probe);
            hs.DirtyCache();
            pawn.health.capacities.Notify_CapacityLevelsDirty();
            try
            {
                if (pawn.health.ShouldBeDead()) { why = "the pawn would die without it"; return false; }
                if (pawn.health.ShouldBeDowned()) { why = "the pawn would be downed without it"; return false; }
                return true;
            }
            finally
            {
                hs.hediffs.Remove(probe);
                hs.DirtyCache();
                pawn.health.capacities.Notify_CapacityLevelsDirty();
            }
        }

        // One heal event's shedding. True when a part came off (the caller then lets the regrowth start in the same event).
        public static bool TryShed(Pawn pawn, LOHealState st, LOCfg s, string cause)
        {
            if (s == null || st == null || !s.regrowShedInferior || pawn?.health?.hediffSet == null) return false;
            var list = pawn.health.hediffSet.hediffs;
            bool any = false;
            for (int i = 0; i < list.Count && !any; i++) any = list[i]?.def?.addedPartProps != null;
            if (!any) return false;
            if (BlockReason(pawn, st, s) != null) return false;
            var h = PickCandidate(pawn, s, out _);
            return h != null && Shed(pawn, st, h, cause);
        }

        // Takes back exactly the units this shed put down. Fresh item on the floor: destroy it. Merged into a stack that was already
        // there (placed is another thing): split our units off and destroy only those, the old stack stays.
        internal static void Rollback(Thing item, Thing placed, int created)
        {
            if (placed == null) return;
            if (placed == item) { if (!placed.Destroyed) placed.Destroy(); return; }
            int n = Math.Min(created, placed.stackCount);
            if (n <= 0) return;
            if (placed.stackCount > n) placed.SplitOff(n).Destroy();
            else placed.Destroy();
        }

        private static bool Shed(Pawn pawn, LOHealState st, Hediff h, string cause)
        {
            var itemDef = h.def.spawnThingOnRemoved;
            var part = h.Part;
            string hediffLabel = h.def.label ?? h.def.defName;
            // The item first: nothing comes off unless it lands on the floor.
            var item = ThingMaker.MakeThing(itemDef, itemDef.MadeFromStuff ? GenStuff.DefaultStuffFor(itemDef) : null);
            int created = item.stackCount;
            if (!GenPlace.TryPlaceThing(item, pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near, out Thing placed) || placed == null)
            {
                if (!item.Destroyed) item.Destroy();
                return false;
            }
            try
            {
                // A missing part, not fresh (no bleeding, no pain) and not "surgical" (that would keep it missing for good). Adding it
                // wipes the added part and everything below it (RestorePart); the explicit remove is for a mod that keeps hediffs on restoration.
                var missing = (Hediff_MissingPart)HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, pawn, part);
                missing.lastInjury = null;
                missing.IsFresh = false;
                pawn.health.AddHediff(missing, part);
                if (pawn.health.hediffSet.hediffs.Contains(h)) pawn.health.RemoveHediff(h);
            }
            catch
            {
                Rollback(item, placed, created);
                throw;
            }
            // our own removal is not another mod taking the limb away again (the regrowth loop guard)
            st.lastRegrowPartIndex = -1;
            st.regrowRepeats = 0;
            if (PawnUtility.ShouldSendNotificationAbout(pawn))
                Messages.Message("LO_MsgShed".Translate(pawn.Named("PAWN"), hediffLabel.Named("HEDIFF"), placed.LabelNoCount.Named("ITEM"),
                    part.Label.Named("PART"), (cause ?? "").Named("CAUSE")), new LookTargets(new Thing[] { placed, pawn }), MessageTypeDefOf.NeutralEvent);
            return true;
        }
    }
}
