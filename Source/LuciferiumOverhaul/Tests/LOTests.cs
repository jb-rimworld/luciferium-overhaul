#if JB_TESTS
// In-game suites of Luciferium Overhaul (drug and heal engine). Compiled only in test builds (-p:JBTests=true, jbmod test).
// Run: JBFramework/tools/jbmod LuciferiumOverhaul test lo.*        (genes.* / precepts.* suites are the next wave's job)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using JBFramework;
using JBFramework.Testing;
using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul.Tests
{
    // Shared helpers: settings snapshot/restore, frame waits, test pawns that are never spawned (so the real comps never tick
    // on them: every heal event in these suites is driven by hand and is deterministic).
    internal abstract class LOSuite : KitTestSuite
    {
        protected KitMod K => LOMod.K;
        protected LOCfg S => LOMod.Cfg;
        private Dictionary<string, float> savedValues;
        private Dictionary<string, bool> savedSections;
        private readonly List<Pawn> pawns = new List<Pawn>();

        protected static readonly string[] AllSections = { LOMod.SecMood, LOMod.SecHealing, LOMod.SecRegrowth, LOMod.SecGenes, LOMod.SecIdeology, LOMod.SecRaces, LOMod.SecPsychic };

        protected void Save()
        {
            savedValues = LOMod.Keys.ToDictionary(k => k, k => K.Get(k));
            savedSections = AllSections.ToDictionary(s => s, s => K.Current.SectionOn(s));
        }

        protected void Restore()
        {
            if (savedValues != null) foreach (var kv in savedValues) K.Set(kv.Key, kv.Value);
            if (savedSections != null) foreach (var kv in savedSections) K.Current.SetSection(kv.Key, kv.Value);
            foreach (var p in pawns) { try { if (!p.Destroyed) p.Destroy(); } catch { } }
            pawns.Clear();
            LODefApplier.ApplyAll();
        }

        protected void Better() => LOPresets.Apply(K.Current, LOPresets.Better);

        protected void Set(string field, float v) => K.Set("lo." + field, v);
        protected void Set(string field, bool v) => K.Set("lo." + field, v);

        protected Pawn NewPawn(bool noIdeo = false)
        {
            var req = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, canGeneratePawnRelations: false,
                allowDowned: true, mustBeCapableOfViolence: false, fixedBiologicalAge: 40f, fixedChronologicalAge: 40f, forceNoIdeo: noIdeo);
            var p = PawnGenerator.GeneratePawn(req);
            p.health.RemoveAllHediffs();
            pawns.Add(p);
            return p;
        }

        protected static BodyPartRecord Part(Pawn p, string defName) => p.RaceProps.body.AllParts.FirstOrDefault(x => x.def.defName == defName);

        protected static Hediff_Injury Scar(Pawn p, BodyPartRecord part, float hp)
        {
            var inj = (Hediff_Injury)HediffMaker.MakeHediff(HediffDefOf.Cut, p, part);
            inj.Severity = hp;
            var perm = inj.TryGetComp<HediffComp_GetsPermanent>();
            if (perm != null) perm.IsPermanent = true;
            p.health.AddHediff(inj, part);
            return inj;
        }

        protected static Hediff Add(Pawn p, HediffDef def, BodyPartRecord part, float severity)
        {
            var h = HediffMaker.MakeHediff(def, p, part);
            h.Severity = severity;
            p.health.AddHediff(h, part);
            return h;
        }

        protected static Hediff_MissingPart Missing(Pawn p, BodyPartRecord part, HediffDef cause)
        {
            var mp = (Hediff_MissingPart)HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, p, part);
            mp.lastInjury = cause;
            mp.IsFresh = false;
            p.health.AddHediff(mp, part);
            return mp;
        }

        protected static Hediff GiveHigh(Pawn p)
        {
            var h = HediffMaker.MakeHediff(LODefApplier.LuciHigh, p);
            p.health.AddHediff(h);
            return p.health.hediffSet.GetFirstHediffOfDef(LODefApplier.LuciHigh);
        }

        protected static HediffComp_LOHeal HealComp(Hediff high) => high?.TryGetComp<HediffComp_LOHeal>();

        // One heal event of the drug now (the engine path the comp takes on its tick).
        protected static void Proc(Pawn p, HediffComp_LOHeal c)
        {
            c.state.ticksToHeal = 1;
            LOHealEngine.TickInterval(p, LOHealSource.Drug, c.state, 1, "luciferium");
        }

        protected static bool Has(Pawn p, Hediff h) => p.health.hediffSet.hediffs.Contains(h);

        // The framework's "which preset matches" (Custom = none).
        protected string MatchingPreset() => K.MatchingPreset()?.Id ?? "custom";

        // Screenshot names: lo_<what>_<language folder> (EN and DE runs share one folder name pattern).
        protected static string LOShot(string name) => "lo_" + name + "_" + LanguageDatabase.activeLanguage.folderName;

        protected static float Cap(HediffStage st, string cap) => st?.capMods?.FirstOrDefault(m => m.capacity.defName == cap)?.offset ?? float.NaN;
        protected static bool Near(float a, float b, float eps = 0.0001f) => Mathf.Abs(a - b) <= eps;
    }

    // lo.presets: every preset reaches the live defs through the real change path (settings → framework flush → OnSettingsChanged
    // → defs), "Custom" is detected after one change, and switching the mood area off restores the vanilla numbers.
    internal sealed class PresetsSuite : LOSuite
    {
        public override string Name => "lo.presets";
        public override int MaxTicks => 20000;

        public override IEnumerable<int> Run(TestContext t)
        {
            Save();
            try
            {
                // vanilla originals, recorded at startup by the ledger: read them back by switching mood off
                K.Current.SetSection(LOMod.SecMood, false);
                foreach (var w in t.Frames(3)) yield return w;
                var high = LODefApplier.FirstStage(LODefApplier.LuciHigh);
                t.Check(Near(high.painFactor, 0.8f) && Near(Cap(high, "Consciousness"), 0.10f) && Near(Cap(high, "BloodFiltration"), 0.70f),
                    "mood area off: luciferium high has the vanilla numbers (pain " + high.painFactor + ", consciousness " + Cap(high, "Consciousness") + ")");
                t.Check(Near(LODefApplier.MoodThought.stages[0].baseMoodEffect, 0f), "mood area off: mood thought value 0");
                K.Current.SetSection(LOMod.SecMood, true);

                var presets = new (string id, LOPresets.Values v)[] { ("vanilla", LOPresets.Vanilla), ("better", LOPresets.Better), ("crazy", LOPresets.Crazy), ("cheat", LOPresets.Cheat) };
                foreach (var (id, v) in presets)
                {
                    int applied = LODefApplier.ApplyCount;
                    LOPresets.Apply(K.Current, v);
                    foreach (var w in t.Frames(3)) yield return w;
                    t.Check(LODefApplier.ApplyCount == applied + 1, id + ": defs written exactly once for the whole preset (" + (LODefApplier.ApplyCount - applied) + ")");
                    t.Check(MatchingPreset() == id, id + ": the window shows this preset (" + MatchingPreset() + ")");
                    var st = LODefApplier.FirstStage(LODefApplier.LuciHigh);
                    bool caps = LODefApplier.CapMap.All(c => Near(Cap(st, c.cap), v["lo.cap" + c.cap]));
                    t.Check(caps && Near(st.painFactor, v["lo.painFactor"]), id + ": pain and the eight capacity offsets are live in LuciferiumHigh");
                    float mood = v["lo.moodEnabled"] > 0.5f ? v["lo.moodOffset"] : 0f;
                    t.Check(Near(LODefApplier.MoodThought.stages[0].baseMoodEffect, mood), id + ": mood thought " + LODefApplier.MoodThought.stages[0].baseMoodEffect + " = " + mood);
                    t.Check(Near(LODefApplier.LuciNeed.fallPerDay, v["lo.needFallPerDay"]), id + ": need falls " + LODefApplier.LuciNeed.fallPerDay + " per day");
                    var drug = LODefApplier.LuciDrug.GetCompProperties<CompProperties_Drug>();
                    t.Check(Near(drug.needLevelOffset, v["lo.doseNeedOffset"]), id + ": one dose refills " + drug.needLevelOffset);
                    var wd = LODefApplier.WithdrawalStage();
                    bool kills = v["lo.withdrawalKills"] > 0.5f;
                    t.Check(wd.lifeThreatening == kills && Near(wd.deathMtbDays, kills ? v["lo.withdrawalDeathMtbDays"] : -1f) && Near(wd.painOffset, v["lo.withdrawalPainOffset"]),
                        id + ": withdrawal stage lethal " + wd.lifeThreatening + ", death mtb " + wd.deathMtbDays + ", pain " + wd.painOffset);
                    var bz = wd.mentalStateGivers?.FirstOrDefault(g => g.mentalState == MentalStateDefOf.Berserk);
                    float bzWant = v["lo.withdrawalBerserkMtbDays"];
                    t.Check(bzWant > 0f ? bz != null && Near(bz.mtbDays, bzWant) : bz == null, id + ": berserk giver " + (bz == null ? "none" : bz.mtbDays.ToString()));
                    t.Check(K.On(LOMod.SecRegrowth) == v.regrowth, id + ": limb regrowth area " + (v.regrowth ? "on" : "off"));
                }

                // live single change and Custom
                Better();
                foreach (var w in t.Frames(3)) yield return w;
                Set("moodOffset", 40f);
                foreach (var w in t.Frames(3)) yield return w;
                t.Check(Near(LODefApplier.MoodThought.stages[0].baseMoodEffect, 40f), "one changed value reaches the def at once (mood 40)");
                t.Check(MatchingPreset() == "custom", "after one change the window shows Custom (" + MatchingPreset() + ")");
                Set("moodOffset", 15f);
                foreach (var w in t.Frames(3)) yield return w;
                t.Check(MatchingPreset() == "better", "setting it back shows Better again");
                int before = LODefApplier.ApplyCount;
                LODefApplier.ApplyIfChanged();
                t.Check(LODefApplier.ApplyCount == before, "nothing changed: defs are not rewritten");

                // mood off (G13a): the high feels like vanilla, the thought goes inactive
                K.Current.SetSection(LOMod.SecMood, false);
                foreach (var w in t.Frames(3)) yield return w;
                t.Check(!LOAreas.IsOn(LOArea.Mood), "mood area off: the mood thought worker is inactive");
                K.Current.SetSection(LOMod.SecMood, true);
                foreach (var w in t.Frames(3)) yield return w;
                t.Check(Near(LODefApplier.FirstStage(LODefApplier.LuciHigh).painFactor, 0.7f), "mood area on again: Better numbers are back");

                // the Crazy card names the free psylink and the real regrowth time (review F1, F8)
                LOPresets.Apply(K.Current, LOPresets.Crazy);
                foreach (var w in t.Frames(3)) yield return w;
                string crazy = K.MatchingPreset()?.Desc ?? "";
                t.Check(crazy.IndexOf("psylink", StringComparison.OrdinalIgnoreCase) >= 0, "Crazy card names the permanent psylink: " + crazy);
                t.Check(Regex.IsMatch(crazy, @"\b8\b") && !Regex.IsMatch(crazy, @"\b10\b"), "Crazy card: limbs back in about 8 days (0.85 / " + LOPresets.Crazy["lo.regrowPercentPerDay"] + ")");
                t.Check(Mathf.FloorToInt(0.85f / LOPresets.Crazy["lo.regrowPercentPerDay"] + 0.001f) == 8, "the card number is the one the preset gives");
                Better();
                foreach (var w in t.Frames(3)) yield return w;

                // ---- profiles from before 2.1 (review F3): the 14 new keys follow the preset the old numbers match
                foreach (var (id, v) in presets)
                {
                    LOPresets.Apply(K.Current, v);
                    foreach (var w in t.Frames(3)) yield return w;
                    foreach (var key in LOMigration.NewKeys) K.Current.Reset(key);   // a 2.0 profile never stored them
                    K.Current.SetText(LOMigration.Marker, null);
                    foreach (var w in t.Frames(3)) yield return w;
                    if (id == "vanilla") t.Check(S.cureDiseases && S.psyHeatLimitFactor > 1.2f, "without migration an old Vanilla profile reads the Better defaults (the bug this fixes)");
                    string got = LOMigration.Run(K.Current);
                    foreach (var w in t.Frames(3)) yield return w;
                    t.Check(got == id, id + ": old profile matches the " + id + " preset (" + got + ")");
                    bool ok = true;
                    foreach (var key in LOMigration.NewKeys)
                    {
                        float want = key == "lo.psylinkGrantLevel" ? 0f : v[key];
                        if (!Near(K.Current.Get(key), want, 0.001f)) { ok = false; t.Note(id + ": " + key + " = " + K.Current.Get(key) + ", wanted " + want); }
                    }
                    t.Check(ok, id + ": all 14 new keys carry the preset's numbers (the psylink gift stays off)");
                    t.Check(S.psylinkGrantLevel == 0, id + ": no permanent psylink arrives with an update");
                    t.Check(K.Current.GetText(LOMigration.Marker) == "1", id + ": marker set");
                    K.Set("lo.cureDiseases", !S.cureDiseases);   // the player changes something later ...
                    bool changed = S.cureDiseases;
                    t.Check(LOMigration.Run(K.Current) == null && S.cureDiseases == changed, id + ": the migration runs only once per profile");
                }
                // an old profile that is only near a preset: Vanilla with one old number changed stays Vanilla
                LOPresets.Apply(K.Current, LOPresets.Vanilla);
                Set("painFactor", 0.5f);
                foreach (var key in LOMigration.NewKeys) K.Current.Reset(key);
                K.Current.SetText(LOMigration.Marker, null);
                t.Check(LOMigration.Run(K.Current) == "vanilla" && !S.cureDiseases && !S.cureParasites, "a customised old Vanilla profile still migrates to Vanilla's new numbers");
            }
            finally { Restore(); }
        }
    }

    // lo.heal: worst first across injuries and chronic conditions (normalised score), instant and gradual cures, the healing
    // area switch, foreign addictions found through ChemicalDefs (no name heuristic).
    internal sealed class HealSuite : LOSuite
    {
        public override string Name => "lo.heal";
        public override int MaxTicks => 5000;

        public override IEnumerable<int> Run(TestContext t)
        {
            Save();
            try
            {
                Better();
                Set("instantCure", true); Set("preferSevereFirst", true); Set("freezeChronicProgress", false);
                Set("cureAddictions", false); Set("reduceAge", false); Set("increaseAge", false);
                K.Current.SetSection(LOMod.SecRegrowth, false);
                K.Current.SetSection(LOMod.SecRaces, true);
                yield return 1;
                var p = NewPawn();
                var arm = Scar(p, Part(p, "Arm"), 8f);           // 8 of 30 HP → 0.27
                var back = Add(p, HediffDef.Named("BadBack"), Part(p, "Spine") ?? Part(p, "Torso"), 0.6f); // chronic 0.6
                var brain = Scar(p, Part(p, "Brain"), 2f);        // 2 of 10 HP + brain bonus 0.5 → 0.7
                float sa = LOHealEngine.Score(p, arm), sb = LOHealEngine.Score(p, back), sbr = LOHealEngine.Score(p, brain);
                t.Note("scores: brain scar " + sbr.ToString("0.00") + ", bad back " + sb.ToString("0.00") + ", arm scar " + sa.ToString("0.00"));
                t.Check(sbr > sb && sb > sa, "scores are normalised: brain scar > bad back (0.6) > arm scar (8 HP of 30), not raw severity");
                var high = GiveHigh(p);
                var c = HealComp(high);
                t.Check(c != null, "LuciferiumHigh carries our heal comp (" + c?.GetType().Name + ", a HediffComp_HealPermanentWounds: " + (c is HediffComp_HealPermanentWounds) + ")");
                if (c == null) yield break;
                t.Check(high.def.comps.Count(x => x is HediffCompProperties_HealPermanentWounds) == 1, "exactly one permanent-wound healer on LuciferiumHigh");

                Proc(p, c);
                t.Check(!Has(p, brain) && Has(p, back) && Has(p, arm), "1st heal event cures the brain scar first");
                Proc(p, c);
                t.Check(!Has(p, back) && Has(p, arm), "2nd heal event cures the chronic bad back");
                Proc(p, c);
                t.Check(!Has(p, arm), "3rd heal event cures the arm scar");
                t.Check(c.state.lastInterval == S.healIntervalTicks && S.healIntervalTicks == 10000, "the next heal event is scheduled at the setting (" + c.state.lastInterval + " ticks = 4 h)");

                // gradual
                Set("instantCure", false);
                var arm2 = Scar(p, Part(p, "Arm"), 10f);
                float before = arm2.Severity;
                Proc(p, c);
                t.Check(Has(p, arm2) && arm2.Severity < before && arm2.Severity > before - 30f * 0.05f,
                    "gradual: one event shaves the scar a little (" + before.ToString("0.00") + " → " + arm2.Severity.ToString("0.00") + " HP, mean 0.67 % of 30 HP)");

                // healing area off: nothing heals; on: heals again
                K.Current.SetSection(LOMod.SecHealing, false);
                Set("instantCure", true);
                Proc(p, c);
                t.Check(Has(p, arm2), "healing area off: the heal event cures nothing");
                K.Current.SetSection(LOMod.SecHealing, true);
                Proc(p, c);
                t.Check(!Has(p, arm2), "healing area on again: cured");

                // what is healed: chronic off
                Set("healChronic", false);
                var back2 = Add(p, HediffDef.Named("BadBack"), Part(p, "Spine") ?? Part(p, "Torso"), 0.5f);
                Proc(p, c);
                t.Check(Has(p, back2), "chronic diseases off: bad back stays");
                Set("healChronic", true);

                // foreign addictions from ChemicalDefs, Luciferium's own never
                var foreign = LOHealEngine.ForeignDrugHediffs;
                var smokeAdd = DefDatabase<ChemicalDef>.GetNamedSilentFail("Smokeleaf")?.addictionHediff;
                t.Check(smokeAdd != null && foreign.Contains(smokeAdd), "smokeleaf addiction is a foreign drug hediff (from its ChemicalDef)");
                t.Check(!foreign.Contains(LODefApplier.LuciAddiction) && !foreign.Contains(LODefApplier.LuciHigh), "luciferium's own addiction and high are never cured");
                t.Check(!foreign.Any(h => h.defName.EndsWith("Tolerance") && !DefDatabase<ChemicalDef>.AllDefsListForReading.Any(ch => ch.toleranceHediff == h)),
                    "no hediff is in the list only because its name ends in Tolerance");
                p.health.RemoveHediff(back2);
                Set("cureAddictions", true);
                var add = Add(p, smokeAdd, null, 0.5f);
                Proc(p, c);
                t.Check(!Has(p, add), "cure other addictions on: the smokeleaf addiction is cleaned out");
            }
            finally { Restore(); }
        }
    }

    // lo.chronic: chronic conditions cannot progress while a heal source is active (freeze), and do when it is off.
    internal sealed class ChronicSuite : LOSuite
    {
        public override string Name => "lo.chronic";
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            Save();
            try
            {
                Better();
                Set("healChronic", false);   // nothing heals the condition: only the freeze acts
                Set("healPermanent", false);
                yield return 1;
                var p = NewPawn();
                var dem = Add(p, HediffDef.Named("Dementia"), Part(p, "Brain"), 0.3f);
                var c = HealComp(GiveHigh(p));
                Proc(p, c);
                dem.Severity = 0.5f;
                Proc(p, c);
                t.Check(Near(dem.Severity, 0.3f, 0.001f), "freeze on: dementia grew to 0.5 between two events and is put back to 0.3 (" + dem.Severity.ToString("0.000") + ")");
                dem.Severity = 0.2f;
                Proc(p, c);
                dem.Severity = 0.25f;
                Proc(p, c);
                t.Check(Near(dem.Severity, 0.2f, 0.001f), "freeze keeps the lower value after an improvement (" + dem.Severity.ToString("0.000") + ")");
                Set("freezeChronicProgress", false);
                dem.Severity = 0.6f;
                Proc(p, c);
                t.Check(Near(dem.Severity, 0.6f, 0.001f), "freeze off: the condition may grow (" + dem.Severity.ToString("0.000") + ")");
                string tip = LOHealEngine.Describe(p, LOHealSource.Drug, c.state) ?? "";
                t.Check(!tip.Contains("LO_TipChronicFrozen".Translate()), "tooltip has no 'do not get worse' line while freeze is off");
                Set("freezeChronicProgress", true);
                tip = LOHealEngine.Describe(p, LOHealSource.Drug, c.state) ?? "";
                t.Check(tip.Contains("LO_TipChronicFrozen".Translate()), "tooltip says chronic conditions do not get worse while freeze is on");
            }
            finally { Restore(); }
        }
    }

    // lo.regrow: a lost arm regrows, costs food, pauses when hungry or without mechanites, respects the area switch and the
    // "switched-off areas also stop working" rule; surgically removed parts stay removed.
    internal sealed class RegrowSuite : LOSuite
    {
        public override string Name => "lo.regrow";
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            Save();
            try
            {
                Better();
                Set("healPermanent", false); Set("healChronic", false); Set("healToxic", false);
                yield return 1;
                var p = NewPawn();
                var arm = Part(p, "Arm");
                Missing(p, arm, HediffDefOf.Cut);
                var c = HealComp(GiveHigh(p));
                p.needs.food.CurLevelPercentage = 0.9f;
                t.Check(LOApi.FindRegrowablePart(p, S) == arm, "the arm lost in combat may regrow");
                Proc(p, c);
                var rg = p.health.hediffSet.hediffs.OfType<Hediff_LORegrowing>().FirstOrDefault();
                t.Check(rg != null && rg.Part == arm && !p.health.hediffSet.PartIsMissing(arm), "a heal event starts the regrowth: the arm is back at ~15 %");
                if (rg == null) yield break;
                t.Check(Near(rg.GrownFraction, 0.15f, 0.01f), "regrowth starts at 15 % (" + rg.GrownFraction.ToStringPercent() + ")");

                float maxHp = arm.def.GetMaxHealth(p);
                float sev0 = rg.Severity, food0 = p.needs.food.CurLevel;
                rg.TickInterval(10000);
                float grown = sev0 - rg.Severity, foodUsed = food0 - p.needs.food.CurLevel;
                float want = grown / maxHp * 100f * S.regrowNutritionPerPercent;
                t.Check(grown > 0f && Near(foodUsed, want, 0.0005f), "one step regrows " + (grown / maxHp).ToStringPercent("0.00") + " and costs " + foodUsed.ToString("0.0000") + " food (setting: 0.02 per %)");
                t.Check(rg.ProgressLine().Contains(rg.GrownFraction.ToStringPercent()), "tooltip shows the regrown share: " + rg.ProgressLine());
                float days = (rg.Severity / maxHp) / S.regrowPercentPerDay;
                t.Check(rg.ProgressLine().Contains(days.ToString("0.#")), "tooltip days left = remaining / speed (" + days.ToString("0.#") + ")");

                // hungry: pause
                p.needs.food.CurLevelPercentage = 0.1f;
                float s1 = rg.Severity;
                rg.TickInterval(10000);
                t.Check(Near(rg.Severity, s1) && rg.paused == Hediff_LORegrowing.PauseReason.Hungry, "food below 20 %: paused, nothing regrows");
                t.Check(rg.ProgressLine().Contains("LO_TipRegrowPausedHungry".Translate()), "tooltip says too hungry");
                p.needs.food.CurLevelPercentage = 0.9f;

                // no mechanites: pause; setting off: continues
                var high = p.health.hediffSet.GetFirstHediffOfDef(LODefApplier.LuciHigh);
                p.health.RemoveHediff(high);
                s1 = rg.Severity;
                rg.TickInterval(10000);
                t.Check(Near(rg.Severity, s1) && rg.paused == Hediff_LORegrowing.PauseReason.NoSource, "without luciferium: paused");
                Set("regrowNeedsSource", false);
                rg.TickInterval(10000);
                t.Check(rg.Severity < s1, "pause-without-mechanites off: it keeps growing");
                Set("regrowNeedsSource", true);
                GiveHigh(p);

                // area off (G13a): what already regrows finishes; with "also stop working" it pauses
                K.Current.SetSection(LOMod.SecRegrowth, false);
                s1 = rg.Severity;
                rg.TickInterval(10000);
                t.Check(rg.Severity < s1, "regrowth area off: the limb that already started keeps growing");
                Set("offStopsAll", true);
                s1 = rg.Severity;
                rg.TickInterval(10000);
                t.Check(Near(rg.Severity, s1) && rg.paused == Hediff_LORegrowing.PauseReason.AreaOff, "with 'switched-off areas also stop working': paused");
                Set("offStopsAll", false);
                K.Current.SetSection(LOMod.SecRegrowth, true);

                // new regrowth never starts while the area is off
                var leg = Part(p, "Leg");
                Missing(p, leg, HediffDefOf.Cut);
                K.Current.SetSection(LOMod.SecRegrowth, false);
                Proc(p, c);
                t.Check(p.health.hediffSet.PartIsMissing(leg), "regrowth area off: a new missing leg does not start regrowing");
                K.Current.SetSection(LOMod.SecRegrowth, true);

                // surgical removal stays
                var p2 = NewPawn();
                var arm2 = Part(p2, "Arm");
                Missing(p2, arm2, HediffDefOf.SurgicalCut);
                t.Check(LOApi.FindRegrowablePart(p2, S) == null && LOApi.RegrowBlockReason(p2, (Hediff_MissingPart)p2.health.hediffSet.hediffs.First(h => h is Hediff_MissingPart), S) == "surgical",
                    "an arm amputated by surgery never regrows");
                Set("regrowSkipSurgical", false);
                t.Check(LOApi.FindRegrowablePart(p2, S) == arm2, "keep-surgical-removals off: it may regrow");

                // finish: severity reaches 0 → removed and the part is whole
                Set("regrowPercentPerDay", 5f);
                Set("regrowNutritionPerPercent", 0f);   // a whole limb costs 1.7 nutrition at 0.02: more than one meal
                for (int i = 0; i < 20 && !rg.ShouldRemove; i++) { p.needs.food.CurLevelPercentage = 0.9f; rg.TickInterval(10000); }
                t.Check(rg.ShouldRemove && Near(rg.GrownFraction, 1f, 0.001f), "at full speed the limb completes and the regrowing hediff asks to be removed (" + rg.GrownFraction.ToStringPercent() + ")");
            }
            finally { Restore(); }
        }
    }

    // lo.ideosafe (Ideology): eyes of blindness-approving pawns do not regrow, ritual scarifications are never healed,
    // pawns of other ideoligions get both.
    internal sealed class IdeoSafeSuite : LOSuite
    {
        public override string Name => "lo.ideosafe";
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            if (!ModsConfig.IdeologyActive) { t.Note("Ideology not active: skipped"); t.Check(true, "nothing to check without Ideology"); yield break; }
            Save();
            Ideo ideo = null; var added = new List<Precept>();
            try
            {
                Better();
                yield return 1;
                // removal safety: generated ideoligions never carry our precepts unless the setting says so
                t.Check(!S.preceptsOnNPCs && LOIdeology.PreceptNames.All(n => DefDatabase<PreceptDef>.GetNamed(n).defaultSelectionWeight == 0f && DefDatabase<PreceptDef>.GetNamed(n).selectionWeight == 0f),
                    "precepts in generated ideoligions off by default: selection weight 0");
                foreach (var i in Find.IdeoManager.IdeosListForReading)
                    foreach (var x in i.PreceptsListForReading.Where(x => LOIdeology.PreceptNames.Contains(x.def.defName)))
                        t.Note("ideoligion " + i.name + " (classic " + i.classicMode + ", fluid " + i.Fluid + ", memes " + string.Join("/", i.memes.Select(m => m.defName)) + ") carries " + x.def.defName);
                t.Check(!Find.IdeoManager.IdeosListForReading.Any(i => i.PreceptsListForReading.Any(x => LOIdeology.PreceptNames.Contains(x.def.defName))),
                    "no ideoligion of this world carries a luciferium precept (" + Find.IdeoManager.IdeosListForReading.Count + " ideoligions)");
                Set("preceptsOnNPCs", true);
                foreach (var w in t.Frames(3)) yield return w;
                t.Check(DefDatabase<PreceptDef>.GetNamed("LO_Luciferium_Tolerated").defaultSelectionWeight == 1f, "setting on: the XML weights are back (tolerated 1)");
                Set("preceptsOnNPCs", false);
                foreach (var w in t.Frames(3)) yield return w;
                var p = NewPawn();
                ideo = p.Ideo;
                t.Check(ideo != null, "the test pawn has an ideoligion (" + ideo?.name + ")");
                if (ideo == null) yield break;
                var eye = Part(p, "Eye");
                var mpEye = Missing(p, eye, HediffDefOf.Cut);
                var scarSkin = Add(p, HediffDefOf.Scarification, Part(p, "Torso"), 1f);
                var perm = scarSkin.TryGetComp<HediffComp_GetsPermanent>();
                if (perm != null) perm.IsPermanent = true;   // the ritual makes it permanent at once
                bool hadBlind = LOApi.IdeoApprovesBlindness(p), hadScar = LOApi.IdeoValuesScarification(p);
                t.Note("ideoligion before: approves blindness " + hadBlind + ", scarification issue " + hadScar);
                // a pawn without these precepts (no ideoligion at all): eye regrows, scar heals
                var q = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, forceNoIdeo: true));
                q.health.RemoveAllHediffs();
                var qEye = Missing(q, Part(q, "Eye"), HediffDefOf.Cut);
                var qScar = Add(q, HediffDefOf.Scarification, Part(q, "Torso"), 1f);
                qScar.TryGetComp<HediffComp_GetsPermanent>().IsPermanent = true;
                var plain = Find.IdeoManager.IdeosListForReading.FirstOrDefault(i => !i.PreceptsListForReading.Any(x => x.def.approvesOfBlindness || (x.def.issue?.defName == "Scarification" && x.def.requiredScars > 0)));
                if (q.Ideo != null && plain != null && q.Ideo != plain) q.ideo.SetIdeo(plain);
                t.Note("second pawn's ideoligion: " + (q.Ideo?.name ?? "none"));
                t.Check(!LOApi.IdeoApprovesBlindness(q) && !LOApi.IdeoValuesScarification(q), "second pawn's ideoligion has neither precept");
                t.Check(LOApi.RegrowBlockReason(q, qEye, S) == null, "pawn without such an ideoligion: the eye may regrow");
                t.Check(LOHealEngine.IsCurable(q, qScar, S), "pawn without such an ideoligion: the scarification is an ordinary scar and heals");
                q.Destroy();
                var blindDef = DefDatabase<PreceptDef>.AllDefsListForReading.FirstOrDefault(d => d.approvesOfBlindness);
                var scarDef = DefDatabase<PreceptDef>.AllDefsListForReading.FirstOrDefault(d => d.issue?.defName == "Scarification" && d.requiredScars > 0);
                t.Check(blindDef != null && scarDef != null, "blindness and scarification precepts exist (" + blindDef?.defName + ", " + scarDef?.defName + ")");
                if (!hadBlind) { var pr = PreceptMaker.MakePrecept(blindDef); ideo.AddPrecept(pr, true); added.Add(pr); }
                if (!hadScar) { var pr = PreceptMaker.MakePrecept(scarDef); ideo.AddPrecept(pr, true); added.Add(pr); }
                t.Check(LOApi.RegrowBlockReason(p, mpEye, S) == "ideology", "blindness-approving ideoligion: the eye stays missing");
                t.Check(!LOHealEngine.IsCurable(p, scarSkin, S), "scarification ideoligion: the ritual scar is never healed");
                var arm = Part(p, "Arm");
                Missing(p, arm, HediffDefOf.Cut);
                t.Check(LOApi.FindRegrowablePart(p, S) == arm, "other parts of that pawn still regrow");
                var horrible = DefDatabase<PreceptDef>.GetNamedSilentFail("Scarification_Horrible");
                if (horrible != null)
                {
                    foreach (var x in ideo.PreceptsListForReading.Where(x => x.def.issue == horrible.issue).ToList()) ideo.RemovePrecept(x, replacing: true);
                    var hp = PreceptMaker.MakePrecept(horrible); ideo.AddPrecept(hp, true); added.Add(hp);
                    t.Check(LOHealEngine.IsCurable(p, scarSkin, S), "\"scarification: horrible\": the scar is not sacred to this ideoligion and heals");
                }
                Set("respectIdeology", false);
                t.Check(LOApi.RegrowBlockReason(p, mpEye, S) == null && LOHealEngine.IsCurable(p, scarSkin, S), "respect-ideoligion off: eye and scar are fair game");
            }
            finally
            {
                foreach (var pr in added) { try { ideo?.RemovePrecept(pr); } catch { } }
                Restore();
            }
        }
    }

    // lo.withdrawal: an addicted pawn whose need ran out is in the stage our numbers are written to; dose numbers follow the settings.
    internal sealed class WithdrawalSuite : LOSuite
    {
        public override string Name => "lo.withdrawal";
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            Save();
            try
            {
                Better();
                Set("withdrawalKills", false); Set("withdrawalBerserkMtbDays", 0.5f); Set("withdrawalPainOffset", 0.25f);
                Set("needFallPerDay", 0.12f); Set("doseNeedOffset", 0.8f);
                foreach (var w in t.Frames(3)) yield return w;
                var p = NewPawn();
                var add = (Hediff_Addiction)HediffMaker.MakeHediff(LODefApplier.LuciAddiction, p);
                p.health.AddHediff(add);
                add = (Hediff_Addiction)p.health.hediffSet.GetFirstHediffOfDef(LODefApplier.LuciAddiction);
                var need = p.needs.TryGetNeed(LODefApplier.LuciNeed) as Need_Chemical;
                t.Check(need != null, "an addicted pawn has the luciferium need");
                if (need == null) yield break;
                need.CurLevel = 0f;
                t.Check(add.CurStageIndex == 1 && ReferenceEquals(add.CurStage, LODefApplier.WithdrawalStage()), "need at 0: the addiction is in the stage the settings write (index " + add.CurStageIndex + ")");
                var st = add.CurStage;
                t.Check(!st.lifeThreatening && Near(st.deathMtbDays, -1f), "withdrawal not lethal: no death chance (" + st.deathMtbDays + ")");
                var bz = st.mentalStateGivers?.FirstOrDefault(g => g.mentalState == MentalStateDefOf.Berserk);
                t.Check(bz != null && Near(bz.mtbDays, 0.5f), "berserk mean 0.5 days applies although withdrawal is not lethal (B4)");
                t.Check(Near(st.painOffset, 0.25f), "withdrawal pain 25 %");
                t.Check(Near(LODefApplier.LuciNeed.fallPerDay, 0.12f) && Near(S.DaysPerDose, 0.8f / 0.12f), "a dose lasts " + S.DaysPerDose.ToString("0.0") + " days (0.8 / 0.12)");
                need.CurLevel = 0.5f;
                t.Check(add.CurStageIndex == 0, "need satisfied: back to the first stage");
                Set("withdrawalKills", true); Set("withdrawalDeathMtbDays", 7f); Set("withdrawalBerserkMtbDays", 0f);
                foreach (var w in t.Frames(3)) yield return w;
                st = LODefApplier.WithdrawalStage();
                t.Check(st.lifeThreatening && Near(st.deathMtbDays, 7f) && st.mentalStateGivers.All(g => g.mentalState != MentalStateDefOf.Berserk),
                    "lethal with 7 days, berserk 0 removes the berserk giver");
            }
            finally { Restore(); }
        }
    }

    // lo.tooltips: the numbers a player reads on the hediffs are the settings.
    internal sealed class TooltipSuite : LOSuite
    {
        public override string Name => "lo.tooltips";
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            Save();
            try
            {
                Better();
                Set("healIntervalHours", 6f);
                Set("capConsciousness", 0.33f);
                Set("wearOffDays", 5f);
                foreach (var w in t.Frames(3)) yield return w;
                var p = NewPawn();
                Scar(p, Part(p, "Arm"), 5f);
                var high = GiveHigh(p);
                var c = HealComp(high);
                c.state.ticksToHeal = -1;
                LOHealEngine.TickInterval(p, LOHealSource.Drug, c.state, 1, "luciferium");
                t.Check(c.state.lastInterval == 15000, "6 h between heal events = 15000 ticks scheduled (" + c.state.lastInterval + ")");
                string tip = high.GetTooltip(p, false) ?? "";
                string next = "LO_TipNextHeal".Translate((c.state.ticksToHeal).ToStringTicksToPeriod().Named("TIME"));
                t.Check(tip.Contains(next), "tooltip shows the next heal event: " + next);
                t.Check(tip.Contains("LO_TipNextTarget".Translate(p.health.hediffSet.hediffs.First(h => h is Hediff_Injury).LabelCap.Named("HEDIFF")).Resolve()), "tooltip names the next target (the scar)");
                t.Check(tip.Contains((0.33f).ToStringPercent()), "tooltip shows consciousness +33 % from the setting");
                // wear-off: a pawn without addiction
                string wo = high.TryGetComp<HediffComp_LOWearOff>()?.CompTipStringExtra ?? "";
                t.Check(wo.Contains("5"), "wear-off tooltip uses the 5 days set (" + wo + ")");
                Set("wearOffDays", 0f);
                t.Check(Near(S.EffectiveWearOffDays, Mathf.Clamp(0.9f / 0.1f, 1f, 60f)), "wear-off 0 = automatic: as long as one dose lasts (" + S.EffectiveWearOffDays + " days)");
                // race mode line
                K.Current.SetSection(LOMod.SecRaces, true);
                LORaceModes.SetOverride(ThingDefOf.Human, LORaceMode.Vanilla);
                tip = LOHealEngine.Describe(p, LOHealSource.Drug, c.state) ?? "";
                t.Check(tip.Contains("LO_TipRaceVanilla".Translate(p.def.label.Named("RACE")).Resolve()), "with the race on vanilla healing the tooltip says so");
                LORaceModes.SetOverride(ThingDefOf.Human, null);
            }
            finally { LORaceModes.SetOverride(ThingDefOf.Human, null); Restore(); }
        }
    }

    // lo.races: per-race modes. Humanoid Alien Races has no 1.7 build in the local Workshop cache, so a race with its own body is
    // simulated with a test ThingDef (never registered) and the human race is switched through overrides for the engine path.
    internal sealed class RacesSuite : LOSuite
    {
        public override string Name => "lo.races";
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            Save();
            try
            {
                Better();
                K.Current.SetSection(LOMod.SecRaces, true);
                Set("instantCure", true);
                yield return 1;
                t.Note("Humanoid Alien Races active: " + KitHAR.Active + " (no 1.7 build in the cache: simulated race)");
                var otherBody = DefDatabase<BodyDef>.AllDefsListForReading.First(b => b != BodyDefOf.Human);
                var alien = new ThingDef { defName = "LO_TestAlienRace", label = "test alien", race = new RaceProperties { intelligence = Intelligence.Humanlike, body = otherBody } };
                var humanBodied = new ThingDef { defName = "LO_TestHumanBodied", label = "test humanoid", race = new RaceProperties { intelligence = Intelligence.Humanlike, body = BodyDefOf.Human } };
                t.Check(LORaceModes.DefaultModeFor(ThingDefOf.Human) == LORaceMode.Full, "humans: full");
                t.Check(LORaceModes.DefaultModeFor(humanBodied) == LORaceMode.Full, "a humanlike race with the human body: full");
                t.Check(LORaceModes.DefaultModeFor(alien) == LORaceMode.Full, "a humanlike race with its own body (" + otherBody.defName + "): full healing by default, as in 1.x");
                Set("alienHumanlikeMode", (float)(int)LORaceMode.Off);
                t.Check(LORaceModes.DefaultModeFor(alien) == LORaceMode.Off, "default for own-body races set to off: off");
                Set("alienHumanlikeMode", (float)(int)LORaceMode.Vanilla);
                t.Check(LORaceModes.DefaultModeFor(alien) == LORaceMode.Vanilla, "default for own-body races set to vanilla: vanilla");
                Set("alienRacesVanillaHealing", true);
                t.Check(LORaceModes.DefaultModeFor(humanBodied) == LORaceMode.Vanilla && LORaceModes.DefaultModeFor(ThingDefOf.Human) == LORaceMode.Full, "old switch: every non-human race vanilla, humans full");
                Set("alienRacesVanillaHealing", false);
                Set("alienHumanlikeMode", (float)(int)LORaceMode.Full);

                // engine path per mode (human race switched by override)
                var p = NewPawn();
                var c = HealComp(GiveHigh(p));
                var dem = Add(p, HediffDef.Named("Dementia"), Part(p, "Brain"), 0.4f);
                LORaceModes.SetOverride(ThingDefOf.Human, LORaceMode.Off);
                t.Check(LORaceModes.ModeFor(p) == LORaceMode.Off && LOMod.Extra.raceModeOverrides.ContainsKey("Human"), "override stored and read (Human → off)");
                Proc(p, c);
                t.Check(Has(p, dem), "off: no luciferium healing");
                LORaceModes.SetOverride(ThingDefOf.Human, LORaceMode.Vanilla);
                var back = Add(p, HediffDef.Named("BadBack"), Part(p, "Spine") ?? Part(p, "Torso"), 0.3f);
                var lost = Part(p, "Arm");
                Missing(p, lost, HediffDefOf.Cut);
                Proc(p, c);
                t.Check(Has(p, dem) != Has(p, back), "vanilla healing: exactly one random condition cured, as stock luciferium (dementia " + Has(p, dem) + ", bad back " + Has(p, back) + ")");
                t.Check(p.health.hediffSet.PartIsMissing(lost), "vanilla healing: no limb regrowth");
                if (Has(p, back)) p.health.RemoveHediff(back);
                if (!Has(p, dem)) dem = Add(p, HediffDef.Named("Dementia"), Part(p, "Brain"), 0.4f);
                t.Check(c.state.lastInterval >= 15 * 60000 && c.state.lastInterval <= 30 * 60000, "vanilla healing: next event in 15 to 30 days (" + (c.state.lastInterval / 60000f).ToString("0") + " d)");
                K.Current.SetSection(LOMod.SecRaces, false);
                t.Check(LORaceModes.ModeFor(p) == LORaceMode.Full, "alien races area off: every race heals like a human");
                Proc(p, c);
                t.Check(!Has(p, dem), "area off: full healing cures the dementia");
                K.Current.SetSection(LOMod.SecRaces, true);
                LORaceModes.SetOverride(ThingDefOf.Human, null);
                t.Check(LORaceModes.ModeFor(p) == LORaceMode.Full && !LOMod.Extra.raceModeOverrides.ContainsKey("Human"), "override removed: back to the default");
                t.Check(LORaceModes.ConfigurableRaces().Contains(ThingDefOf.Human), "the Races page lists humanlike races (" + LORaceModes.ConfigurableRaces().Count() + ")");
            }
            finally { LORaceModes.SetOverride(ThingDefOf.Human, null); Restore(); }
        }
    }

    // lo.scarless: parity with Luci Heals More for the vanilla scarless gene is off by default and works when switched on.
    internal sealed class ScarlessSuite : LOSuite
    {
        public override string Name => "lo.scarless";
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            t.Check(LOMod.Defaults["lo.scarlessUseEngine"] == 0f, "registered default: off");
            t.Check(!LOPresets.Cheat.ContainsKey("lo.scarlessUseEngine"), "no preset switches it on");
            if (!ModsConfig.BiotechActive) { t.Note("Biotech not active: rest skipped"); yield break; }
            Save();
            try
            {
                Set("scarlessUseEngine", false);
                yield return 1;
                LOGenes.Resolve();
                var p = NewPawn();
                if (p.genes == null || LOGenes.TotalHealing == null) { t.Check(false, "pawn has genes and TotalHealing exists"); yield break; }
                p.genes.AddGene(LOGenes.TotalHealing, true);
                LOGenes.SyncScarless(p);
                t.Check(!p.health.hediffSet.HasHediff(LOGenes.ScarlessHediff), "off: a scarless carrier gets no hidden heal hediff");
                Set("scarlessUseEngine", true);
                LOGenes.SyncScarless(p);
                t.Check(p.health.hediffSet.HasHediff(LOGenes.ScarlessHediff), "on: the hidden heal hediff is added");
                t.Check(LOHealEngine.HealSourceFor(p) == LOHealSource.ScarlessGene && LOHealEngine.IntervalFor(LOHealSource.ScarlessGene, S) == 60000, "it heals once a day by default");
                Set("scarlessUseEngine", false);
                LOGenes.SyncScarless(p);
                t.Check(!p.health.hediffSet.HasHediff(LOGenes.ScarlessHediff), "off again: removed");
            }
            finally { Restore(); }
        }
    }

    // lo.compat: the warning about the replaced Luciferium mods (one dialog, again only when the set changes, switchable).
    // The replaced mods cannot be loaded here (no 1.7 copies, and slot copies get renamed packageIds), so a known-mod entry
    // that matches an always-active packageId (Core) is added for the duration of the suite.
    internal sealed class CompatSuite : LOSuite
    {
        public override string Name => "lo.compat";
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            var list = DefDatabase<LOKnownModDef>.AllDefsListForReading;
            t.Check(list.Count(d => d.kind == LOKnownModKind.Replaced) == 3, "three replaced mods are known");
            t.Check(!LOCompat.Detected().Any(x => x.def.kind == LOKnownModKind.Replaced), "none of them is active in this run");
            var x0 = LOMod.Extra;
            string sig0 = x0.lastCompatWarningSignature;
            t.Check(!LOCompat.MaybeShowWarningDialog(), "no replaced mod: no dialog");
            var fake = new LOKnownModDef { defName = "LO_Known_TestFake", label = "test", kind = LOKnownModKind.Replaced, packageIds = new List<string> { "ludeon.rimworld" }, description = "test" };
            list.Add(fake);
            Save();
            try
            {
                Set("compatWarnings", false);
                yield return 1;
                t.Check(!LOCompat.MaybeShowWarningDialog(), "warnings off: no dialog");
                Set("compatWarnings", true);
                x0.lastCompatWarningSignature = "";
                int before = Find.WindowStack.Windows.Count(w => w is Dialog_MessageBox);
                t.Check(LOCompat.MaybeShowWarningDialog(), "a replaced mod is active: the dialog opens");
                var dlg = Find.WindowStack.Windows.OfType<Dialog_MessageBox>().LastOrDefault();
                t.Check(dlg != null && Find.WindowStack.Windows.Count(w => w is Dialog_MessageBox) == before + 1 && dlg.text.ToString().Contains("Core"), "the dialog names the mod (" + (dlg?.text.ToString().Split('\n').FirstOrDefault() ?? "") + ")");
                dlg?.Close(false);
                t.Check(!LOCompat.MaybeShowWarningDialog(), "same set of mods: not shown again (signature " + x0.lastCompatWarningSignature + ")");
                t.Check(LODiagnostics.ReportLines().Any(l => l.Contains("[Replaced]")), "the diagnosis report lists it as replaced");
            }
            finally
            {
                list.Remove(fake);
                x0.lastCompatWarningSignature = sig0;
                Restore();
                foreach (var w in Find.WindowStack.Windows.OfType<Dialog_MessageBox>().ToList()) w.Close(false);
            }
        }
    }
}
#endif
