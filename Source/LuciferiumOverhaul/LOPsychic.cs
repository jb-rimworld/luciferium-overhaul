using System;
using System.Collections.Generic;
using HarmonyLib;
using JBFramework;
using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // Psychic powers (Royalty). Stat changes ride on the stages of the luciferium high (and the host mechanites): offsets and factors
    // on the pawn stats of the psylink system, written live by LODefApplier.ApplyPsychic. What no stat can do (psyfocus fall, passive
    // psyfocus, psyfocus cost) is done by three small Harmony patches that only look at pawns with mechanites.
    public static class LOPsy
    {
        public const string GroupPsychic = "psychic";

        // The five pawn stats this section writes (null without Royalty or when the stat is cached as immutable).
        public static readonly string[] StatNames = { "PsychicSensitivity", "PsychicEntropyMax", "PsychicEntropyRecoveryRate", "PsychicEntropyGain", "MeditationFocusGain" };

        // RimWorld caches an "immutable" stat per thing forever. Normally all five count as mutable (parts, stat factors or a modifier in
        // a Royalty def), but that is accidental: if one is immutable we skip it and say so once instead of silently doing nothing.
        public static StatDef Stat(string defName)
        {
            var d = DefDatabase<StatDef>.GetNamedSilentFail(defName);
            if (d == null) return null;
            if (d.immutable)
            {
                LOMod.K?.Log.Once("immut:" + defName, KitLogLevel.Warn, "Defs", "Stat " + defName + " is cached as immutable; the psychic setting for it cannot change live.");
                return null;
            }
            return d;
        }

        // One set of numbers (offsets and factors, 1 = neutral for factors, 0 for offsets).
        public struct Numbers
        {
            public float sens, limit, recovery, gain, meditation, fall, regen, cost;
            public static Numbers Neutral => new Numbers { limit = 1f, recovery = 1f, gain = 1f, fall = 1f, cost = 1f };
        }

        public static Numbers Live(LOCfg s) => new Numbers
        {
            sens = s.psySensitivityOffset, limit = s.psyHeatLimitFactor, recovery = s.psyHeatRecoveryFactor, gain = s.psyHeatGainFactor,
            meditation = s.psyMeditationOffset, fall = s.psyfocusFallFactor, regen = s.psyfocusRegenPerDay, cost = s.psyfocusCostFactor,
        };

        // The mechanite host gene gives the same, scaled by its strength f (offsets times f, factors lerped from 1).
        public static Numbers Scaled(Numbers n, float f) => new Numbers
        {
            sens = n.sens * f, meditation = n.meditation * f, regen = n.regen * f,
            limit = Mathf.Lerp(1f, n.limit, f), recovery = Mathf.Lerp(1f, n.recovery, f), gain = Mathf.Lerp(1f, n.gain, f),
            fall = Mathf.Lerp(1f, n.fall, f), cost = Mathf.Lerp(1f, n.cost, f),
        };

        // A NEW list: the original entries plus ours (the original objects are never changed). Null when there is nothing at all.
        public static List<StatModifier> Build(List<StatModifier> original, params (StatDef stat, float value, float neutral)[] extra)
        {
            List<StatModifier> list = null;
            foreach (var (stat, value, neutral) in extra)
            {
                if (stat == null || Mathf.Abs(value - neutral) < 0.0001f) continue;
                if (list == null) list = CopyOf(original);
                list.Add(new StatModifier { stat = stat, value = value });
            }
            return list;
        }

        private static List<StatModifier> CopyOf(List<StatModifier> original)
        {
            var list = new List<StatModifier>();
            if (original != null) foreach (var m in original) list.Add(new StatModifier { stat = m.stat, value = m.value });
            return list;
        }

        public static List<StatModifier> Offsets(List<StatModifier> original, Numbers n) => Build(original,
            (Stat("PsychicSensitivity"), n.sens, 0f), (Stat("MeditationFocusGain"), n.meditation, 0f));

        public static List<StatModifier> Factors(List<StatModifier> original, Numbers n) => Build(original,
            (Stat("PsychicEntropyMax"), n.limit, 1f), (Stat("PsychicEntropyRecoveryRate"), n.recovery, 1f), (Stat("PsychicEntropyGain"), n.gain, 1f));

        // Effective numbers of one pawn for the patches (drug high at full strength, host mechanites scaled; both stack like the stats do).
        public static bool Effective(Pawn p, out Numbers n)
        {
            n = Numbers.Neutral;
            if (!LOAreas.IsOn(LOArea.Psychic)) return false;
            var hs = p?.health?.hediffSet;
            if (hs == null) return false;
            var s = LOMod.Cfg;
            bool any = false;
            var high = LOHealEngine.LuciHigh;
            if (high != null && hs.HasHediff(high)) { n = Live(s); any = true; }
            var host = LOGenes.HostHediff;
            if (host != null && hs.HasHediff(host))
            {
                var h = Scaled(Live(s), Mathf.Clamp01(s.hostGenePowerPercent / 100f));
                if (!any) { n = h; any = true; }
                else { n.fall *= h.fall; n.cost *= h.cost; n.regen += h.regen; }
            }
            return any;
        }
    }

    // ------------------------------------------------------------------------------------------------ psylink grant
    public static class LOPsylink
    {
        // "At least this level", idempotent: no marker needed. Colonists and slaves only, never on load.
        public static bool EnsureLevel(Pawn p)
        {
            if (p == null || !ModsConfig.RoyaltyActive || !LOAreas.IsOn(LOArea.Psychic)) return false;
            int want = LOMod.Cfg.psylinkGrantLevel;
            if (want <= 0 || p.psychicEntropy == null || p.RaceProps == null || !p.RaceProps.Humanlike) return false;
            if (!(p.IsColonist || p.IsSlaveOfColony) || p.health?.hediffSet?.GetBrain() == null) return false;
            int have = p.GetPsylinkLevel();
            if (have >= want) return false;
            // Creating the first psylink gives level 1 whatever the offset says, so ask again until the level is there (or stops moving).
            for (int i = 0; i < 8 && have < want; i++)
            {
                p.ChangePsylinkLevel(want - have, sendLetter: p.Faction == Faction.OfPlayer);
                int now = p.GetPsylinkLevel();
                if (now <= have) break;
                have = now;
            }
            return true;
        }
    }

    // ------------------------------------------------------------------------------------------------ Harmony (Royalty only)
    // Passive psyfocus regen and the psyfocus fall factor share the tracker's tick; the fall is taken back after vanilla subtracted it
    // (the private getter of the fall rate is not patched: the JIT may inline it).
    // Both bodies run through the mod's guard (K.Run), so a good run resets the error counter (three errors "in a row" must not mean
    // three errors in a whole session) and a paused section stops them. The arguments travel in statics and the delegates are cached:
    // no allocation per call (main thread only).
    [HarmonyPatch]
    internal static class LOPsyfocusTickPatch
    {
        static bool Prepare() => ModsConfig.RoyaltyActive;
        static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(typeof(Pawn_PsychicEntropyTracker), nameof(Pawn_PsychicEntropyTracker.PsychicEntropyTrackerTickInterval));

        static Pawn_PsychicEntropyTracker tracker; static float before;
        static readonly Action Work = DoWork;

        static void Prefix(Pawn_PsychicEntropyTracker __instance, out float __state) { __state = __instance.CurrentPsyfocus; }

        static void Postfix(Pawn_PsychicEntropyTracker __instance, int delta, float __state)
        {
            var k = LOMod.K;
            var pawn = __instance.Pawn;
            if (k == null || pawn == null || !pawn.IsHashIntervalTick(150, delta)) return;
            tracker = __instance; before = __state;
            k.Run(LOMod.SecPsychic, "PsyfocusTick", Work);
            tracker = null;
        }

        static void DoWork()
        {
            var tr = tracker;
            if (!tr.NeedsPsyfocus || !LOPsy.Effective(tr.Pawn, out var n)) return;
            float fell = before - tr.CurrentPsyfocus;
            float give = 0f;
            if (fell > 0f && n.fall < 1f) give += fell * (1f - Mathf.Max(0f, n.fall));
            if (n.regen > 0f && !tr.IsCurrentlyMeditating) give += n.regen / 400f;
            if (give > 0f) tr.OffsetPsyfocusDirectly(give);
        }
    }

    // Every psyfocus payment (vanilla and Vanilla Psycasts Expanded casts) passes this sink.
    [HarmonyPatch]
    internal static class LOPsyfocusCostPatch
    {
        static bool Prepare() => ModsConfig.RoyaltyActive;
        static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(typeof(Pawn_PsychicEntropyTracker), nameof(Pawn_PsychicEntropyTracker.OffsetPsyfocusDirectly));

        static Pawn_PsychicEntropyTracker tracker; static float value;
        static readonly Action Work = DoWork;

        static void Prefix(Pawn_PsychicEntropyTracker __instance, ref float offset)
        {
            var k = LOMod.K;
            if (offset >= 0f || k == null) return;
            tracker = __instance; value = offset;
            k.Run(LOMod.SecPsychic, "PsyfocusCost", Work);
            offset = value;
            tracker = null;
        }

        static void DoWork()
        {
            if (LOPsy.Effective(tracker.Pawn, out var n) && n.cost < 1f) value *= Mathf.Max(0f, n.cost);
        }
    }
}
