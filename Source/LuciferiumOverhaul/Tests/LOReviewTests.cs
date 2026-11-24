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
                foreach (var w in Frames(3)) yield return w;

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

                // Review #12: percent sliders rounded to whole percents on every drawn frame; every value of ours must sit on its step.
                var bad = new List<string>();
                foreach (var kv in LOMod.PctSteps)
                {
                    var vals = new List<(string where, float v)> { ("default", LOMod.Defaults[kv.Key]) };
                    foreach (var (id, pv) in new[] { ("vanilla", LOPresets.Vanilla), ("better", LOPresets.Better), ("crazy", LOPresets.Crazy), ("cheat", LOPresets.Cheat) })
                        if (pv.TryGetValue(kv.Key, out var x)) vals.Add((id, x));
                    foreach (var (where, v) in vals)
                    {
                        float rounded = Mathf.RoundToInt(v / kv.Value) * kv.Value;
                        if (Mathf.Abs(rounded - v) > 1e-6f) bad.Add(kv.Key + " " + where + " " + v);
                    }
                }
                t.Check(bad.Count == 0 && LOMod.PctSteps.Count >= 10, "#12 every percent default and preset value survives the slider's rounding (" + LOMod.PctSteps.Count + " settings" + (bad.Count > 0 ? "; off: " + string.Join(", ", bad) : "") + ")");
                t.Check(Near(S.healMeanPercent, LOMod.HealMeanDefault) && MatchingPreset() == "better", "#12 Better heals " + S.healMeanPercent.ToStringPercent("0.##") + " per event and still reads as Better");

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
                foreach (var w in Frames(3)) yield return w;
                string t1 = LOGenes.Host.DescriptionFull.StripTags();
                LODefApplier.ApplyAll();
                string t2 = LOGenes.Host.DescriptionFull.StripTags();
                LODefApplier.ApplyAll();
                string t3 = LOGenes.Host.DescriptionFull.StripTags();
                t.Check(t1 == t2 && t2 == t3, "#16 vanilla cadence: the host text is the same after three applies");
                Set("useRandomVanillaInterval", false);
                foreach (var w in Frames(3)) yield return w;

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
                foreach (var w in Frames(3)) yield return w;
                yield return 600;
                t.Check(Dependency(d) == null, "#8 genes off and stopping: the dependency is inactive");
                K.Current.SetSection(LOMod.SecGenes, true);
                Set("offStopsAll", false);
                foreach (var w in Frames(3)) yield return w;
                yield return 600;
                var dep = Dependency(d);
                t.Check(dep != null && dep.Severity < 5.6f, "#8 genes on again: the dependency is back (severity " + (dep?.Severity ?? -1f).ToString("0.00") + ")");
            }
            finally { LORaceModes.SetOverride(ThingDefOf.Human, null); Restore(); }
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
            string pitch = K.Info.FirstStartPitch ?? "";
            string want = "LO_FirstStartPitch".Translate();
            t.Check(pitch == want, "#4 the welcome text is in the game language (" + LanguageDatabase.activeLanguage.folderName + "): " + pitch);
            t.Check(!pitch.ToLowerInvariant().Contains("below") && !pitch.Contains("unten"), "#4 the text does not point at buttons the About page does not have");

            // Review #13/#14/#10/#15: descriptions that said something untrue.
            t.Check(!((string)Tr("LO.Preset.crazy.Desc")).Contains("10"), "#13 the Crazy preset no longer says 10 days (" + (0.85f / LOPresets.Crazy["lo.regrowPercentPerDay"]).ToString("0.#") + " days)");
            string mood = Tr("LO.Section.mood.Desc");
            t.Check(!mood.Contains("exactly like vanilla") && !mood.Contains("genau wie in Vanilla"), "#14 the mood section no longer claims the drug is vanilla when it is off");
            string old = Tr("LO.Setting.lo.alienRacesVanillaHealing.Desc");
            t.Check(!old.Contains("whatever the list says") && !old.Contains("egal was die Liste sagt"), "#10 the old alien switch tells that hand-set races win");

            // the welcome card itself, for the screenshot (FW-REQUEST #9: opened through reflection, test only)
            var type = typeof(KitMod).Assembly.GetType("JBFramework.KitFirstStartCard");
            var open = type?.GetMethod("OpenNow", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            object dlg = null;
            try { dlg = open?.Invoke(null, new object[] { K }); } catch (Exception e) { t.Note("welcome card did not open: " + e.Message); }
            if (dlg is Window win0) win0.forcePause = false;
            foreach (var w in Frames(6)) yield return w;
            LOShots.Shot(t, "welcome_card");
            foreach (var w in Frames(2)) yield return w;
            (dlg as Window)?.Close(false);
            t.Check(dlg != null, "the welcome card opens (screenshot lo_welcome_card)");
        }
    }

    // lo.saveprep.removal (explicit; runs after lo.saveprep, before "jbmod removal"): the "Prepare for removal" steps of the regrowth, genes and
    // precepts sections leave nothing of ours in the save, then it is saved as lo_prepped for the removal run.
    internal sealed class RemovePrepSuite : LOPreceptSuite
    {
        public override string Name => "lo.saveprep.removal";
        public override int MaxTicks => 3000;
        public override bool ExplicitOnly => true;

        public override IEnumerable<int> Run(TestContext t)
        {
            yield return 1;
            var report = new List<string>();
            LORemoval.Regrowth(report);
            LORemoval.Genes(report);
            LORemoval.Ideology(report);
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
            GameDataSaveLoader.SaveGame("lo_prepped");
            yield return 60;
            t.Check(true, "saved as lo_prepped");
        }
    }
}
#endif
