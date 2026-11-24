using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace LuciferiumOverhaul
{
    // "Prepare for removal" steps of the sections (JB Framework: section page and Diagnosis page, while a game runs). Each step takes
    // out of the running save what would name this mod's classes or defs when the save is loaded without the mod, and writes one
    // report line per action. Afterwards the player saves and removes the mod; the load is then free of red errors from us.
    // Every step is safe to run twice and never throws (the framework fences it as well).
    public static class LORemoval
    {
        // Every pawn the save holds: maps, caravans, world pawns, the dead, passengers.
        private static IEnumerable<Pawn> AllPawns()
        {
            var seen = new HashSet<Pawn>();
            foreach (var p in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
                if (p != null && seen.Add(p)) yield return p;
        }

        // ------------------------------------------------------------------------------------------------ regrowth
        // A limb still regrowing is finished (that is what a load without the mod would do anyway, minus the error).
        public static void Regrowth(List<string> report)
        {
            int n = 0;
            foreach (var p in AllPawns())
            {
                var hs = p.health?.hediffSet;
                if (hs == null) continue;
                foreach (var h in hs.hediffs.Where(x => x is Hediff_LORegrowing).ToList())
                {
                    h.Severity = 0f;   // finished: no missing part comes back, no message for a dead pawn
                    p.health.RemoveHediff(h);
                    n++;
                }
            }
            report.Add("LO_RemovalRegrowing".Translate(n));
        }

        // ------------------------------------------------------------------------------------------------ genes
        public static void Genes(List<string> report)
        {
            if (!ModsConfig.BiotechActive) return;
            LOGenes.Resolve();
            var ours = new HashSet<GeneDef>(new[] { LOGenes.Dependency, LOGenes.Impervious, LOGenes.Host, LOGenes.Regen, LOGenes.Stable }.Where(g => g != null));
            var hediffs = new HashSet<HediffDef>(new[] { LOGenes.HostHediff, LOGenes.ScarlessHediff }.Where(d => d != null));
            int genes = 0, carriers = 0, xenos = 0, hed = 0;
            foreach (var p in AllPawns())
            {
                if (p.genes != null)
                {
                    var mine = p.genes.GenesListForReading.Where(g => ours.Contains(g.def)).ToList();
                    // regeneration first (it needs the host), the dependency last (its removal also removes its hediff)
                    foreach (var g in mine.OrderBy(g => g.def == LOGenes.Regen ? 0 : g.def == LOGenes.Dependency ? 2 : 1))
                        p.genes.RemoveGene(g);
                    if (mine.Count > 0) { genes += mine.Count; carriers++; }
                    if (LOGenes.Luciferian != null && p.genes.Xenotype == LOGenes.Luciferian)
                    {
                        // keep the name the player knows, as a custom xenotype on the baseliner base
                        string name = LOGenes.Luciferian.LabelCap;
                        p.genes.SetXenotypeDirect(XenotypeDefOf.Baseliner);
                        p.genes.xenotypeName = name;
                        xenos++;
                    }
                }
                var hs = p.health?.hediffSet;
                if (hs == null) continue;
                foreach (var h in hs.hediffs.Where(x => hediffs.Contains(x.def)).ToList()) { p.health.RemoveHediff(h); hed++; }
            }
            report.Add("LO_RemovalGenes".Translate(genes, carriers));
            if (xenos > 0) report.Add("LO_RemovalXenotype".Translate(xenos));
            if (hed > 0) report.Add("LO_RemovalMechanites".Translate(hed));

            // Genepacks and xenogerms: on maps (also in gene banks and inventories), in caravans and in settlement and ship stock.
            int packs = 0, emptied = 0;
            foreach (var holder in GeneSetHolders())
            {
                var set = holder.GeneSet;
                if (set?.GenesListForReading == null) continue;
                int removed = set.GenesListForReading.RemoveAll(ours.Contains);
                if (removed == 0) continue;
                packs++;
                if (set.GenesListForReading.Count == 0)
                {
                    if (!holder.Destroyed) holder.Destroy();
                    emptied++;
                }
                else set.GenerateName();
            }
            if (packs > 0) report.Add("LO_RemovalGenepacks".Translate(packs, emptied));

            // Xenotypes the player made in this game and the factions' custom xenotypes.
            int customs = 0;
            try
            {
                var db = Current.Game?.customXenotypeDatabase;
                if (db?.customXenotypes != null)
                    foreach (var cx in db.customXenotypes)
                        if (cx?.genes != null && cx.genes.RemoveAll(ours.Contains) > 0) customs++;
            }
            catch (System.Exception e) { LOMod.K?.Log.Warn("Removal", "Custom xenotypes not checked: " + e.Message); }
            if (customs > 0) report.Add("LO_RemovalCustomXeno".Translate(customs));
        }

        private static IEnumerable<GeneSetHolderBase> GeneSetHolders()
        {
            var things = new List<Thing>();
            var seen = new HashSet<Thing>();
            try
            {
                foreach (var map in Find.Maps)
                {
                    ThingOwnerUtility.GetAllThingsRecursively(map, things, true);
                    foreach (var ship in map.passingShipManager?.passingShips ?? new List<PassingShip>())
                        if (ship is TradeShip ts) things.AddRange(ts.Goods);
                }
                ThingOwnerUtility.GetAllThingsRecursively(Find.World, things, true);
                foreach (var st in Find.WorldObjects.Settlements)
                {
                    var stock = st.trader?.StockListForReading;
                    if (stock != null) things.AddRange(stock);
                }
            }
            catch (System.Exception e) { LOMod.K?.Log.Warn("Removal", "Not every container could be searched for genepacks: " + e.Message); }
            foreach (var t in things)
                if (t is GeneSetHolderBase g && seen.Add(t)) yield return g;
        }

        // ------------------------------------------------------------------------------------------------ precepts
        public static void Ideology(List<string> report)
        {
            if (!ModsConfig.IdeologyActive || Find.IdeoManager == null) return;
            var names = new HashSet<string>(LOIdeology.PreceptNames);
            int precepts = 0, ideos = 0;
            foreach (var ideo in Find.IdeoManager.IdeosListForReading)
            {
                var mine = ideo.PreceptsListForReading.Where(x => x?.def != null && names.Contains(x.def.defName)).ToList();
                // replacing: true keeps vanilla from putting another precept of the same issue (ours) back in
                foreach (var pr in mine) ideo.RemovePrecept(pr, replacing: true);
                if (mine.Count > 0) { precepts += mine.Count; ideos++; }
            }
            int memories = 0;
            foreach (var p in AllPawns())
            {
                var mem = p.needs?.mood?.thoughts?.memories;
                if (mem == null) continue;
                foreach (var m in mem.Memories.Where(x => x?.def?.defName != null && x.def.defName.StartsWith(LOIdeology.ThoughtPrefix)).ToList())
                {
                    mem.RemoveMemory(m);
                    memories++;
                }
            }
            report.Add("LO_RemovalPrecepts".Translate(precepts, ideos));
            if (memories > 0) report.Add("LO_RemovalMemories".Translate(memories));
        }
    }
}
