#if JB_TESTS
// Regression suites for the defects the independent review of 24.11.2026 found (and the exploits found while fixing them).
// Each check would have failed before its fix.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using JBFramework;
using JBFramework.Testing;
using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul.Tests
{
    // lo.review.engine: heal engine, regrowth, gene mechanics.
    internal sealed class ReviewEngineSuite : LOGeneSuite
    {
        public override string Name => "lo.review.engine";
        public override int MaxTicks => 20000;

        public override IEnumerable<int> Run(TestContext t)
        {
            // Review #12, live: kit.window (alphabetically earlier) drew every page of this save; the old slider rounding had set the
            // heal share to 1 % there. Nothing resets it between suites, so it must still be the default here.
            float share = K.Get("lo.healMeanPercent");
            t.Check(Near(share, LOMod.HealMeanDefault, 1e-6f), "#12 after the settings pages were drawn the heal share is still " + LOMod.HealMeanDefault.ToStringPercent("0.##") + " (" + share.ToStringPercent("0.###") + ")");
            Save();
            try
            {
                Better();
                foreach (var w in t.Frames(3)) yield return w;

                // Review #7: "vanilla healing" races used vanilla's random cure, which picks our regrowing limb (whole at once).
                var p = NewPawn();
                var arm = Part(p, "Arm");
                Missing(p, arm, HediffDefOf.Cut);
                var comp = HealComp(GiveHigh(p));
                for (int i = 0; i < 5 && !p.health.hediffSet.HasHediff(LOApi.RegrowingDef); i++) Proc(p, comp);
                var rg = p.health.hediffSet.GetFirstHediffOfDef(LOApi.RegrowingDef);
                t.Check(rg != null && rg.IsPermanent(), "an arm is regrowing (its hediff counts as permanent)");
                bool picked = false;
                for (int i = 0; i < 50; i++) if (LOHealEngine.VanillaPick(p, S) == rg) picked = true;
                t.Check(!picked, "#7 the vanilla-healing pick never takes the regrowing limb (50 draws)");
                LORaceModes.SetOverride(ThingDefOf.Human, LORaceMode.Vanilla);
                for (int i = 0; i < 5; i++) Proc(p, comp);
                t.Check(Has(p, rg), "#7 five vanilla-mode heal events on a human set to vanilla healing: the arm is still regrowing");
                LORaceModes.SetOverride(ThingDefOf.Human, null);

                // Exploit: curing the regrowing hediff by item or biosculpter handed out the whole limb (28 days for one cycle).
                t.Check(!LOApi.RegrowingDef.everCurableByItem, "exploit: the regrowing limb is not curable by items or the biosculpter");
                HealthUtility.FixWorstHealthCondition(p);
                t.Check(Has(p, rg), "exploit: a healer mech serum on a pawn whose only condition is the regrowing arm leaves the arm regrowing");

                t.Check(Near(S.healMeanPercent, LOMod.HealMeanDefault) && MatchingPreset() == "better", "#12 Better heals " + S.healMeanPercent.ToStringPercent("0.###") + " per event (1/150, as 1.x) and reads as Better");

                // Review #10/#6: alien default and the old switch.
                var alien = new ThingDef { defName = "LO_TestAlienRace2", label = "test alien", race = new RaceProperties { intelligence = Intelligence.Humanlike, body = DefDatabase<BodyDef>.AllDefsListForReading.First(b => b != BodyDefOf.Human) } };
                t.Check(LORaceModes.DefaultModeFor(alien) == LORaceMode.Full, "#6 races with their own body heal fully by default (as in 1.x)");

                if (!ModsConfig.BiotechActive) { t.Note("Biotech not active: gene checks skipped"); yield break; }
                LOGenes.Resolve();

                // Review #2: the host line says how much one event heals; one event heals about that share.
                string hostTxt = LOGenes.Host.DescriptionFull.StripTags();
                string pct = S.healMeanPercent.ToStringPercent("0.##");
                t.Check(hostTxt.Contains(pct), "#2 host gene text names the share one heal event restores (" + pct + "): " + hostTxt.Replace("\n", " / "));
                var h = NewPawnWith(LOGenes.Host);
                var harm = Part(h, "Arm");
                var scar = Scar(h, harm, 8f);
                var hc = h.health.hediffSet.GetFirstHediffOfDef(LOGenes.HostHediff)?.TryGetComp<HediffComp_LOHeal>();
                if (hc != null)
                {
                    float before = scar.Severity;
                    hc.state.ticksToHeal = 1;
                    LOHealEngine.TickInterval(h, hc.Source, hc.state, 1, "host");
                    float healed = before - (Has(h, scar) ? scar.Severity : 0f);
                    float maxHp = harm.def.GetMaxHealth(h);
                    t.Check(healed > 0f && healed < maxHp * S.healMeanPercent * 4f, "#2 one host heal event healed " + healed.ToString("0.00") + " HP (text: about " + pct + " of " + maxHp + " HP)");
                }
                else t.Check(false, "#2 host pawn has its heal comp");

                // Review #3: regeneration promised "full luciferium strength"; it heals as often as the drug, buffs stay at host level.
                string regenTxt = LOGenes.Regen.DescriptionFull.StripTags();
                var st = LOGenes.HostHediff.stages;
                t.Check(!regenTxt.Contains("full luciferium strength") && regenTxt.Contains((S.hostGenePowerPercent / 100f).ToStringPercent()),
                    "#3 regeneration text no longer promises full strength and names the host-level buffs");
                t.Check(Near(Cap(st[1], "Consciousness"), Cap(st[0], "Consciousness")), "#3 regenerating stage buffs = host buffs (" + Cap(st[1], "Consciousness") + ")");

                // Review #16: with the vanilla cadence the host text showed a random interval each time defs were applied.
                Set("useRandomVanillaInterval", true);
                foreach (var w in t.Frames(3)) yield return w;
                string t1 = LOGenes.Host.DescriptionFull.StripTags();
                LODefApplier.ApplyAll();
                string t2 = LOGenes.Host.DescriptionFull.StripTags();
                LODefApplier.ApplyAll();
                string t3 = LOGenes.Host.DescriptionFull.StripTags();
                t.Check(t1 == t2 && t2 == t3, "#16 vanilla cadence: the host text is the same after three applies");
                Set("useRandomVanillaInterval", false);
                foreach (var w in t.Frames(3)) yield return w;

                // Exploit: the regeneration gene without the host gene (host extracted) kept regenerating and saved its metabolism.
                var r = NewPawnWith(LOGenes.Regen);
                LOGenes.Sync(r);
                t.Check(!r.health.hediffSet.HasHediff(LOGenes.HostHediff) && !LOGenes.RegenActive(r) && LOHealEngine.HealSourceFor(r) == null,
                    "exploit: regeneration without the host gene does nothing");
                var hr = NewPawnWith(LOGenes.Host, LOGenes.Regen);
                var hrh = hr.health.hediffSet.GetFirstHediffOfDef(LOGenes.HostHediff);
                t.Check(hrh != null && Near(hrh.Severity, LOGenes.RegenSeverity), "host + regeneration: regenerating mechanites");
                hr.genes.RemoveGene(hr.genes.GetGene(LOGenes.Host));
                t.Check(!hr.health.hediffSet.HasHediff(LOGenes.HostHediff), "exploit: host gene extracted: the mechanites are gone although regeneration stays");

                // Review #9: a ghoul made mid-regrowth kept a whole arm.
                if (ModsConfig.AnomalyActive)
                {
                    var g = NewPawn();
                    var garm = Part(g, "Arm");
                    Missing(g, garm, HediffDefOf.Cut);
                    var gc = HealComp(GiveHigh(g));
                    for (int i = 0; i < 5 && !g.health.hediffSet.HasHediff(LOApi.RegrowingDef); i++) Proc(g, gc);
                    t.Check(g.health.hediffSet.HasHediff(LOApi.RegrowingDef), "an arm regrows on the future ghoul");
                    MutantUtility.SetPawnAsMutantInstantly(g, MutantDefOf.Ghoul);
                    yield return 60;
                    t.Check(g.health.hediffSet.PartIsMissing(garm) && !g.health.hediffSet.HasHediff(LOApi.RegrowingDef),
                        "#9 ghoul conversion mid-regrowth: the arm is missing again (hp " + g.health.hediffSet.GetPartHealth(garm) + ")");
                    // a regrowing leg: the ghoul restores legs anyway
                    var g2 = NewPawn();
                    var leg = Part(g2, "Leg");
                    Missing(g2, leg, HediffDefOf.Cut);
                    var gc2 = HealComp(GiveHigh(g2));
                    for (int i = 0; i < 5 && !g2.health.hediffSet.HasHediff(LOApi.RegrowingDef); i++) Proc(g2, gc2);
                    MutantUtility.SetPawnAsMutantInstantly(g2, MutantDefOf.Ghoul);
                    yield return 60;
                    bool restoreLegs = MutantDefOf.Ghoul.restoreLegs;
                    t.Check(g2.health.hediffSet.PartIsMissing(leg) != restoreLegs, "#9 a regrowing leg follows the ghoul's own leg rule (restoreLegs " + restoreLegs + ")");
                }

                // Review #8: genes area off (with "switched-off areas also stop working") and on again lost the dependency for good.
                var d = NewPawnWith(LOGenes.Dependency);
                GenSpawn.Spawn(d, t.FreeCellNearCenter(), t.Map);
                t.Check(Dependency(d) != null, "#8 dependency hediff present");
                Set("offStopsAll", true);
                K.Current.SetSection(LOMod.SecGenes, false);
                foreach (var w in t.Frames(3)) yield return w;
                yield return 600;
                t.Check(Dependency(d) == null, "#8 genes off and stopping: the dependency is inactive");
                K.Current.SetSection(LOMod.SecGenes, true);
                Set("offStopsAll", false);
                foreach (var w in t.Frames(3)) yield return w;
                yield return 600;
                var dep = Dependency(d);
                t.Check(dep != null && dep.Severity < 5.6f, "#8 genes on again: the dependency is back (severity " + (dep?.Severity ?? -1f).ToString("0.00") + ")");
            }
            finally { LORaceModes.SetOverride(ThingDefOf.Human, null); Restore(); }
        }
    }

    // lo.review.pages: looking at the settings never changes them. For every preset (and one Custom profile with awkward values) the
    // settings window is opened on every page at 1280x720 and 1920x1080; afterwards every value, every section switch and the
    // preset name are exactly what they were (review #12: the old percent slider wrote 0.67 % → 1 % just by being drawn).
    internal sealed class ReviewPagesSuite : LOSuite
    {
        public override string Name => "lo.review.pages";
        public override int MaxTicks => 400000;

        private static readonly string[] Pages =
        {
            "overview", "general", "section:mood", "section:healing", "section:regrowth", "section:genes", "section:ideology",
            "section:races", "page:mods", "page:perf", "compat", "diagnosis", "about",
        };
        private static readonly string[] Sections = { LOMod.SecMood, LOMod.SecHealing, LOMod.SecRegrowth, LOMod.SecGenes, LOMod.SecIdeology, LOMod.SecRaces };

        private Dictionary<string, float> Snapshot()
        {
            var d = new Dictionary<string, float>();
            foreach (var key in LOMod.Keys) d[key] = K.Current.Get(key);
            foreach (var sec in Sections) d["section:" + sec] = K.Current.SectionOn(sec) ? 1f : 0f;
            return d;
        }

        public override IEnumerable<int> Run(TestContext t)
        {
            int mark = t.Mark();
            Save();
            try
            {
                var profiles = new List<(string id, Action set)>
                {
                    ("vanilla", () => K.ApplyPreset("vanilla")), ("better", () => K.ApplyPreset("better")),
                    ("crazy", () => K.ApplyPreset("crazy")), ("cheat", () => K.ApplyPreset("cheat")),
                    // Custom: values no slider can show exactly
                    ("custom", () => { K.ApplyPreset("better"); K.Set("lo.healMeanPercent", 0.006667f); K.Set("lo.painFactor", 1f / 3f);
                                       K.Set("lo.needFallPerDay", 0.0333f); K.Set("lo.healIntervalHours", 7.777f); K.Set("lo.moodOffset", 17f); }),
                };
                foreach (var (id, set) in profiles)
                {
                    set();
                    foreach (var w in t.Frames(3)) yield return w;   // the change is delivered and applied
                    var before = Snapshot();
                    string presetBefore = MatchingPreset();
                    int pages = 0;
                    foreach (int h in new[] { 720, 1080 })
                    {
                        using (t.ScreenHeight(h))
                        {
                            foreach (var w in t.Frames(2)) yield return w;
                            foreach (var page in Pages)
                            {
                                K.OpenSettings(page);
                                var win = Find.WindowStack.Windows.OfType<RimWorld.Dialog_ModSettings>().LastOrDefault();
                                t.KeepOpen(win);
                                foreach (var w in t.Frames(3)) yield return w;
                                if (h == 720 && id == "custom") t.Shot(LOShot("pages_" + page.Replace(':', '_')));
                                win?.Close(false);
                                foreach (var w in t.Frames(1)) yield return w;
                                if (win != null) pages++;
                            }
                        }
                    }
                    var after = Snapshot();
                    var changed = before.Where(kv => !after.TryGetValue(kv.Key, out var v) || v != kv.Value)
                                        .Select(kv => kv.Key + " " + kv.Value.ToString("R") + " → " + (after.TryGetValue(kv.Key, out var v2) ? v2.ToString("R") : "?")).ToList();
                    t.Check(pages == Pages.Length * 2, id + ": the settings window opened on every page at both screen sizes (" + pages + ")");
                    t.Check(changed.Count == 0, id + ": every value and section switch is unchanged after drawing every page (" + before.Count + " values" + (changed.Count > 0 ? "; changed: " + string.Join(", ", changed) : "") + ")");
                    t.Check(MatchingPreset() == presetBefore && presetBefore == id, id + ": the preset still reads " + presetBefore + " (now " + MatchingPreset() + ")");
                }
                t.Check(Near(K.Get("lo.healMeanPercent"), 0.006667f, 1e-7f), "the heal share 0.6667 % survived (" + K.Get("lo.healMeanPercent").ToString("R") + ")");
                t.CheckNoRedErrors(mark, "drawing every page of every preset: no red error of ours");
            }
            finally { Restore(); }
        }
    }

    // lo.genes.stock: genepacks in real trader stock (orbital, caravan and settlement traders that sell genepacks) follow the genepack
    // switch: on, our genes turn up now and then; off, never. The traders' own pawns never carry our genes.
    internal sealed class GeneStockSuite : LOGeneSuite
    {
        public override string Name => "lo.genes.stock";
        public override int MaxTicks => 6000;

        private static (int packs, int hits) Stock(List<TraderKindDef> kinds, Faction faction, int wantPacks, bool stopAtHit, HashSet<GeneDef> ours)
        {
            int packs = 0, hits = 0, rounds = 0;
            var tile = Find.AnyPlayerHomeMap?.Tile ?? RimWorld.Planet.PlanetTile.Invalid;
            while (packs < wantPacks && rounds++ < 4000 && !(stopAtHit && hits > 0))
                foreach (var tk in kinds)
                    foreach (var sg in tk.stockGenerators)
                    {
                        if (!sg.HandlesThingDef(ThingDefOf.Genepack)) continue;
                        foreach (var th in sg.GenerateThings(tile, faction))
                        {
                            if (th is Genepack gp)
                            {
                                packs++;
                                if (gp.GeneSet?.GenesListForReading.Any(ours.Contains) == true) hits++;
                            }
                            th.Destroy();
                        }
                    }
            return (packs, hits);
        }

        public override IEnumerable<int> Run(TestContext t)
        {
            if (!ModsConfig.BiotechActive) { t.Note("Biotech not active: no genepacks"); yield break; }
            Save();
            try
            {
                Better();
                foreach (var w in t.Frames(3)) yield return w;
                LOGenes.Resolve();
                var ours = OurGenes.Select(n => DefDatabase<GeneDef>.GetNamed(n)).ToHashSet();
                var kinds = DefDatabase<TraderKindDef>.AllDefs.Where(k => k.stockGenerators != null && k.stockGenerators.Any(g => g.HandlesThingDef(ThingDefOf.Genepack))).ToList();
                t.Check(kinds.Count > 0, kinds.Count + " trader kinds sell genepacks: " + string.Join(", ", kinds.Select(k => k.defName)));
                var faction = Find.FactionManager.AllFactions.FirstOrDefault(f => !f.IsPlayer && f.def.humanlikeFaction && !f.Hidden);
                var (packs, hits) = Stock(kinds, faction, 4000, true, ours);
                t.Check(hits > 0, "default (genepacks on): trader stock carries one of our genes now and then (" + hits + " in " + packs + " stocked genepacks)");
                Set("genesInGenepacks", false);
                foreach (var w in t.Frames(3)) yield return w;
                (packs, hits) = Stock(kinds, faction, 800, false, ours);
                t.Check(packs >= 800 && hits == 0, "genepacks switched off: " + packs + " stocked genepacks, none with our genes");
                Set("genesInGenepacks", true);
                foreach (var w in t.Frames(3)) yield return w;

                // the traders themselves (caravan pawns of every trading faction): never ours
                int pawns = 0, bad = 0;
                foreach (var f in Find.FactionManager.AllFactions.Where(f => !f.IsPlayer && f.def.humanlikeFaction && f.def.caravanTraderKinds != null && f.def.caravanTraderKinds.Count > 0))
                {
                    var kind = f.def.basicMemberKind ?? PawnKindDefOf.Villager;
                    for (int i = 0; i < 25; i++)
                    {
                        Pawn p = null;
                        try { p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, f, forceGenerateNewPawn: true, canGeneratePawnRelations: false)); }
                        catch (Exception e) { t.Note("could not generate " + kind.defName + ": " + e.Message); break; }
                        pawns++;
                        if (p.genes != null && (p.genes.GenesListForReading.Any(g => ours.Contains(g.def)) || p.genes.Xenotype == LOGenes.Luciferian)) bad++;
                        try { p.Destroy(); } catch { }
                    }
                }
                t.Check(pawns >= 25 && bad == 0, pawns + " trader faction pawns: none carries our genes or is a Luciferian");
            }
            finally { Restore(); }
        }
    }

    // lo.biosculpter: the Ideology biosculpter's healing cycles (medic and regeneration) on a pawn whose arm is regrowing: the cycle heals
    // what vanilla heals (a fresh cut, a scar with regeneration), the regrowing arm keeps regrowing (no whole limb for one cycle).
    internal sealed class BiosculpterSuite : LOGeneSuite
    {
        public override string Name => "lo.biosculpter";
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            if (!ModsConfig.IdeologyActive || ThingDefOf.BiosculpterPod == null) { t.Note("Ideology not active: no biosculpter"); yield break; }
            Save();
            try
            {
                Better();
                foreach (var w in t.Frames(3)) yield return w;
                var pod = ThingMaker.MakeThing(ThingDefOf.BiosculpterPod, GenStuff.DefaultStuffFor(ThingDefOf.BiosculpterPod)) as ThingWithComps;
                var cycles = pod?.AllComps.OfType<CompBiosculpterPod_HealingCycle>().ToList() ?? new List<CompBiosculpterPod_HealingCycle>();
                t.Check(cycles.Count >= 2, "the pod has " + cycles.Count + " healing cycles (" + string.Join(", ", cycles.Select(c => c.GetType().Name)) + ")");
                foreach (var cycle in cycles)
                {
                    var p = NewPawn();
                    GenSpawn.Spawn(p, t.FreeCellNearCenter(), t.Map);
                    var arm = Part(p, "Arm");
                    Missing(p, arm, HediffDefOf.Cut);
                    var comp = HealComp(GiveHigh(p));
                    for (int i = 0; i < 5 && !p.health.hediffSet.HasHediff(LOApi.RegrowingDef); i++) Proc(p, comp);
                    var rg = p.health.hediffSet.GetFirstHediffOfDef(LOApi.RegrowingDef);
                    var otherLeg = p.RaceProps.body.AllParts.First(x => x.def.defName == "Leg");
                    var fresh = (Hediff_Injury)HediffMaker.MakeHediff(HediffDefOf.Cut, p, otherLeg);
                    fresh.Severity = 2f; p.health.AddHediff(fresh, otherLeg);
                    float sev = rg?.Severity ?? -1f;
                    cycle.CycleCompleted(p);
                    var after = p.health.hediffSet.GetFirstHediffOfDef(LOApi.RegrowingDef);
                    t.Check(rg != null && after == rg && Mathf.Abs(after.Severity - sev) < 0.001f && p.health.hediffSet.PartIsMissing(arm) == false,
                        cycle.GetType().Name + ": the arm is still regrowing after the cycle (missing HP " + sev.ToString("0.0") + " → " + (after?.Severity ?? -1f).ToString("0.0") + ")");
                    t.Check(!p.health.hediffSet.hediffs.Contains(fresh), cycle.GetType().Name + ": the cycle still heals what vanilla heals (a fresh cut on the leg)");
                    for (int i = 0; i < 3; i++) Proc(p, comp);
                    t.Check(p.health.hediffSet.HasHediff(LOApi.RegrowingDef) || !p.health.hediffSet.PartIsMissing(arm), cycle.GetType().Name + ": regrowth goes on after the cycle");
                    p.DeSpawn();
                }
                pod?.Destroy();
            }
            finally { Restore(); }
        }
    }

    // lo.compat.hbg2 (explicit; run with Hospital Beds Gen 2 as an extra mod): the beds see that luciferium or the mechanite genes
    // already heal a pawn (HBG2Core.ExternalPermanentHealerActive), so the same scar is not cured twice; our compat entry is healthy.
    internal sealed class Hbg2Suite : LOGeneSuite
    {
        public override string Name => "lo.compat.hbg2";
        public override int MaxTicks => 3000;
        public override bool ExplicitOnly => true;

        public override IEnumerable<int> Run(TestContext t)
        {
            bool active = KitDetect.IsActive("juliusberger.hospitalbedsgen2");
            t.Check(active, "Hospital Beds Gen 2 is active in this run");
            if (!active) yield break;
            var m = GenTypes.GetTypeInAnyAssembly("HospitalBedsGen2.HBG2Core")?.GetMethod("ExternalPermanentHealerActive", BindingFlags.Public | BindingFlags.Static);
            t.Check(m != null, "HBG2Core.ExternalPermanentHealerActive exists");
            if (m == null) yield break;
            Save();
            try
            {
                Better();
                foreach (var w in t.Frames(3)) yield return w;
                bool Ext(Pawn p) => (bool)m.Invoke(null, new object[] { p });
                var plain = NewPawn();
                t.Check(!Ext(plain), "a pawn without luciferium: the beds heal it themselves");
                var user = NewPawn(); GiveHigh(user);
                t.Check(Ext(user), "a pawn on luciferium: the beds leave its scars to the mechanites");
                if (ModsConfig.BiotechActive)
                {
                    LOGenes.Resolve();
                    var host = NewPawnWith(LOGenes.Host);
                    GenSpawn.Spawn(host, t.FreeCellNearCenter(), t.Map);
                    yield return 300;
                    t.Check(host.health.hediffSet.HasHediff(LOGenes.HostHediff) && Ext(host), "a mechanite host carrier: its native mechanites count as the healer too");
                    host.DeSpawn();
                }
            }
            finally { Restore(); }
        }
    }

    // lo.review.ui: texts a new player reads first (welcome card, About page, settings descriptions).
    internal sealed class ReviewUiSuite : LOSuite
    {
        public override string Name => "lo.review.ui";

        private static string Tr(string key) => key.CanTranslate() ? key.Translate().ToString() : "";
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            // Review #4: the welcome card and the About page showed the English pitch; the About page said "Pick a start below".
            // The framework draws the translation of LO.FirstStartPitch (card and About page), with KitInfo.FirstStartPitch as the fallback.
            string pitch = "LO.FirstStartPitch".CanTranslate() ? "LO.FirstStartPitch".Translate().ToString() : K.Info.FirstStartPitch ?? "";
            bool german = LanguageDatabase.activeLanguage.folderName.StartsWith("German");
            t.Check("LO.FirstStartPitch".CanTranslate() && (!german || pitch != LOMod.PitchEn), "#4 the welcome text is in the game language (" + LanguageDatabase.activeLanguage.folderName + "): " + pitch);
            t.Check(!pitch.ToLowerInvariant().Contains("below") && !pitch.Contains("unten"), "#4 the text does not point at buttons the About page does not have");

            // Review #13/#14/#10/#15: descriptions that said something untrue.
            t.Check(!((string)Tr("LO.Preset.crazy.Desc")).Contains("10"), "#13 the Crazy preset no longer says 10 days (" + (0.85f / LOPresets.Crazy["lo.regrowPercentPerDay"]).ToString("0.#") + " days)");
            string mood = Tr("LO.Section.mood.Desc");
            t.Check(!mood.Contains("exactly like vanilla") && !mood.Contains("genau wie in Vanilla"), "#14 the mood section no longer claims the drug is vanilla when it is off");
            string old = Tr("LO.Setting.lo.alienRacesVanillaHealing.Desc");
            t.Check(!old.Contains("whatever the list says") && !old.Contains("egal was die Liste sagt"), "#10 the old alien switch tells that hand-set races win");

            // the welcome card itself, for the screenshot
            var dlg = t.OpenWelcomeCard();
            foreach (var w in t.Frames(6)) yield return w;
            t.Shot(LOShot("welcome_card"));
            foreach (var w in t.Frames(2)) yield return w;
            dlg?.Close(false);
            t.Check(dlg != null, "the welcome card opens (screenshot lo_welcome_card)");
        }
    }

    // lo.saveprep.removal (explicit; runs after lo.saveprep, before "jbmod removal"): the "Prepare for removal" steps of the regrowth, genes and
    // precepts sections leave nothing of ours in the save; kit.saveload saves it next for the removal run.
    internal sealed class RemovePrepSuite : LOPreceptSuite
    {
        public override string Name => "lo.saveprep.removal";
        public override int MaxTicks => 3000;
        public override bool ExplicitOnly => true;

        public override IEnumerable<int> Run(TestContext t)
        {
            yield return 1;
            // the same steps the "Prepare for removal" buttons run, without their dialogs
            var report = new List<string>();
            report.AddRange(K.PrepareRemoval(LOMod.SecRegrowth));
            if (ModsConfig.BiotechActive) report.AddRange(K.PrepareRemoval(LOMod.SecGenes));
            if (ModsConfig.IdeologyActive) report.AddRange(K.PrepareRemoval(LOMod.SecIdeology));
            foreach (var l in report) t.Note("prepare removal: " + l);
            var pawns = PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.ToList();
            t.Check(!pawns.Any(p => p.health?.hediffSet?.hediffs.Any(h => h is Hediff_LORegrowing || h is Hediff_LOMechanites || h is Hediff_LOScarless) == true), "no regrowing limb or mechanite hediff of ours left on any pawn");
            if (ModsConfig.BiotechActive)
                t.Check(!pawns.Any(p => p.genes != null && (p.genes.GenesListForReading.Any(g => g.def.defName.StartsWith("LO_")) || p.genes.Xenotype?.defName == "LO_Luciferian")), "no gene or xenotype of ours left on any pawn");
            if (ModsConfig.IdeologyActive)
                t.Check(!Find.IdeoManager.IdeosListForReading.Any(i => i.PreceptsListForReading.Any(x => x.def.defName.StartsWith("LO_"))), "no precept of ours left in any ideoligion");
            var again = new List<string>();
            LORemoval.Regrowth(again); LORemoval.Genes(again); LORemoval.Ideology(again);
            t.Note("second run: " + string.Join(" | ", again));
            FeedColony(t);
            // kit.saveload runs next (jbmod removal <label> --build lo.saveprep,lo.saveprep.removal) and saves this colony
        }
    }
}
#endif
