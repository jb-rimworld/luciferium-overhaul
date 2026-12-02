#if JB_TESTS
// lo.shed (2.2): inferior prosthetics come off and the limb regrows. Real pawns on the test map, lying in a real bed; the heal event is
// driven by hand (the engine path), regrowth is fast-forwarded through the regrowing hediff. Also: the classifier on the loaded defs and
// on synthetic defs, the preset values and the 2.2 profile migration.
using System;
using System.Collections.Generic;
using System.Linq;
using JBFramework;
using JBFramework.Testing;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace LuciferiumOverhaul.Tests
{
    internal sealed class ShedSuite : LOSuite
    {
        public override string Name => "lo.shed";
        public override int MaxTicks => 30000;

        private sealed class TestExt : DefModExtension { }
        private sealed class Pat { public Pawn P; public Building_Bed Bed; public HediffComp_LOHeal C; public Hediff High; }

        private readonly List<Pat> made = new List<Pat>();

        // a bed (two free cells), a colonist on it, optionally lying down (job + posture), optionally on luciferium
        private IEnumerable<int> Patient(TestContext t, Pat pat, bool lie = true, bool high = true, bool noIdeo = true)
        {
            var map = t.Map;
            IntVec3 cell = IntVec3.Invalid;
            foreach (var c in GenRadial.RadialCellsAround(t.Center, 25, true))
            {
                var c2 = c + new IntVec3(0, 0, 1);
                if (c.InBounds(map) && c2.InBounds(map) && c.Standable(map) && c2.Standable(map) && c.GetFirstBuilding(map) == null && c2.GetFirstBuilding(map) == null
                    && !c.Fogged(map) && c.GetFirstItem(map) == null && c2.GetFirstItem(map) == null) { cell = c; break; }
            }
            var bed = (Building_Bed)ThingMaker.MakeThing(ThingDefOf.Bed, GenStuff.DefaultStuffFor(ThingDefOf.Bed));
            bed.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(bed, cell, map, Rot4.North);
            var p = NewPawn(noIdeo);
            // generated pawns roll traits: a random transhumanist would keep its prosthetics and fail the cases for the wrong reason
            foreach (var tr in p.story.traits.allTraits.Where(x => x.def.defName == "Transhumanist").ToList()) p.story.traits.RemoveTrait(tr);
            p.needs.food.CurLevelPercentage = 0.9f;
            GenSpawn.Spawn(p, lie ? bed.GetSleepingSlotPos(0) : bed.Position + new IntVec3(2, 0, 0), map);
            pat.P = p; pat.Bed = bed;
            if (high) { pat.High = GiveHigh(p); pat.C = HealComp(pat.High); }
            made.Add(pat);
            if (lie)
            {
                p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobCondition.InterruptForced);
                for (int i = 0; i < 60 && !p.InBed(); i++) yield return 5;
            }
            else yield return 1;
        }

        private void Clean(Pat pat)
        {
            try
            {
                var map = pat.P.MapHeld ?? pat.Bed?.Map;
                if (map != null && pat.Bed != null && pat.Bed.Spawned)
                    foreach (var th in GenRadial.RadialDistinctThingsAround(pat.Bed.Position, map, 8f, true).ToList())
                        if (th.def.category == ThingCategory.Item && th.Spawned) th.Destroy();
                if (!pat.P.Destroyed) pat.P.Destroy();
                if (pat.Bed != null && !pat.Bed.Destroyed) pat.Bed.Destroy();
            }
            catch (Exception e) { Log.Warning("lo.shed cleanup: " + e.Message); }
        }

        private static HediffDef D(string n) => DefDatabase<HediffDef>.GetNamedSilentFail(n);
        private static List<BodyPartRecord> Parts(Pawn p, string def) => p.RaceProps.body.AllParts.Where(x => x.def.defName == def).ToList();

        // Installs an artificial part (the added part replaces the natural one; vanilla's surgery restores the part first).
        private static Hediff Install(Pawn p, string hediff, BodyPartRecord part, bool missingFirst = true)
        {
            var def = D(hediff);
            if (def == null) return null;
            var h = HediffMaker.MakeHediff(def, p, part);
            p.health.AddHediff(h, part);
            return p.health.hediffSet.hediffs.FirstOrDefault(x => x.def == def && x.Part == part);
        }

        private static int ItemsNear(Pat pat, ThingDef def)
        {
            var map = pat.P.MapHeld;
            return map == null ? 0 : GenRadial.RadialDistinctThingsAround(pat.Bed.Position, map, 6f, true).Where(x => x.def == def && x.Spawned).Sum(x => x.stackCount);
        }

        private static IEnumerable<Hediff_LORegrowing> Regrowing(Pawn p) => p.health.hediffSet.hediffs.OfType<Hediff_LORegrowing>();
        private static int Added(Pawn p) => p.health.hediffSet.hediffs.Count(h => h is Hediff_AddedPart);

        // Messages of the archive (the live message list is taken over by Dispatch when the framework brings it).
        private static List<string> MsgTexts()
        {
            var res = new List<string>();
            if (Find.Archive == null) return res;
            foreach (var a in Find.Archive.ArchivablesListForReading)
                if (a is Message m) res.Add(m.text);
            return res;
        }

        private static bool MsgNeutral(string contains)
        {
            if (Find.Archive == null) return true;
            foreach (var a in Find.Archive.ArchivablesListForReading)
                if (a is Message m && (m.text ?? "").Contains(contains)) return m.def == MessageTypeDefOf.NeutralEvent;
            return true;   // list not readable
        }

        private static int MsgCount(string contains) => MsgTexts().Count(x => (x ?? "").Contains(contains));

        // Regrowth fast-forward: the regrowing hediff of a part until it asks to be removed.
        private void Finish(TestContext t, Pawn p, BodyPartRecord part, string what)
        {
            Set("regrowPercentPerDay", 5f); Set("regrowNutritionPerPercent", 0f);
            var rg = Regrowing(p).FirstOrDefault(x => x.Part == part);
            t.Check(rg != null, what + ": a regrowing hediff sits on the part");
            if (rg == null) return;
            for (int i = 0; i < 30 && !rg.ShouldRemove; i++) { p.needs.food.CurLevelPercentage = 0.9f; rg.TickInterval(10000); }
            t.Check(rg.ShouldRemove && Near(rg.GrownFraction, 1f, 0.001f), what + ": the limb is whole after the fast-forward (" + rg.GrownFraction.ToStringPercent() + ")");
            p.health.RemoveHediff(rg);
            t.Check(!p.health.hediffSet.PartIsMissing(part) && !p.health.hediffSet.PartOrAnyAncestorHasDirectlyAddedParts(part) && !Has(p, rg),
                what + ": natural part present, nothing artificial left on it");
        }

        public override IEnumerable<int> Run(TestContext t)
        {
            Save();
            var presetsBefore = K.MatchingPreset()?.Id;
            Precept restoreAdded = null; Ideo ideoTouched = null; var removedDefs = new List<PreceptDef>();
            try
            {
                Better();
                foreach (var w in t.Frames(3)) yield return w;
                t.Check(S.regrowShedInferior, "Better preset: shedding is on");
                // the colony's own ideoligion is random; only the ideoligion cases below look at it
                Set("respectIdeology", false);
                t.Note("rimworld " + VersionControl.CurrentVersionStringWithRev + ", test map " + t.Map);

                // ---- the classifier on the real defs
                LOProsthetics.ClearCache();
                var lines = new List<string>();
                foreach (var d in LOProsthetics.AllAddedPartDefs().OrderBy(x => x.addedPartProps.partEfficiency).ThenBy(x => x.defName))
                {
                    bool inferior = LOProsthetics.IsInferiorDef(d, out string why);
                    bool listed = LOProsthetics.WouldComeOff(d, out string why2);
                    lines.Add((listed ? "SHED " : "KEEP ") + d.defName + " eff=" + d.addedPartProps.partEfficiency.ToString("0.##") + " item=" + (d.spawnThingOnRemoved?.defName ?? "-") +
                              " pack=" + (d.modContentPack?.Name ?? "?") + " :: " + (listed ? "inferior, parts ok" : (inferior ? "inferior def, but " + why2 : why)));
                }
                foreach (var l in lines) t.Note("classify " + l);
                var inferiorDefs = LOProsthetics.AllAddedPartDefs().Where(d => LOProsthetics.IsInferiorDef(d, out _)).ToList();
                t.Check(inferiorDefs.Count > 0, "the loaded defs have inferior added parts (" + inferiorDefs.Count + ")");
                t.Check(inferiorDefs.All(d => d.addedPartProps.partEfficiency < 1f), "no inferior def has an efficiency of 1 or more");
                t.Check(inferiorDefs.All(d => !d.addedPartProps.betterThanNatural), "no inferior def is betterThanNatural");
                t.Check(inferiorDefs.All(d => d.spawnThingOnRemoved != null), "every inferior def has an item to drop");
                t.Check(inferiorDefs.All(d => d.stages.NullOrEmpty() || d.stages.All(st => st.capMods.NullOrEmpty() && st.statOffsets.NullOrEmpty() && st.statFactors.NullOrEmpty())), "no inferior def has a stage effect");
                var shedNames = LOProsthetics.AllAddedPartDefs().Where(d => LOProsthetics.WouldComeOff(d, out _)).Select(d => d.defName).ToList();
                t.Note("would come off with the loaded defs: " + string.Join(", ", shedNames));
                foreach (var n in new[] { "PegLeg", "WoodenHand", "WoodenFoot", "SimpleProstheticLeg", "SimpleProstheticArm" })
                    t.Check(shedNames.Contains(n), n + " is on the list");
                foreach (var n in new[] { "SimpleProstheticHeart", "Denture", "PowerClaw", "BionicArm", "BionicLeg", "BionicEye", "BionicHeart", "ArchotechArm", "ArchotechLeg", "ArchotechEye", "BionicSpine", "BionicTongue",
                                          "DetoxifierLung", "DetoxifierKidney", "DetoxifierStomach", "DrillArm", "FieldHand", "HandTalon", "ElbowBlade", "KneeSpike", "VenomFangs", "GastroAnalyzer", "AestheticNose",
                                          "FleshmassStomach", "FleshWhip", "Tentacle", "CorrosiveHeart", "AdrenalHeart", "MetalbloodHeart", "RevenantVertebrae", "BloodWarmer" })
                    if (D(n) != null) t.Check(!shedNames.Contains(n), n + " is NOT on the list");
                t.Check(LOProsthetics.ShedLines().Count == shedNames.Count, "the settings page list has the same entries (" + LOProsthetics.ShedLines().Count + ")");

                t.Check(ReferenceEquals(LOProsthetics.ShedLines(), LOProsthetics.ShedLines()), "the shed list is cached (same list instance)");
                {
                    var cached = LOProsthetics.ShedLines();
                    LOProsthetics.ClearCache();
                    var again = LOProsthetics.ShedLines();
                    t.Check(!ReferenceEquals(cached, again) && cached.SequenceEqual(again), "clearing the cache (defs reload) rebuilds an equal list");
                }
                {   // untagged parts never qualify
                    var body = BodyDefOf.Human;
                    foreach (var dn in new[] { "Waist", "Torso" })
                    {
                        var rec = body.AllParts.FirstOrDefault(x => x.def.defName == dn);
                        if (rec == null) { t.Note(dn + " not in the humanoid body"); continue; }
                        t.Check(!LOProsthetics.PartTagsOk(rec, out string tw), dn + " (tags " + (rec.def.tags?.Count ?? 0) + ") does not qualify (" + tw + ")");
                    }
                    var legRec = body.AllParts.First(x => x.def.defName == "Leg");
                    t.Check(LOProsthetics.PartTagsOk(legRec, out string lw), "the leg still qualifies (" + lw + ")");
                }

                // ---- the classifier on synthetic defs: each rule on its own
                HediffDef Synth() => new HediffDef { defName = "LO_SynthPeg", label = "synthetic peg", hediffClass = typeof(Hediff_AddedPart), isBad = false, spawnThingOnRemoved = ThingDefOf.WoodLog,
                    addedPartProps = new AddedBodyPartProps { partEfficiency = 0.5f } };
                bool Inf(HediffDef d, out string why) => LOProsthetics.IsInferiorDef(d, out why);
                string w0;
                t.Check(Inf(Synth(), out w0), "synthetic simple part: inferior (" + w0 + ")");
                var s1 = Synth(); s1.addedPartProps.partEfficiency = 1f; t.Check(!Inf(s1, out w0), "efficiency 1: kept (" + w0 + ")");
                s1 = Synth(); s1.addedPartProps.partEfficiency = 1.2f; t.Check(!Inf(s1, out w0), "efficiency 1.2: kept (" + w0 + ")");
                s1 = Synth(); s1.addedPartProps.betterThanNatural = true; t.Check(!Inf(s1, out w0), "betterThanNatural: kept (" + w0 + ")");
                s1 = Synth(); s1.addedPartProps.isGoodWeapon = true; t.Check(!Inf(s1, out w0), "good weapon: kept (" + w0 + ")");
                s1 = Synth(); s1.spawnThingOnRemoved = null; t.Check(!Inf(s1, out w0), "no item to drop: kept (" + w0 + ")");
                s1 = Synth(); s1.isBad = true; t.Check(!Inf(s1, out w0), "isBad: kept (" + w0 + ")");
                s1 = Synth(); s1.organicAddedBodypart = true; t.Check(!Inf(s1, out w0), "organic: kept (" + w0 + ")");
                s1 = Synth(); s1.hediffClass = typeof(Hediff_Implant); t.Check(!Inf(s1, out w0), "implant class: kept (" + w0 + ")");
                s1 = Synth(); s1.addedPartProps = null; t.Check(!Inf(s1, out w0), "no addedPartProps: kept (" + w0 + ")");
                s1 = Synth(); s1.stages = new List<HediffStage> { new HediffStage { label = "just a name", minSeverity = 0.1f } }; t.Check(Inf(s1, out w0), "a stage with only a name: still inferior (" + w0 + ")");
                s1 = Synth(); s1.stages = new List<HediffStage> { new HediffStage { capMods = new List<PawnCapacityModifier> { new PawnCapacityModifier { capacity = PawnCapacityDefOf.Moving, offset = -0.1f } } } };
                t.Check(!Inf(s1, out w0), "any capMod, even a malus: kept (" + w0 + ")");
                s1 = Synth(); s1.stages = new List<HediffStage> { new HediffStage { statOffsets = new List<StatModifier> { new StatModifier { stat = StatDefOf.MoveSpeed, value = 1f } } } }; t.Check(!Inf(s1, out w0), "stat offset: kept (" + w0 + ")");
                s1 = Synth(); s1.stages = new List<HediffStage> { new HediffStage { statFactors = new List<StatModifier> { new StatModifier { stat = StatDefOf.MoveSpeed, value = 1.1f } } } }; t.Check(!Inf(s1, out w0), "stat factor: kept (" + w0 + ")");
                s1 = Synth(); s1.stages = new List<HediffStage> { new HediffStage { painFactor = 0.5f } }; t.Check(!Inf(s1, out w0), "pain factor: kept (" + w0 + ")");
                s1 = Synth(); s1.stages = new List<HediffStage> { new HediffStage { hungerRateFactor = 0.9f } }; t.Check(!Inf(s1, out w0), "hunger factor: kept (" + w0 + ")");
                s1 = Synth(); s1.stages = new List<HediffStage> { new HediffStage { restFallFactor = 0.9f } }; t.Check(!Inf(s1, out w0), "rest factor: kept (" + w0 + ")");
                s1 = Synth(); s1.stages = new List<HediffStage> { new HediffStage { partEfficiencyOffset = 0.1f } }; t.Check(!Inf(s1, out w0), "efficiency offset: kept (" + w0 + ")");
                s1 = Synth(); s1.stages = new List<HediffStage> { new HediffStage { naturalHealingFactor = 2f } }; t.Check(!Inf(s1, out w0), "natural healing factor: kept (" + w0 + ")");
                s1 = Synth(); s1.stages = new List<HediffStage> { new HediffStage { hediffGivers = new List<HediffGiver> { new HediffGiver_Random() } } }; t.Check(!Inf(s1, out w0), "stage hediff giver: kept (" + w0 + ")");
                s1 = Synth(); s1.hediffGivers = new List<HediffGiver> { new HediffGiver_Random() }; t.Check(!Inf(s1, out w0), "hediff giver: kept (" + w0 + ")");
                var anyAbility = DefDatabase<AbilityDef>.AllDefsListForReading.FirstOrDefault();
                if (anyAbility != null) { s1 = Synth(); s1.abilities = new List<AbilityDef> { anyAbility }; t.Check(!Inf(s1, out w0), "ability: kept (" + w0 + ")"); }
                s1 = Synth(); s1.modExtensions = new List<DefModExtension> { new TestExt() }; t.Check(!Inf(s1, out w0), "mod extension: kept (" + w0 + ")");
                s1 = Synth(); s1.comps = new List<HediffCompProperties> { new HediffCompProperties_Disappears() }; t.Check(!Inf(s1, out w0), "unknown comp: kept (" + w0 + ")");
                s1 = Synth(); s1.chronic = true; t.Check(!Inf(s1, out w0), "chronic: kept (" + w0 + ")");
                s1 = Synth(); s1.preventsPregnancy = true; t.Check(!Inf(s1, out w0), "unusual def field: kept (" + w0 + ")");
                s1 = Synth(); s1.tendable = true; t.Check(!Inf(s1, out w0), "tendable: kept (" + w0 + ")");
                HediffDef Fist(float power, params ToolCapacityDef[] caps)
                {
                    var d = Synth();
                    d.comps = new List<HediffCompProperties> { new HediffCompProperties_VerbGiver { tools = new List<Tool> { new Tool { label = "fist", capacities = caps.ToList(), power = power, cooldownTime = 2f } } } };
                    return d;
                }
                var blunt = DefDatabase<ToolCapacityDef>.GetNamed("Blunt"); var cut = DefDatabase<ToolCapacityDef>.GetNamed("Cut");
                t.Check(Inf(Fist(8.2f, blunt), out w0), "a fist as strong as the natural one: inferior (" + w0 + ")");
                t.Check(!Inf(Fist(20f, blunt), out w0), "a stronger fist: kept (" + w0 + ")");
                t.Check(!Inf(Fist(8.2f, cut), out w0), "a blade: kept (" + w0 + ")");
                t.Check(!Inf(Fist(8.2f, blunt, cut), out w0), "fist plus blade: kept (" + w0 + ")");

                // ---- presets and the 2.2 migration of old profiles
                foreach (var (id, v) in new (string, LOPresets.Values)[] { ("vanilla", LOPresets.Vanilla), ("better", LOPresets.Better), ("crazy", LOPresets.Crazy), ("cheat", LOPresets.Cheat) })
                {
                    LOPresets.Apply(K.Current, v);
                    foreach (var w in t.Frames(2)) yield return w;
                    t.Check(S.regrowShedInferior == (id != "vanilla"), id + " preset: shedding " + (S.regrowShedInferior ? "on" : "off"));
                    t.Check(MatchingPreset() == id, id + " preset: still recognised as " + id + " (" + MatchingPreset() + ")");
                    K.Current.Reset(LOMigration.ShedKey); K.Current.SetText(LOMigration.Marker22, null);
                    foreach (var w in t.Frames(2)) yield return w;
                    if (id == "vanilla") t.Check(S.regrowShedInferior, "without the migration an old Vanilla profile reads the Better default (the bug this fixes)");
                    string got = LOMigration.Run22(K.Current);
                    foreach (var w in t.Frames(2)) yield return w;
                    t.Check(got == id && S.regrowShedInferior == (id != "vanilla"), id + ": migration follows the matching preset (" + got + ", shed " + S.regrowShedInferior + ")");
                    t.Check(K.Current.GetText(LOMigration.Marker22) == "1" && LOMigration.Run22(K.Current) == null, id + ": marker set, runs once");
                }
                LOPresets.Apply(K.Current, LOPresets.Vanilla);
                Set("painFactor", 0.5f);
                K.Current.Reset(LOMigration.ShedKey); K.Current.SetText(LOMigration.Marker22, null);
                t.Check(LOMigration.Run22(K.Current) == "vanilla" && !S.regrowShedInferior, "a customised old Vanilla profile stays vanilla");
                Better();
                foreach (var w in t.Frames(3)) yield return w;

                // ---- every defined shed case through the real heal-event path
                var shedCases = new[] { ("PegLeg", "Leg"), ("WoodenHand", "Hand"), ("WoodenFoot", "Foot"), ("SimpleProstheticLeg", "Leg"), ("SimpleProstheticArm", "Shoulder"), ("CochlearImplant", "Ear") };
                    foreach (var (hn, pn) in shedCases)
                {
                    if (D(hn) == null) { t.Note(hn + " not loaded"); continue; }
                    var pat = new Pat();
                    foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var part = Parts(p, pn)[0];
                    t.Check(p.InBed(), hn + ": the patient lies in the bed");
                    var h = Install(p, hn, part);
                    string iw = null;
                    t.Check(h != null && LOApi.IsInferiorProsthetic(h, out iw), hn + ": classified inferior (" + iw + ")");
                    var itemDef = h.def.spawnThingOnRemoved;
                    int itemsBefore = ItemsNear(pat, itemDef);
                    string label = h.def.label;
                    int msgBefore = MsgCount(label);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    t.Check(LOShed.BlockReason(p, pat.C.state, S) == null, hn + ": no guard blocks it (" + LOShed.BlockReason(p, pat.C.state, S) + ")");
                    bool shed = LOShed.TryShed(p, pat.C.state, S, "luciferium");
                    t.Check(shed, hn + ": TryShed took it off");
                    t.Check(!p.health.hediffSet.hediffs.Contains(h) && Added(p) == 0, hn + ": the added part is gone");
                    var mp = p.health.hediffSet.hediffs.OfType<Hediff_MissingPart>().FirstOrDefault(x => x.Part == part);
                    t.Check(mp != null && !mp.IsFresh && mp.lastInjury != HediffDefOf.SurgicalCut && Near(mp.BleedRate, 0f) && Near(mp.PainOffset, 0f),
                        hn + ": a missing part sits there, not fresh, not surgical, no bleeding, no pain");
                    t.Check(ItemsNear(pat, itemDef) == itemsBefore + 1, hn + ": exactly one " + itemDef.defName + " lies near the bed (" + (ItemsNear(pat, itemDef) - itemsBefore) + ")");
                    t.Check(MsgNeutral(label), hn + ": the message is a neutral one");
                    int msgs = MsgCount(label) - msgBefore;
                    if (msgs >= 0) t.Check(msgs == 1, hn + ": one message for the shed part (" + msgs + ")"); else t.Note("message list not readable: message count not checked");
                    t.Check(LOApi.FindRegrowablePart(p, S) == part, hn + ": the missing part may regrow under the ordinary rules");
                    Proc(p, pat.C);
                    t.Check(Regrowing(p).Any(x => x.Part == part) && !p.health.hediffSet.PartIsMissing(part), hn + ": the next heal event starts the regrowth");
                    Finish(t, p, part, hn);
                    Clean(pat);
                }

                // ---- the whole event in one go: a heal event on a peg leg sheds and regrows at once
                {
                    var pat = new Pat();
                    foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var part = Parts(p, "Leg")[0];
                    Install(p, "PegLeg", part);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    Proc(p, pat.C);
                    t.Check(Added(p) == 0 && Regrowing(p).Any(x => x.Part == part), "one heal event: the peg leg is off and the leg is already regrowing");
                    t.Check(ItemsNear(pat, ThingDefOf.WoodLog) == 1, "one wood log lies near the bed");
                    Clean(pat);
                }

                // ---- parts that stay
                foreach (var (hn, pn) in new[] { ("BionicArm", "Shoulder"), ("ArchotechLeg", "Leg"), ("PowerClaw", "Hand"), ("BionicEye", "Eye"), ("ArchotechArm", "Shoulder"), ("BionicLeg", "Leg"),
                                                 ("SimpleProstheticHeart", "Heart"), ("Denture", "Jaw"), ("HandTalon", "Hand"), ("KneeSpike", "Leg"), ("DetoxifierKidney", "Kidney") })
                {
                    if (D(hn) == null) { t.Note(hn + " not loaded"); continue; }
                    var pat = new Pat();
                    foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var part = Parts(p, pn)[0];
                    var h = Install(p, hn, part, missingFirst: false);
                    bool inf = LOApi.IsInferiorProsthetic(h, out string iw);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    bool shed = LOShed.TryShed(p, pat.C.state, S, "luciferium");
                    Proc(p, pat.C);
                    t.Check(!inf && !shed && p.health.hediffSet.hediffs.Contains(h) && !Regrowing(p).Any() && ItemsNear(pat, h.def.spawnThingOnRemoved ?? ThingDefOf.WoodLog) == 0,
                        hn + ": stays (" + iw + ")");
                    Clean(pat);
                }

                // ---- guards, each on its own
                {   // setting off
                    var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var h = Install(p, "PegLeg", Parts(p, "Leg")[0]);
                    Set("regrowShedInferior", false);
                    t.Check(LOShed.BlockReason(p, pat.C.state, S) == "setting off" && !LOShed.TryShed(p, pat.C.state, S, "x") && Has(p, h), "setting off: the peg leg stays");
                    Proc(p, pat.C);
                    t.Check(Has(p, h) && !Regrowing(p).Any(), "setting off: a whole heal event leaves it alone");
                    Set("regrowShedInferior", true);
                    Clean(pat);
                }
                {   // drafted
                    var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var h = Install(p, "PegLeg", Parts(p, "Leg")[0]);
                    p.drafter.Drafted = true;
                    t.Check(LOShed.BlockReason(p, pat.C.state, S) == "drafted" && !LOShed.TryShed(p, pat.C.state, S, "x") && Has(p, h), "drafted: the peg leg stays (" + LOShed.BlockReason(p, pat.C.state, S) + ")");
                    p.drafter.Drafted = false;
                    Clean(pat);
                }
                {   // not in bed
                    var pat = new Pat(); foreach (var w in Patient(t, pat, lie: false)) yield return w;
                    var p = pat.P; var h = Install(p, "PegLeg", Parts(p, "Leg")[0]);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    t.Check(!p.InBed() && LOShed.BlockReason(p, pat.C.state, S) == "not in bed" && !LOShed.TryShed(p, pat.C.state, S, "x") && Has(p, h), "not in a bed: the peg leg stays (" + LOShed.BlockReason(p, pat.C.state, S) + ")");
                    Clean(pat);
                }
                {   // transhumanist
                    var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var h = Install(p, "PegLeg", Parts(p, "Leg")[0]);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    p.story.traits.GainTrait(new Trait(DefDatabase<TraitDef>.GetNamed("Transhumanist")));
                    t.Check(LOApi.IsTranshumanist(p) && LOShed.BlockReason(p, pat.C.state, S) == "transhumanist" && !LOShed.TryShed(p, pat.C.state, S, "x") && Has(p, h), "transhumanist: the peg leg stays (" + LOShed.BlockReason(p, pat.C.state, S) + ")");
                    Clean(pat);
                }
                {   // no regrowth source, watchdog, area off
                    var pat = new Pat(); foreach (var w in Patient(t, pat, high: false)) yield return w;
                    var p = pat.P; var h = Install(p, "PegLeg", Parts(p, "Leg")[0]);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    var st = new LOHealState();
                    t.Check(LOShed.BlockReason(p, st, S) == "no regrowth source" && !LOShed.TryShed(p, st, S, "x") && Has(p, h), "no luciferium, no gene: the peg leg stays (" + LOShed.BlockReason(p, st, S) + ")");
                    var high = GiveHigh(p); var c = HealComp(high);
                    c.state.regrowBlocked = true;
                    t.Check(LOShed.BlockReason(p, c.state, S) == "regrowth blocked by the watchdog" && !LOShed.TryShed(p, c.state, S, "x") && Has(p, h), "watchdog blocked: the peg leg stays");
                    c.state.regrowBlocked = false;
                    K.Current.SetSection(LOMod.SecRegrowth, false);
                    t.Check(LOShed.BlockReason(p, c.state, S) == "regrowth area off" && !LOShed.TryShed(p, c.state, S, "x") && Has(p, h), "regrowth area off: the peg leg stays");
                    K.Current.SetSection(LOMod.SecRegrowth, true);
                    p.needs.food.CurLevelPercentage = 0.05f;
                    t.Check(LOShed.BlockReason(p, c.state, S) == "food below the regrowth floor" && !LOShed.TryShed(p, c.state, S, "x") && Has(p, h), "hungry: the peg leg stays");
                    p.needs.food.CurLevelPercentage = 0.9f;
                    t.Check(LOShed.BlockReason(p, c.state, S) == null && LOShed.TryShed(p, c.state, S, "x"), "all guards clear again: now it comes off");
                    Clean(pat);
                }
                {   // another limb first
                    var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var leg = Parts(p, "Leg")[0]; var arm = Parts(p, "Shoulder")[0];
                    var h = Install(p, "PegLeg", leg);
                    Missing(p, arm, HediffDefOf.Cut);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    t.Check(!LOShed.TryShed(p, pat.C.state, S, "x") && LOShed.BlockReason(p, pat.C.state, S) == "another missing part may regrow first" && Has(p, h), "a missing arm that may regrow: the peg leg waits");
                    Proc(p, pat.C);
                    t.Check(Regrowing(p).Count(x => x.Part == arm) == 1 && Has(p, h) && ItemsNear(pat, ThingDefOf.WoodLog) == 0, "the heal event starts the arm and leaves the peg leg alone");
                    Proc(p, pat.C);
                    t.Check(Has(p, h) && LOShed.BlockReason(p, pat.C.state, S) == "a part is regrowing", "while the arm regrows, the next heal event still leaves the peg leg (" + LOShed.BlockReason(p, pat.C.state, S) + ")");
                    Finish(t, p, arm, "arm first");
                    p.needs.food.CurLevelPercentage = 0.9f;
                    Proc(p, pat.C);
                    t.Check(!Has(p, h) && Regrowing(p).Any(x => x.Part == leg) && ItemsNear(pat, ThingDefOf.WoodLog) == 1, "arm done: the next heal event takes the peg leg off");
                    Clean(pat);
                }
                {   // never two in one event
                    var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var legs = Parts(p, "Leg");
                    var h1 = Install(p, "PegLeg", legs[0]); var h2 = Install(p, "SimpleProstheticLeg", legs[1]);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    t.Check(Added(p) == 2, "two prosthetic legs");
                    Proc(p, pat.C);
                    t.Check(Added(p) == 1 && Regrowing(p).Count() == 1, "one heal event: exactly one prosthetic came off (" + Added(p) + " left, " + Regrowing(p).Count() + " regrowing)");
                    t.Check(!Has(p, h1) && Has(p, h2), "the worse one (peg leg, 60 %) went first");
                    Proc(p, pat.C);
                    t.Check(Added(p) == 1 && Regrowing(p).Count() == 1, "the next event waits for the regrowing leg");
                    Finish(t, p, legs[0], "first leg");
                    p.needs.food.CurLevelPercentage = 0.9f;
                    Proc(p, pat.C);
                    t.Check(Added(p) == 0 && Regrowing(p).Count() == 1, "then the second one comes off");
                    Clean(pat);
                }
                {   // would be downed without it
                    var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var legs = Parts(p, "Leg");
                    var h = Install(p, "PegLeg", legs[0]);
                    Missing(p, legs[1], HediffDefOf.SurgicalCut);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    t.Check(!p.Downed, "peg leg plus a missing second leg: not downed");
                    bool shed = LOShed.TryShed(p, pat.C.state, S, "x");
                    LOShed.PickCandidate(p, S, out string why);
                    t.Check(!shed && Has(p, h) && !p.Downed && (why ?? "").Contains("downed"), "taking the only leg off would down the pawn: it stays (" + why + ")");
                    Clean(pat);
                }
                {   // something else on the part
                    var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var leg = Parts(p, "Leg")[0];
                    var h = Install(p, "PegLeg", leg);
                    var other = D("Carcinoma");
                    if (other != null)
                    {
                        Add(p, other, leg, 0.2f);
                        t.Check(!LOApi.IsInferiorProsthetic(h, out string iw), "a peg leg that also carries a carcinoma is not shed (" + iw + ")");
                    }
                    Clean(pat);
                }
                {   // a plain injury on the artificial part goes with it
                    var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var leg = Parts(p, "Leg")[0];
                    var h = Install(p, "PegLeg", leg);
                    var cutDmg = (Hediff_Injury)HediffMaker.MakeHediff(HediffDefOf.Cut, p, leg); cutDmg.Severity = 1f; p.health.AddHediff(cutDmg, leg);
                    t.Check(LOApi.IsInferiorProsthetic(h, out string iw), "damage on the peg leg does not keep it (" + iw + ")");
                    Clean(pat);
                }

                {   // a queued surgery on the part, above it or below it keeps the prosthetic; gone again -> it comes off
                    var recipe = DefDatabase<RecipeDef>.GetNamedSilentFail("InstallBionicLeg");
                    if (recipe == null) t.Note("InstallBionicLeg not loaded: surgery-bill case skipped");
                    else
                    {
                        foreach (var target in new[] { "Leg", "Foot", "Shoulder" })
                        {
                            var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                            var p = pat.P; var leg = Parts(p, "Leg")[0]; var h = Install(p, "PegLeg", leg);
                            p.needs.food.CurLevelPercentage = 0.9f;
                            var onPart = target == "Shoulder" ? Parts(p, "Shoulder")[0] : (target == "Foot" ? leg.GetPartAndAllChildParts().First(x => x.def.defName == "Foot") : leg);
                            var bill = new Bill_Medical(recipe, null);
                            p.health.surgeryBills.AddBill(bill);
                            bill.Part = onPart;
                            bool unrelated = target == "Shoulder";
                            bool shed = LOShed.TryShed(p, pat.C.state, S, "x");
                            LOShed.PickCandidate(p, S, out string why);
                            if (unrelated) { t.Check(shed, "a surgery on the other side (shoulder) does not stop the peg leg"); }
                            else
                            {
                                t.Check(!shed && Has(p, h) && (why ?? "").Contains("surgery"), "install-bionic-leg bill on the " + target + ": the peg leg stays (" + why + ")");
                                Proc(p, pat.C);
                                t.Check(Has(p, h), "a whole heal event leaves it alone while the bill is queued");
                                p.health.surgeryBills.Delete(bill);
                                t.Check(LOShed.TryShed(p, pat.C.state, S, "x") && !Has(p, h), "bill removed: it comes off");
                            }
                            Clean(pat);
                        }
                        {   // a bill on the parent (the whole leg's parent, the body root side) also overlaps
                            var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                            var p = pat.P; var leg = Parts(p, "Leg")[0]; var h = Install(p, "PegLeg", leg);
                            p.needs.food.CurLevelPercentage = 0.9f;
                            var bill = new Bill_Medical(recipe, null); p.health.surgeryBills.AddBill(bill); bill.Part = leg.parent;
                            t.Check(leg.parent != null && LOShed.HasSurgeryBillOn(p, leg) && !LOShed.TryShed(p, pat.C.state, S, "x") && Has(p, h), "a bill on the part above the leg keeps the peg leg");
                            Clean(pat);
                        }
                        {   // a doctor is operating right now
                            var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                            var p = pat.P; var leg = Parts(p, "Leg")[0]; var h = Install(p, "PegLeg", leg);
                            p.needs.food.CurLevelPercentage = 0.9f;
                            var doc = NewPawn(true);
                            GenSpawn.Spawn(doc, pat.Bed.Position + new IntVec3(2, 0, 0), t.Map);
                            var bill = new Bill_Medical(recipe, null); p.health.surgeryBills.AddBill(bill); bill.Part = Parts(p, "Shoulder")[0];
                            var job = JobMaker.MakeJob(JobDefOf.DoBill, p); job.bill = bill;
                            doc.jobs.curJob = job;   // the check reads the doctor's current job; no need to let the driver walk
                            t.Check(LOShed.IsSurgeryPatient(p) && LOShed.BlockReason(p, pat.C.state, S) == "a surgery is in progress on the pawn" && !LOShed.TryShed(p, pat.C.state, S, "x") && Has(p, h),
                                "patient of a running surgery: the peg leg stays (" + LOShed.BlockReason(p, pat.C.state, S) + ")");
                            doc.jobs.curJob = null;
                            t.Check(!LOShed.IsSurgeryPatient(p) && LOShed.TryShed(p, pat.C.state, S, "x"), "surgery over: it comes off");
                            if (!doc.Destroyed) doc.Destroy();
                            Clean(pat);
                        }
                    }
                }
                {   // prisoners, guests and lodgers never shed
                    var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var h = Install(p, "PegLeg", Parts(p, "Leg")[0]);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    t.Check(LOShed.BlockReason(p, pat.C.state, S) == null, "faction case: the colonist may shed (control)");
                    pat.Bed.ForPrisoners = true;
                    p.SetFaction(null);
                    p.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    t.Check(p.IsPrisoner && p.InBed(), "the prisoner lies in a prison bed (prisoner " + p.IsPrisoner + ", in bed " + p.InBed() + ")");
                    t.Check(LOShed.BlockReason(p, pat.C.state, S) == "not a colonist or slave of the player" && !LOShed.TryShed(p, pat.C.state, S, "x") && Has(p, h), "prisoner on luciferium: the peg leg stays (" + LOShed.BlockReason(p, pat.C.state, S) + ")");
                    Proc(p, pat.C);
                    t.Check(Has(p, h) && !Regrowing(p).Any(), "prisoner: a whole heal event leaves it alone");
                    Clean(pat);
                }
                {   // a guest of another faction
                    var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var h = Install(p, "PegLeg", Parts(p, "Leg")[0]);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    var other = Find.FactionManager.AllFactionsVisible.FirstOrDefault(f => f != Faction.OfPlayer && !f.def.hidden);
                    if (other != null)
                    {
                        p.SetFaction(other);
                        t.Check(LOShed.BlockReason(p, pat.C.state, S) == "not a colonist or slave of the player" && !LOShed.TryShed(p, pat.C.state, S, "x") && Has(p, h), "pawn of another faction: the peg leg stays");
                    }
                    Clean(pat);
                }

                // ---- exception rollback: only the unit this shed added goes, never a stack that was already there
                {
                    var map = t.Map; var cell = t.Center;
                    var oldStack = ThingMaker.MakeThing(ThingDefOf.WoodLog); oldStack.stackCount = 10;
                    GenPlace.TryPlaceThing(oldStack, cell, map, ThingPlaceMode.Near, out Thing oldPlaced);
                    var item = ThingMaker.MakeThing(ThingDefOf.WoodLog);
                    int created = item.stackCount;
                    GenPlace.TryPlaceThing(item, oldPlaced.Position, map, ThingPlaceMode.Direct, out Thing placed);
                    t.Check(placed == oldPlaced && oldPlaced.stackCount == 10 + created, "the new unit merged into the old stack (" + oldPlaced.stackCount + ")");
                    LOShed.Rollback(item, placed, created);
                    t.Check(!oldPlaced.Destroyed && oldPlaced.Spawned && oldPlaced.stackCount == 10, "rollback after a merge: the old stack keeps its 10 (" + oldPlaced.stackCount + ")");
                    var lone = ThingMaker.MakeThing(ThingDefOf.WoodLog);
                    GenPlace.TryPlaceThing(lone, cell + new IntVec3(6, 0, 0), map, ThingPlaceMode.Near, out Thing lonePlaced);
                    LOShed.Rollback(lone, lonePlaced, 1);
                    t.Check(lonePlaced.Destroyed, "rollback of a fresh item on its own: destroyed");
                    oldPlaced.Destroy();
                }

                // ---- Vanilla preset end to end
                {
                    var pat = new Pat(); foreach (var w in Patient(t, pat)) yield return w;
                    var p = pat.P; var h = Install(p, "PegLeg", Parts(p, "Leg")[0]);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    LOPresets.Apply(K.Current, LOPresets.Vanilla);
                    foreach (var w in t.Frames(2)) yield return w;
                    p.needs.food.CurLevelPercentage = 0.9f;
                    Proc(p, pat.C);
                    t.Check(!S.regrowShedInferior && Has(p, h) && !Regrowing(p).Any(), "Vanilla preset: a heal event leaves the peg leg on");
                    Better();
                    foreach (var w in t.Frames(2)) yield return w;
                    Clean(pat);
                }

                // ---- ideoligions (Ideology)
                if (ModsConfig.IdeologyActive)
                {
                    var pat = new Pat(); foreach (var w in Patient(t, pat, noIdeo: false)) yield return w;
                    var p = pat.P; var h = Install(p, "PegLeg", Parts(p, "Leg")[0]);
                    var ideo = p.Ideo;
                    t.Check(ideo != null, "the test pawn has an ideoligion (" + ideo?.name + ")");
                    var approved = DefDatabase<PreceptDef>.GetNamedSilentFail("BodyMod_Approved");
                    var disapproved = DefDatabase<PreceptDef>.GetNamedSilentFail("BodyMod_Disapproved");
                    if (ideo != null && approved != null && disapproved != null)
                    {
                        ideoTouched = ideo;
                        Set("respectIdeology", true);
                        foreach (var x in ideo.PreceptsListForReading.Where(x => x.def.issue == approved.issue).ToList()) { removedDefs.Add(x.def); ideo.RemovePrecept(x, replacing: true); }
                        restoreAdded = PreceptMaker.MakePrecept(approved); ideo.AddPrecept(restoreAdded, true);
                        p.needs.food.CurLevelPercentage = 0.9f;
                        t.Check(LOApi.IdeoApprovesBodyMod(p) && LOShed.BlockReason(p, pat.C.state, S) == "ideoligion approves of body modification" && !LOShed.TryShed(p, pat.C.state, S, "x") && Has(p, h),
                            "ideoligion approves of body modification: the peg leg stays (" + LOShed.BlockReason(p, pat.C.state, S) + ")");
                        Set("respectIdeology", false);
                        t.Check(LOShed.BlockReason(p, pat.C.state, S) == null, "respect-ideoligion off: the ideoligion no longer protects it");
                        Set("respectIdeology", true);
                        ideo.RemovePrecept(restoreAdded, replacing: true);
                        restoreAdded = PreceptMaker.MakePrecept(disapproved); ideo.AddPrecept(restoreAdded, true);
                        bool transMeme = ideo.memes != null && ideo.memes.Any(m => m.defName == "Transhumanist");   // a random ideoligion can carry the meme
                        if (transMeme)
                            t.Check(LOApi.IdeoApprovesBodyMod(p) && !LOShed.TryShed(p, pat.C.state, S, "x"), "ideoligion has the Transhumanist meme (and a disapproving precept): the peg leg still stays");
                        else
                            t.Check(!LOApi.IdeoApprovesBodyMod(p) && LOShed.BlockReason(p, pat.C.state, S) == null && LOShed.TryShed(p, pat.C.state, S, "x"),
                                "ideoligion disapproves of body modification: the peg leg comes off");
                    }
                    Clean(pat);
                }
                else t.Note("Ideology not active: ideoligion cases skipped");
            }
            finally
            {
                try
                {
                    if (ideoTouched != null)
                    {
                        if (restoreAdded != null) ideoTouched.RemovePrecept(restoreAdded, replacing: true);
                        foreach (var d in removedDefs) ideoTouched.AddPrecept(PreceptMaker.MakePrecept(d), true);
                    }
                }
                catch (Exception e) { Log.Warning("lo.shed ideology restore: " + e.Message); }
                foreach (var pat in made) Clean(pat);
                made.Clear();
                Restore();
            }
        }
    }
}
#endif
