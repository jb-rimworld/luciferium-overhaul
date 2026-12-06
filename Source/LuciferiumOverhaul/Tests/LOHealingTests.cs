#if JB_TESTS
// lo.healing: the second heal lane (2.1). A Luciferium-dosed pawn with gut worms, muscle parasites, flu and scars: the short-lived
// conditions go within the heal events, scars keep their own cadence, anesthesia and addictions are never touched, and every
// setting (cureDiseases/Parasites/Chronic/Modded/Substances) and preset value does what it says.
// Run: JBFramework/tools/jbmod LuciferiumOverhaul test lo.healing
using System.Collections.Generic;
using System.Linq;
using JBFramework;
using JBFramework.Testing;
using RimWorld;
using Verse;

namespace LuciferiumOverhaul.Tests
{
    internal sealed class HealingLanesSuite : LOSuite
    {
        public override string Name => "lo.healing";
        public override int MaxTicks => 6000;

        private static HediffDef D(string n) => DefDatabase<HediffDef>.GetNamedSilentFail(n);

        public override IEnumerable<int> Run(TestContext t)
        {
            Save();
            try
            {
                Better();
                yield return 1;
                t.Check(MatchingPreset() == "better", "the window shows Better (" + MatchingPreset() + ")");
                t.Check(S.cureDiseases && S.cureParasites && !S.cureChronic && S.cureModded && !S.cureSubstances, "Better: diseases, parasites and modded on; surgery-only and substances off");
                Set("instantCure", true); Set("preferSevereFirst", true); Set("freezeChronicProgress", false);
                Set("cureAddictions", false); Set("reduceAge", false); Set("increaseAge", false);
                K.Current.SetSection(LOMod.SecRegrowth, false);
                K.Current.SetSection(LOMod.SecHealing, true);
                yield return 1;

                var gut = D("GutWorms"); var muscle = D("MuscleParasites"); var flu = D("Flu"); var anest = D("Anesthetic");
                var addict = D("PsychiteAddiction"); var heartDef = D("HeartAttack"); var savantDef = D("TraumaSavant");
                t.Check(gut != null && muscle != null && flu != null && anest != null && addict != null && heartDef != null, "the vanilla defs exist");
                t.Check(KitHealth.Kind(gut) == KitHealKind.Parasite && KitHealth.Kind(muscle) == KitHealKind.Parasite, "framework: gut worms and muscle parasites are parasites");
                t.Check(KitHealth.Kind(flu) == KitHealKind.Disease, "framework: flu is a disease");
                t.Check(KitHealth.Kind(anest) == KitHealKind.None && KitHealth.Kind(addict) == KitHealKind.Excluded, "framework: anesthetic is no condition, an addiction is excluded");

                // defaults are the Better preset, and the preset table carries the five new values
                foreach (var k in new[] { "cureDiseases", "cureParasites", "cureChronic", "cureModded", "cureSubstances" })
                    t.Check(LOMod.Keys.Contains("lo." + k), "setting lo." + k + " is registered");

                // ---- (1) one heal event, cure at once: everything short-lived goes, one scar goes, the rest stays
                var p = NewPawn();
                var stomach = Part(p, "Stomach"); var arm = Part(p, "Arm"); var heart = Part(p, "Heart");
                var worms = Add(p, gut, stomach, 0.001f);
                var mus = Add(p, muscle, arm, 0.001f);
                var fl = Add(p, flu, null, 0.4f);
                var attack = Add(p, heartDef, heart, 0.5f);
                var scarA = Scar(p, Part(p, "Leg"), 6f);
                var scarB = Scar(p, Part(p, "Shoulder") ?? arm, 4f);
                var an = Add(p, anest, null, 0.8f);
                var ad = Add(p, addict, null, 0.5f);
                var savant = savantDef == null ? null : Add(p, savantDef, Part(p, "Brain"), 0.5f);
                var comp = HealComp(GiveHigh(p));
                t.Check(comp != null, "LuciferiumHigh carries our heal comp");
                if (comp == null) yield break;
                string tip = LOHealEngine.Describe(p, LOHealSource.Drug, comp.state) ?? "";
                t.Check(tip.Contains("LO_TipAlsoCured".Translate(4.Named("COUNT")).Resolve()), "tooltip names the 4 conditions the next event also cures");
                Proc(p, comp);
                t.Check(!Has(p, worms) && !Has(p, mus), "one event: gut worms and muscle parasites are gone");
                t.Check(!Has(p, fl) && !Has(p, attack), "one event: flu and the heart attack are gone");
                t.Check(Has(p, scarA) ^ Has(p, scarB), "lane A keeps its cadence: exactly one of two scars went (A " + Has(p, scarA) + ", B " + Has(p, scarB) + ")");
                t.Check(Has(p, an) && Has(p, ad), "anesthetic and the psychite addiction are untouched");
                if (savant != null) t.Check(Has(p, savant), "trauma savant is lane A's and the setting is off: it stays");
                Proc(p, comp);
                t.Check(!Has(p, scarA) && !Has(p, scarB) && Has(p, an) && Has(p, ad), "second event: the other scar; anesthetic and addiction still there");

                // ---- (2) gradual mode: short-lived conditions still go within a few events, the scar is only shaved
                Set("instantCure", false);
                var w2 = Add(p, gut, stomach, 0.001f);
                var m2 = Add(p, muscle, arm, 0.001f);
                var f2 = Add(p, flu, null, 0.4f);
                var sc = Scar(p, Part(p, "Leg"), 10f);
                float scBefore = sc.Severity;
                int events = 0;
                while (events < 10 && (Has(p, w2) || Has(p, m2) || Has(p, f2))) { Proc(p, comp); events++; }
                t.Check(!Has(p, w2) && !Has(p, m2) && !Has(p, f2), "gradual: worms, parasites and flu are all cured over time (" + events + " events at 4 h)");
                t.Check(events <= 6, "gradual: and not slowly (" + events + " events)");
                t.Check(Has(p, sc) && sc.Severity < scBefore, "gradual: the scar is still there, shaved from " + scBefore.ToString("0.0") + " to " + sc.Severity.ToString("0.0") + " HP");
                t.Check(Has(p, an) && Has(p, ad), "gradual: anesthetic and addiction untouched");
                Set("instantCure", true);
                Proc(p, comp);
                p.health.RemoveHediff(an); p.health.RemoveHediff(ad);

                // ---- (3) the settings
                Set("cureParasites", false);
                var w3 = Add(p, gut, stomach, 0.001f); var f3 = Add(p, flu, null, 0.3f);
                Proc(p, comp);
                t.Check(Has(p, w3) && !Has(p, f3), "cureParasites off: worms stay, flu still goes");
                Set("cureParasites", true);
                Set("cureDiseases", false);
                var f4 = Add(p, flu, null, 0.3f);
                Proc(p, comp);
                t.Check(!Has(p, w3) && Has(p, f4), "cureDiseases off: flu stays, worms go");
                Set("cureDiseases", true);
                Proc(p, comp);
                t.Check(!Has(p, f4), "cureDiseases back on: flu goes");

                // lane A's switches keep their meaning against lane B
                var cirr = D("Cirrhosis");
                if (cirr != null)
                {
                    Set("healToxic", false);
                    var ci = Add(p, cirr, Part(p, "Liver"), 0.5f);
                    Proc(p, comp);
                    t.Check(Has(p, ci), "healToxic off: cirrhosis stays although lane B is on");
                    Set("healToxic", true);
                    Proc(p, comp);
                    t.Check(!Has(p, ci), "healToxic on: lane A cures it");
                }

                // substances
                var over = D("DrugOverdose");
                if (over != null)
                {
                    var ov = Add(p, over, null, 0.5f);
                    Proc(p, comp);
                    t.Check(Has(p, ov), "cureSubstances off: the overdose stays");
                    Set("cureSubstances", true);
                    Proc(p, comp);
                    t.Check(!Has(p, ov), "cureSubstances on: the overdose goes");
                    Set("cureSubstances", false);
                }

                // hunger and weather: the cause outlasts the cure, so lane B leaves them alone (a starving pawn must still starve)
                int candBefore = LODiseaseLane.CountCandidates(p, S);
                foreach (var name in new[] { "Malnutrition", "Heatstroke", "Hypothermia" })
                {
                    var nd = D(name);
                    if (nd == null) { t.Note(name + " does not exist on this install"); continue; }
                    var nh = Add(p, nd, null, 0.5f);
                    t.Note(name + ": framework would cure it by shape = " + KitHealth.IsCurable(nh, LODiseaseLane.MaskFor(S)));
                    t.Check(LODiseaseLane.CountCandidates(p, S) == candBefore, name + ": not counted as something the next event also cures");
                    Proc(p, comp);
                    t.Check(Has(p, nh), name + ": stays through a heal event (cureDiseases " + S.cureDiseases + ", cureModded " + S.cureModded + ")");
                    p.health.RemoveHediff(nh);
                }
                var blood = D("BloodLoss");
                if (blood != null)
                {
                    var bh = Add(p, blood, null, 0.4f);
                    Proc(p, comp);
                    t.Check(!Has(p, bh), "blood loss is a real emergency: still cured");
                }

                // surgery-only conditions (a def of kind Chronic that is not def.chronic)
                var surg = KitHealth.DefsOfKind(KitHealKind.Chronic).FirstOrDefault(d => !d.chronic && d.hediffClass != null && !typeof(Hediff_Injury).IsAssignableFrom(d.hediffClass));
                if (surg != null)
                {
                    t.Note("surgery-only def used: " + surg.defName);
                    var sg = Add(p, surg, null, 0.5f);
                    Proc(p, comp);
                    t.Check(Has(p, sg), "cureChronic off: " + surg.defName + " stays");
                    Set("cureChronic", true);
                    Proc(p, comp);
                    t.Check(!Has(p, sg), "cureChronic on: " + surg.defName + " goes");
                    Set("cureChronic", false);
                }
                else t.Note("no vanilla surgery-only condition on this install: cureChronic is covered by the mask test only");
                t.Check(LODiseaseLane.MaskFor(S).HasFlag(KitHealMask.Disease) && !LODiseaseLane.MaskFor(S).HasFlag(KitHealMask.Chronic) && !LODiseaseLane.MaskFor(S).HasFlag(KitHealMask.Substances),
                    "mask of the Better defaults: disease yes, chronic and substances no");

                // ---- (4) presets carry the values; Vanilla cures nothing extra
                LOPresets.Apply(K.Current, LOPresets.Vanilla);
                yield return 1;
                t.Check(!S.cureDiseases && !S.cureParasites && !S.cureChronic && !S.cureModded && !S.cureSubstances, "Vanilla preset: the disease lane is off");
                var f5 = Add(p, flu, null, 0.3f); var w5 = Add(p, gut, stomach, 0.001f);
                Proc(p, comp);
                t.Check(Has(p, f5) && Has(p, w5), "Vanilla preset: flu and worms stay");
                LOPresets.Apply(K.Current, LOPresets.Cheat);
                yield return 1;
                t.Check(S.cureDiseases && S.cureParasites && S.cureChronic && S.cureModded && S.cureSubstances, "Cheat preset: every part of the lane is on");
                Proc(p, comp);
                t.Check(!Has(p, f5) && !Has(p, w5), "Cheat preset: flu and worms go");
                LOPresets.Apply(K.Current, LOPresets.Crazy);
                yield return 1;
                t.Check(S.cureDiseases && S.cureParasites && S.cureChronic && S.cureModded && !S.cureSubstances, "Crazy preset: everything but substances");

                // ---- (5) healing area off: lane B stops with lane A
                Better();
                K.Current.SetSection(LOMod.SecHealing, false);
                var f6 = Add(p, flu, null, 0.3f);
                Proc(p, comp);
                t.Check(Has(p, f6), "healing area off: no lane B either");
            }
            finally { Restore(); }
        }
    }
    // lo.regrowone (2.3): limb regrowth is one limb at a time, as the settings page says. A pawn who lost two limbs gets exactly one
    // Hediff_LORegrowing after two heal events; "Regrow several limbs at once" (off by default, on in the Cheat preset) gives two.
    internal sealed class RegrowOneAtATimeSuite : LOSuite
    {
        public override string Name => "lo.regrowone";
        public override int MaxTicks => 3000;

        private static List<Hediff_LORegrowing> Growing(Pawn p) => p.health.hediffSet.hediffs.OfType<Hediff_LORegrowing>().ToList();

        public override IEnumerable<int> Run(TestContext t)
        {
            Save();
            try
            {
                Better();
                Set("healPermanent", false); Set("healChronic", false); Set("healToxic", false);
                K.Current.SetSection(LOMod.SecHealing, true);
                K.Current.SetSection(LOMod.SecRegrowth, true);
                yield return 1;
                t.Check(!S.regrowSeveral, "Better: 'Regrow several limbs at once' is off");
                foreach (var id in new[] { "vanilla", "better", "crazy" })
                {
                    LOPresets.Apply(K.Current, id == "vanilla" ? LOPresets.Vanilla : id == "better" ? LOPresets.Better : LOPresets.Crazy);
                    t.Check(!S.regrowSeveral, id + " preset: off");
                }
                LOPresets.Apply(K.Current, LOPresets.Cheat);
                t.Check(S.regrowSeveral, "Cheat preset: on");
                Better();
                K.Current.SetSection(LOMod.SecHealing, true);
                K.Current.SetSection(LOMod.SecRegrowth, true);
                Set("healPermanent", false); Set("healChronic", false); Set("healToxic", false);
                Set("regrowShedInferior", false);
                yield return 1;

                // ---- default: two lost arms, two heal events: exactly one regrowth
                var p = NewPawn();
                // arms: a pawn without both legs would be downed, and regrowth never starts on a downed pawn
                var legs = p.RaceProps.body.AllParts.Where(x => x.def.defName == "Arm").ToList();
                t.Check(legs.Count >= 2, "the body has two arms (" + legs.Count + ")");
                if (legs.Count < 2) yield break;
                Missing(p, legs[0], HediffDefOf.Cut);
                Missing(p, legs[1], HediffDefOf.Cut);
                var c = HealComp(GiveHigh(p));
                p.needs.food.CurLevelPercentage = 0.9f;
                Proc(p, c);
                t.Check(Growing(p).Count == 1, "heal event 1: one limb starts to regrow (" + Growing(p).Count + ")");
                t.Check(p.health.summaryHealth.SummaryHealthPercent >= 0.5f && !p.Downed, "the pawn is still above the health gate (" + p.health.summaryHealth.SummaryHealthPercent.ToString("0.00") + "), so it is the guard that holds the second limb back");
                Proc(p, c);
                t.Check(Growing(p).Count == 1, "heal event 2: still exactly one regrowth (" + Growing(p).Count + ")");
                var growing = Growing(p)[0].Part;
                var other = growing == legs[0] ? legs[1] : legs[0];
                t.Check(p.health.hediffSet.PartIsMissing(other) && !p.health.hediffSet.PartIsMissing(growing), "the other arm is still missing, waiting its turn");
                Proc(p, c); Proc(p, c);
                t.Check(Growing(p).Count == 1, "more heal events change nothing while the first one grows");

                // the first one finishes: the next one starts
                var first = Growing(p)[0];
                p.health.RemoveHediff(first);
                Proc(p, c);
                t.Check(Growing(p).Count == 1 && Growing(p)[0] != first && !p.health.hediffSet.PartIsMissing(other),
                    "when the first limb is whole, the next heal event starts the second");

                // ---- on: both at once
                var q = NewPawn();
                var qlegs = q.RaceProps.body.AllParts.Where(x => x.def.defName == legs[0].def.defName && x.parent != null && x.parent.def == legs[0].parent.def).ToList();
                Set("regrowSeveral", true);
                yield return 1;
                t.Check(S.regrowSeveral, "the setting reads on");
                Missing(q, qlegs[0], HediffDefOf.Cut);
                Missing(q, qlegs[1], HediffDefOf.Cut);
                var qc = HealComp(GiveHigh(q));
                q.needs.food.CurLevelPercentage = 0.9f;
                Proc(q, qc);
                Proc(q, qc);
                t.Check(Growing(q).Count == 2, "'Regrow several limbs at once' on: two heal events, two regrowths (" + Growing(q).Count + ")");
                Set("regrowSeveral", false);
            }
            finally { Restore(); }
        }
    }
}
#endif
