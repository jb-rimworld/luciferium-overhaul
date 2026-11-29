#if JB_TESTS
// lo.psychic: the psychic powers section (Royalty). Real stats on real pawns, the three Harmony patches, the host gene scaling, the
// psylink grant through the real ingestion hook. Run: jbmod LuciferiumOverhaul test lo.psychic,lo.presets
using System;
using System.Collections.Generic;
using System.Linq;
using JBFramework;
using JBFramework.Testing;
using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul.Tests
{
    internal sealed class PsychicSuite : LOSuite
    {
        public override string Name => "lo.psychic";
        public override int MaxTicks => 30000;

        private static float Mod(List<StatModifier> l, string stat) => l?.FirstOrDefault(m => m.stat?.defName == stat)?.value ?? float.NaN;
        private static bool Is(float got, float want, float neutral, float eps = 0.0005f) => float.IsNaN(got) ? Mathf.Abs(want - neutral) < 0.0001f : Mathf.Abs(got - want) <= eps;

        private static float Lerp(float f, float v) => Mathf.Lerp(1f, v, f);

        private void CheckStage(TestContext t, HediffStage st, string label, LOPresets.Values v, float scale)
        {
            Func<string, float> g = k => v["lo." + k];
            bool off = scale >= 0.9999f;
            t.Check(Is(Mod(st.statOffsets, "PsychicSensitivity"), g("psySensitivityOffset") * scale, 0f), label + ": sensitivity offset " + Mod(st.statOffsets, "PsychicSensitivity") + " (want " + g("psySensitivityOffset") * scale + ")");
            t.Check(Is(Mod(st.statOffsets, "MeditationFocusGain"), g("psyMeditationOffset") * scale, 0f), label + ": meditation offset " + Mod(st.statOffsets, "MeditationFocusGain"));
            t.Check(Is(Mod(st.statFactors, "PsychicEntropyMax"), Lerp(scale, g("psyHeatLimitFactor")), 1f), label + ": heat limit factor " + Mod(st.statFactors, "PsychicEntropyMax"));
            t.Check(Is(Mod(st.statFactors, "PsychicEntropyRecoveryRate"), Lerp(scale, g("psyHeatRecoveryFactor")), 1f), label + ": cooling factor " + Mod(st.statFactors, "PsychicEntropyRecoveryRate"));
            t.Check(Is(Mod(st.statFactors, "PsychicEntropyGain"), Lerp(scale, g("psyHeatGainFactor")), 1f), label + ": heat gain factor " + Mod(st.statFactors, "PsychicEntropyGain"));
        }

        public override IEnumerable<int> Run(TestContext t)
        {
            if (!ModsConfig.RoyaltyActive)
            {
                t.Check(!LOAreas.IsOn(LOArea.Psychic), "no Royalty: the psychic area is off");
                yield break;
            }
            Save();
            try
            {
                // ---- 0. the five stats are mutable (RimWorld would cache an immutable stat per pawn forever)
                foreach (var n in LOPsy.StatNames) t.Check(DefDatabase<StatDef>.GetNamedSilentFail(n) is StatDef d && !d.immutable, "stat " + n + " exists and is not immutable");
                t.Check(K.Current.SectionOn(LOMod.SecPsychic), "section psychic is registered and on");

                // ---- 1. every preset reaches the stage of the high (and vanilla leaves the lists as they were)
                var presets = new (string id, LOPresets.Values v)[] { ("vanilla", LOPresets.Vanilla), ("better", LOPresets.Better), ("crazy", LOPresets.Crazy), ("cheat", LOPresets.Cheat) };
                foreach (var (id, v) in presets)
                {
                    int applied = LODefApplier.ApplyCount;
                    LOPresets.Apply(K.Current, v);
                    foreach (var w in t.Frames(3)) yield return w;
                    t.Check(LODefApplier.ApplyCount == applied + 1, id + ": defs written once (" + (LODefApplier.ApplyCount - applied) + ")");
                    t.Check(MatchingPreset() == id, id + ": window shows this preset (" + MatchingPreset() + ")");
                    t.Check(K.On(LOMod.SecPsychic), id + ": psychic area on");
                    var st = LODefApplier.FirstStage(LODefApplier.LuciHigh);
                    CheckStage(t, st, id, v, 1f);
                    if (id == "vanilla") t.Check(st.statOffsets == null && st.statFactors == null, "vanilla: both lists are null again, as in the base game");
                }

                // ---- 2. a negative sensitivity bonus (protection) is accepted and written
                Better();
                Set("psySensitivityOffset", -0.5f);
                foreach (var w in t.Frames(3)) yield return w;
                t.Check(Near(S.psySensitivityOffset, -0.5f), "negative sensitivity value is kept (" + S.psySensitivityOffset + ")");
                t.Check(Near(Mod(LODefApplier.FirstStage(LODefApplier.LuciHigh).statOffsets, "PsychicSensitivity"), -0.5f), "negative sensitivity reaches the stage");
                Set("psySensitivityOffset", 0f);
                foreach (var w in t.Frames(3)) yield return w;

                // ---- 3. section off / on
                K.Current.SetSection(LOMod.SecPsychic, false);
                foreach (var w in t.Frames(3)) yield return w;
                var hi = LODefApplier.FirstStage(LODefApplier.LuciHigh);
                t.Check(hi.statOffsets == null && hi.statFactors == null, "psychic off: stage lists back to vanilla (null)");
                K.Current.SetSection(LOMod.SecPsychic, true);
                foreach (var w in t.Frames(3)) yield return w;
                t.Check(Is(Mod(hi.statFactors, "PsychicEntropyMax"), 1.25f, 1f), "psychic on again: Better heat limit is back");

                // ---- 4. the stats reach a real pawn with a psylink, and go away with the hediff
                var p = NewPawn();
                p.ChangePsylinkLevel(1, false);
                t.Check(p.GetPsylinkLevel() >= 1 && p.psychicEntropy != null, "test pawn has a psylink and a tracker");
                float max0 = p.psychicEntropy.MaxEntropy, rec0 = p.psychicEntropy.RecoveryRate;
                float sens0 = p.GetStatValue(StatDefOf.PsychicSensitivity), med0 = p.GetStatValue(StatDefOf.MeditationFocusGain);
                GiveHigh(p);
                t.Check(Near(p.psychicEntropy.MaxEntropy / max0, 1.25f, 0.001f), "Better: heat limit x" + (p.psychicEntropy.MaxEntropy / max0).ToString("0.###"));
                t.Check(Near(p.psychicEntropy.RecoveryRate / rec0, 1.25f, 0.001f), "Better: cooling x" + (p.psychicEntropy.RecoveryRate / rec0).ToString("0.###"));
                t.Check(Near(p.GetStatValue(StatDefOf.MeditationFocusGain) - med0, 0.15f, 0.001f), "Better: meditation +0.15 per day");
                t.Check(Near(p.GetStatValue(StatDefOf.PsychicSensitivity), sens0, 0.001f), "Better: sensitivity unchanged");
                p.psychicEntropy.RemoveAllEntropy();
                p.psychicEntropy.TryAddEntropy(10f, null, true, true);
                t.Check(Near(p.psychicEntropy.EntropyValue, 8.5f, 0.01f), "Better: 10 heat from a cast becomes " + p.psychicEntropy.EntropyValue);
                p.psychicEntropy.RemoveAllEntropy();

                LOPresets.Apply(K.Current, LOPresets.Crazy);
                foreach (var w in t.Frames(3)) yield return w;
                t.Check(Near(p.GetStatValue(StatDefOf.PsychicSensitivity) - sens0, 0.25f, 0.001f), "Crazy: sensitivity +0.25 (" + (p.GetStatValue(StatDefOf.PsychicSensitivity) - sens0) + ")");
                t.Check(Near(p.psychicEntropy.MaxEntropy / max0, 1.75f * (sens0 + 0.25f) / sens0, 0.01f), "Crazy: heat limit x1.75 on top of the sensitivity (" + (p.psychicEntropy.MaxEntropy / max0).ToString("0.###") + ")");
                t.Check(Near(p.psychicEntropy.RecoveryRate / rec0, 2f, 0.001f), "Crazy: cooling x2");
                var h = p.health.hediffSet.GetFirstHediffOfDef(LODefApplier.LuciHigh);
                p.health.RemoveHediff(h);
                t.Check(Near(p.psychicEntropy.MaxEntropy, max0, 0.001f) && Near(p.psychicEntropy.RecoveryRate, rec0, 0.0001f) && Near(p.GetStatValue(StatDefOf.PsychicSensitivity), sens0, 0.001f), "high gone: stats back to baseline");

                // ---- 5. psyfocus patches on a spawned pawn
                Better();
                foreach (var w in t.Frames(3)) yield return w;
                var sp = NewPawn();
                sp.ChangePsylinkLevel(1, false);
                GenSpawn.Spawn(sp, t.FreeCellNearCenter(), t.Map);
                var tr = sp.psychicEntropy;
                t.Check(tr.NeedsPsyfocus, "spawned psycaster needs psyfocus");
                Func<int, float> drop = n => { tr.OffsetPsyfocusDirectly(-2f); tr.OffsetPsyfocusDirectly(0.8f); float a = tr.CurrentPsyfocus; for (int i = 0; i < n; i++) tr.PsychicEntropyTrackerTickInterval(150); return a - tr.CurrentPsyfocus; };
                float dNone = drop(10);
                t.Check(dNone > 0.0005f, "no mechanites: psyfocus falls (" + dNone + ")");
                GiveHigh(sp);
                float dBetter = drop(10);
                t.Check(Near(dBetter / dNone, 0.75f, 0.02f), "Better: psyfocus falls at 75 % (ratio " + (dBetter / dNone).ToString("0.###") + ")");
                Set("psyfocusFallFactor", 0f);
                foreach (var w in t.Frames(3)) yield return w;
                float dZero = drop(10);
                t.Check(dZero < 0.00001f, "fall factor 0: psyfocus does not fall (" + dZero + ")");
                Set("psyfocusRegenPerDay", 1f);
                foreach (var w in t.Frames(3)) yield return w;
                tr.OffsetPsyfocusDirectly(-2f); tr.OffsetPsyfocusDirectly(0.5f);
                float r0 = tr.CurrentPsyfocus;
                tr.PsychicEntropyTrackerTickInterval(150);
                t.Check(Near(tr.CurrentPsyfocus - r0, 1f / 400f, 0.0002f), "regen 100 %/day: one 150-tick step adds 1/400 (" + (tr.CurrentPsyfocus - r0) + ")");
                Set("psyfocusCostFactor", 0.5f);
                foreach (var w in t.Frames(3)) yield return w;
                tr.OffsetPsyfocusDirectly(-2f); tr.OffsetPsyfocusDirectly(0.8f);
                float c0 = tr.CurrentPsyfocus; tr.OffsetPsyfocusDirectly(-0.2f);
                t.Check(Near(c0 - tr.CurrentPsyfocus, 0.1f, 0.0005f), "cost factor 50 %: a 0.2 payment takes " + (c0 - tr.CurrentPsyfocus));
                float c1 = tr.CurrentPsyfocus; tr.OffsetPsyfocusDirectly(0.1f);
                t.Check(Near(tr.CurrentPsyfocus - c1, 0.1f, 0.0005f), "gains are never scaled");
                sp.health.RemoveHediff(sp.health.hediffSet.GetFirstHediffOfDef(LODefApplier.LuciHigh));
                float c2 = tr.CurrentPsyfocus; tr.OffsetPsyfocusDirectly(-0.2f);
                t.Check(Near(c2 - tr.CurrentPsyfocus, 0.2f, 0.0005f), "without the high: full price (" + (c2 - tr.CurrentPsyfocus) + ")");
                sp.DeSpawn();

                // ---- 6. host mechanites: scaled by the host strength, both stages
                Better();
                foreach (var w in t.Frames(3)) yield return w;
                var host = LOGenes.HostHediff;
                if (host?.stages != null)
                {
                    LOPresets.Apply(K.Current, LOPresets.Crazy);
                    Set("hostGenePowerPercent", 0.35f);
                    foreach (var w in t.Frames(3)) yield return w;
                    for (int i = 0; i < host.stages.Count; i++) CheckStage(t, host.stages[i], "host stage " + i, LOPresets.Crazy, 0.35f);
                    K.Current.SetSection(LOMod.SecPsychic, false);
                    foreach (var w in t.Frames(3)) yield return w;
                    t.Check(host.stages.All(st => st.statOffsets == null && st.statFactors == null), "psychic off: host stages carry nothing");
                    K.Current.SetSection(LOMod.SecPsychic, true);
                    foreach (var w in t.Frames(3)) yield return w;
                }
                else t.Check(!ModsConfig.BiotechActive, "no host hediff only without Biotech");

                // ---- 7. psylink grant through the real ingestion hook
                Better();
                Set("psylinkGrantLevel", 3f);
                foreach (var w in t.Frames(3)) yield return w;
                var drug = ThingMaker.MakeThing(LODefApplier.LuciDrug);
                var comp = drug.TryGetComp<CompLOLuciferium>();
                t.Check(comp != null, "the luciferium pill carries our ingestion comp");
                var g = NewPawn();
                t.Check(g.GetPsylinkLevel() == 0, "grant pawn starts without psylink");
                comp.PostIngested(g);
                t.Check(g.GetPsylinkLevel() == 3, "swallowing the pill gives psylink level 3 (" + g.GetPsylinkLevel() + ")");
                comp.PostIngested(g);
                t.Check(g.GetPsylinkLevel() == 3, "a second pill gives nothing more");
                var hi4 = NewPawn(); hi4.ChangePsylinkLevel(1, false); hi4.ChangePsylinkLevel(3, false);
                t.Check(hi4.GetPsylinkLevel() == 4, "test pawn is at level 4 (" + hi4.GetPsylinkLevel() + ")");
                comp.PostIngested(hi4);
                t.Check(hi4.GetPsylinkLevel() == 4, "a pawn above the level keeps it");
                var npc = NewPawn(); npc.SetFaction(null);
                comp.PostIngested(npc);
                t.Check(npc.GetPsylinkLevel() == 0, "a pawn of nobody's colony gets nothing");
                Set("psylinkGrantLevel", 0f);
                foreach (var w in t.Frames(3)) yield return w;
                var off = NewPawn(); comp.PostIngested(off);
                t.Check(off.GetPsylinkLevel() == 0, "grant level 0: off");

                // ---- 8. the error guard: a good run resets the counter, a paused section hands the defs back
                Better();
                foreach (var w in t.Frames(3)) yield return w;
                t.ExpectRedError("Error in PsyfocusTick");
                t.ExpectRedError("paused after");
                var gp = NewPawn();
                gp.ChangePsylinkLevel(1, false);
                GenSpawn.Spawn(gp, t.FreeCellNearCenter(), t.Map);
                GiveHigh(gp);
                var boom = new Exception("lo.psychic test: provoked on purpose");
                try
                {
                    K.Fail(LOMod.SecPsychic, "PsyfocusTick", boom);
                    K.Fail(LOMod.SecPsychic, "PsyfocusTick", boom);
                    gp.psychicEntropy.PsychicEntropyTrackerTickInterval(150);   // a good run of the patch: the counter starts again
                    K.Fail(LOMod.SecPsychic, "PsyfocusTick", boom);
                    K.Fail(LOMod.SecPsychic, "PsyfocusTick", boom);
                    t.Check(!K.IsPaused(LOMod.SecPsychic), "four errors with a good run between: the section is not paused");
                    K.Fail(LOMod.SecPsychic, "PsyfocusTick", boom);
                    t.Check(K.IsPaused(LOMod.SecPsychic), "three errors in a row pause the section");
                    var gs = LODefApplier.FirstStage(LODefApplier.LuciHigh);
                    for (int i = 0; i < 3000 && (gs.statOffsets != null || gs.statFactors != null); i++) yield return 1;
                    t.Check(gs.statOffsets == null && gs.statFactors == null, "paused: the stat edits on the high are taken back by themselves (the UI shows the section as off)");
                    var hostP = LOGenes.HostHediff;
                    if (hostP?.stages != null) t.Check(hostP.stages.All(st => st.statOffsets == null && st.statFactors == null), "paused: the host mechanites carry nothing either");
                    t.Check(!LOPsy.Effective(gp, out _), "paused: the psyfocus patches see no effect");
                    K.Resume(LOMod.SecPsychic);
                    for (int i = 0; i < 3000 && gs.statFactors == null; i++) yield return 1;
                    t.Check(Is(Mod(gs.statFactors, "PsychicEntropyMax"), 1.25f, 1f), "resumed: the Better heat limit is back without touching a setting");
                }
                finally { K.Resume(LOMod.SecPsychic); gp.DeSpawn(); }
            }
            finally { Restore(); }
        }
    }
}
#endif
