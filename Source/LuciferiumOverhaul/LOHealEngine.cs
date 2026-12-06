using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // Who drives a heal proc. Lower value = higher priority: when a pawn has several sources, only the highest
    // active one heals, and only the highest active one that may regrow limbs does the regrowth.
    public enum LOHealSource { Drug = 0, RegenerationGene = 1, HostGene = 2, ScarlessGene = 3 }

    // Per-source state, owned by the hediff comp that drives it (so it is saved with the hediff).
    public class LOHealState
    {
        public int ticksToHeal = -1;
        public int lastInterval = 10000;
        // Performance watchdog
        public int slowProcs;
        public bool regrowBlocked;
        public int lastRegrowPartIndex = -1;
        public int regrowRepeats;
        public int lastRegrowTick = -999999;
        // Chronic-progress freeze: hediff loadID -> severity after the last proc (not saved; re-learnt after load).
        public Dictionary<int, float> chronicSeen;

        public void Expose(string prefix)
        {
            Scribe_Values.Look(ref ticksToHeal, prefix + "TicksToHeal", -1);
            Scribe_Values.Look(ref lastInterval, prefix + "LastInterval", 10000);
            Scribe_Values.Look(ref regrowBlocked, prefix + "RegrowBlocked", false);
        }
    }

    // The heal engine (M2). One code path for the drug (HediffComp_LOHeal on LuciferiumHigh), the mechanite genes
    // (HediffComp_LOHeal on LO_HostMechanites) and the scarless parity hediff. Everything is read live from settings.
    public static class LOHealEngine
    {
        private const int RegrowRepeatWindowTicks = 120000; // 2 days
        private const int SlowProcsToBlock = 3;
        private const int RegrowRepeatsToBlock = 3;
        private static readonly Stopwatch Watch = new Stopwatch();

        internal static readonly HashSet<string> ToxicDefNames =
            new HashSet<string> { "Cirrhosis", "ChemicalDamageSevere", "ChemicalDamageModerate" };

        private static LOCfg S => LOMod.Cfg;

        private static HediffDef luciHigh;
        public static HediffDef LuciHigh => luciHigh ?? (luciHigh = DefDatabase<HediffDef>.GetNamedSilentFail("LuciferiumHigh"));

        // ------------------------------------------------------------------ source logic
        public static bool SourceEnabled(LOHealSource src, LOCfg s)
        {
            switch (src)
            {
                case LOHealSource.Drug: return LOAreas.IsOn(LOArea.Healing) || LOAreas.IsOn(LOArea.Regrowth);
                case LOHealSource.RegenerationGene: return LOAreas.Works(LOArea.Genes);
                case LOHealSource.HostGene: return LOAreas.Works(LOArea.Genes) && s.hostGeneHeals;
                case LOHealSource.ScarlessGene: return LOAreas.IsOn(LOArea.ScarlessParity);
            }
            return false;
        }

        public static int IntervalFor(LOHealSource src, LOCfg s)
        {
            switch (src)
            {
                case LOHealSource.HostGene:
                {
                    float power = Mathf.Max(1f, s.hostGenePowerPercent) / 100f;
                    return Mathf.Clamp(Mathf.RoundToInt(s.EffectiveHealInterval / power), 60, 3600000);
                }
                case LOHealSource.ScarlessGene:
                    return s.debugFastHealing ? 625 : s.scarlessHealIntervalTicks;
                default:
                    return s.EffectiveHealInterval;
            }
        }

        // The mean interval (texts): with the vanilla cadence the real interval is drawn at random each time.
        public static float MeanIntervalFor(LOHealSource src, LOCfg s)
        {
            switch (src)
            {
                case LOHealSource.HostGene:
                {
                    float power = Mathf.Max(1f, s.hostGenePowerPercent) / 100f;
                    return Mathf.Clamp(s.MeanHealIntervalTicks / power, 60f, 3600000f);
                }
                case LOHealSource.ScarlessGene:
                    return s.debugFastHealing ? 625f : s.scarlessHealIntervalTicks;
                default:
                    return s.MeanHealIntervalTicks;
            }
        }

        // Highest-priority source that heals conditions on this pawn right now (null = none).
        public static LOHealSource? HealSourceFor(Pawn pawn)
        {
            var s = S;
            if (s == null || pawn?.health?.hediffSet == null) return null;
            var hs = pawn.health.hediffSet;
            if (s.healingEnabled && LuciHigh != null && hs.HasHediff(LuciHigh)) return LOHealSource.Drug;
            if (LOAreas.Works(LOArea.Genes))
            {
                if (LOGenes.RegenActive(pawn)) return LOHealSource.RegenerationGene;
                if (s.hostGeneHeals && LOGenes.HostActive(pawn)) return LOHealSource.HostGene;
            }
            if (LOAreas.IsOn(LOArea.ScarlessParity) && LOGenes.ScarlessHediff != null && hs.HasHediff(LOGenes.ScarlessHediff))
                return LOHealSource.ScarlessGene;
            return null;
        }

        // Highest-priority source that regrows limbs on this pawn right now (null = none).
        public static LOHealSource? RegrowSourceFor(Pawn pawn)
        {
            var s = S;
            if (s == null || pawn?.health?.hediffSet == null) return null;
            if (s.regrowLimbs && LuciHigh != null && pawn.health.hediffSet.HasHediff(LuciHigh)) return LOHealSource.Drug;
            if (s.regrowLimbs && LOAreas.Works(LOArea.Genes) && s.regenGeneRegrowsLimbs && LOGenes.RegenActive(pawn)) return LOHealSource.RegenerationGene;
            return null;
        }

        public static bool AnyRegrowSourceActive(Pawn pawn) => RegrowSourceFor(pawn) != null;

        // A regrowing source is physically present (the drug's high, or an active regeneration gene), whether or not the
        // regrowth area is switched on. A limb that already started keeps growing on this while the area is off (G13a).
        public static bool HasRegrowSourceIgnoringSwitch(Pawn pawn)
        {
            var hs = pawn?.health?.hediffSet;
            if (hs == null) return false;
            if (LuciHigh != null && hs.HasHediff(LuciHigh)) return true;
            return LOAreas.Works(LOArea.Genes) && LOMod.Cfg.regenGeneRegrowsLimbs && LOGenes.RegenActive(pawn);
        }

        // ------------------------------------------------------------------ tick entry point
        public static void TickInterval(Pawn pawn, LOHealSource src, LOHealState st, int delta, string cause)
        {
            var s = S;
            if (s == null || pawn?.health?.hediffSet == null || pawn.Dead) return;
            if (!SourceEnabled(src, s)) return;
            if (st.ticksToHeal < 0) ResetTicks(pawn, src, st, s);
            st.ticksToHeal -= delta;
            if (st.ticksToHeal > 0) return;

            try
            {
                var mode = LORaceModes.ModeFor(pawn);
                if (mode == LORaceMode.Full)
                {
                    long t0 = Stopwatch.GetTimestamp();
                    double heal, regrow;
                    Proc(pawn, src, st, s, cause, out heal, out regrow);
                    double total = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                    LODiagnostics.RecordProc(total);
                    if (s.slowProcWatchdog) CheckSlowProc(pawn, src, st, s, total, heal, regrow);
                }
                else if (mode == LORaceMode.Vanilla && src != LOHealSource.ScarlessGene && HealSourceFor(pawn) == src)
                {
                    // Stock Luciferium behaviour for races that react badly: one random cure, nothing else.
                    VanillaCure(pawn, s, cause, st.lastInterval);
                }
            }
            catch (System.Exception e)
            {
                LOMod.K?.Fail(LOMod.SecHealing, "HealEvent." + src, e);
            }
            ResetTicks(pawn, src, st, s);
        }

        private static void ResetTicks(Pawn pawn, LOHealSource src, LOHealState st, LOCfg s)
        {
            var mode = LORaceModes.ModeFor(pawn);
            int interval = mode == LORaceMode.Full ? IntervalFor(src, s) : Rand.Range(15, 30) * 60000;
            st.lastInterval = interval;
            st.ticksToHeal = interval;
        }

        // Vanilla's TryHealRandomPermanentWound picks any permanent or chronic hediff: also our regrowing limb (marked permanent, so
        // the limb would be whole at once) and ritual scars the ideoligion wants kept. Same pick, minus those two.
        public static Hediff VanillaPick(Pawn pawn, LOCfg s)
        {
            List<Hediff> pool = null;
            var list = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < list.Count; i++)
            {
                var h = list[i];
                if (h?.def == null || !(h.IsPermanent() || h.def.chronic)) continue;
                if (LOApi.IsRegrowing(h)) continue;
                if (s.respectIdeology && LOApi.IsRitualMark(pawn, h)) continue;
                (pool ?? (pool = new List<Hediff>())).Add(h);
            }
            return pool != null && pool.TryRandomElement(out var r) ? r : null;
        }

        private static void VanillaCure(Pawn pawn, LOCfg s, string cause, int interval)
        {
            var pick = VanillaPick(pawn, s);
            if (pick != null) CureWithMessage(pawn, pick, s, cause, interval);
        }

        // One heal event.
        private static void Proc(Pawn pawn, LOHealSource src, LOHealState st, LOCfg s, string cause, out double healMs, out double regrowMs)
        {
            healMs = regrowMs = 0;
            long t0 = Stopwatch.GetTimestamp();
            if (HealSourceFor(pawn) == src)
            {
                Hediff pick = SelectHediff(pawn, s);
                if (pick != null) HealHediff(pawn, pick, s, cause, st.lastInterval);
                if (s.freezeChronicProgress) FreezeChronic(pawn, st);
                LODiseaseLane.Run(pawn, s, cause, st.lastInterval); // lane B: diseases, parasites and the like, all at once
            }
            if (src == LOHealSource.Drug && s.healingEnabled && s.cureAddictions) TryCureOneAddiction(pawn, cause, st.lastInterval);
            long t1 = Stopwatch.GetTimestamp();
            if (!st.regrowBlocked && RegrowSourceFor(pawn) == src && FoodOk(pawn, s))
            {
                TryRegrow(pawn, st, s);
                // 2.2: a worse prosthetic comes off (one per event, only when nothing else regrows); the limb starts growing at once
                if (LOShed.TryShed(pawn, st, s, cause)) TryRegrow(pawn, st, s);
            }
            long t2 = Stopwatch.GetTimestamp();
            if (src == LOHealSource.Drug && LOAreas.IsOn(LOArea.Aging)) LOAging.AffectAge(pawn, s, st.lastInterval);
            healMs = (t1 - t0) * 1000.0 / Stopwatch.Frequency;
            regrowMs = (t2 - t1) * 1000.0 / Stopwatch.Frequency;
        }

        // A heal event normally costs well under a millisecond. If one keeps taking tens of ms, another mod is
        // reacting expensively to our health changes (usually the limb restore). Stop regrowing on that pawn.
        private static void CheckSlowProc(Pawn p, LOHealSource src, LOHealState st, LOCfg s, double totalMs, double healMs, double regrowMs)
        {
            if (totalMs < s.watchdogThresholdMs) return;
            st.slowProcs++;
            LODiagnostics.RecordSlow(p, src, totalMs, healMs, regrowMs);
            LOMod.K.Log.Warn("Watchdog", $"Slow heal event on {p?.LabelShort} (race {p?.def?.defName}, source {src}): {totalMs:0.0} ms " +
                        $"(heal {healMs:0.0} ms, limb regrowth {regrowMs:0.0} ms). Another mod reacts expensively to health changes on this pawn.");
            if (!st.regrowBlocked && st.slowProcs >= SlowProcsToBlock && regrowMs >= healMs)
            {
                st.regrowBlocked = true;
                LOMod.K.Log.Warn("Watchdog", $"Limb regrowth switched off for {p?.LabelShort} after {st.slowProcs} slow heal events. " +
                            "Healing continues. Tip: set this race to Vanilla healing in the mod settings.");
            }
        }

        // ------------------------------------------------------------------ what to heal
        public static bool IsCurable(Pawn pawn, Hediff h, LOCfg s)
        {
            if (h?.def == null) return false;
            if (LOApi.IsRegrowing(h)) return false;
            if (s.respectIdeology && LOApi.IsRitualMark(pawn, h)) return false;
            if (s.healPermanent && h.IsPermanent()) return true;
            if (s.healChronic && h.def.chronic) return true;
            if (s.healToxic && ToxicDefNames.Contains(h.def.defName)) return true;
            if (s.healTraumaSavant && h.def.defName == "TraumaSavant") return true;
            return false;
        }

        // Severity made comparable across injuries (HP) and diseases (0..lethal/max), so "worst first" is fair (B6).
        public static float Score(Pawn pawn, Hediff h)
        {
            float norm;
            if (h is Hediff_Injury && h.Part != null)
                norm = h.Severity / Mathf.Max(1f, h.Part.def.GetMaxHealth(pawn));
            else
            {
                float max = h.def.lethalSeverity > 0f ? h.def.lethalSeverity
                    : (h.def.maxSeverity > 0f && h.def.maxSeverity < 100f ? h.def.maxSeverity : 1f);
                norm = h.Severity / Mathf.Max(0.0001f, max);
            }
            norm = Mathf.Clamp01(norm);
            var tags = h.Part?.def?.tags;
            if (tags != null)
            {
                if (tags.Contains(BodyPartTagDefOf.ConsciousnessSource)) norm += 0.5f;
                else if (tags.Contains(BodyPartTagDefOf.SightSource)) norm += 0.25f;
            }
            return norm;
        }

        public static Hediff SelectHediff(Pawn pawn, LOCfg s)
        {
            var list = pawn.health.hediffSet.hediffs;
            Hediff best = null;
            float bestScore = float.MinValue;
            List<Hediff> pool = null;
            for (int i = 0; i < list.Count; i++)
            {
                var h = list[i];
                if (!IsCurable(pawn, h, s)) continue;
                if (s.preferSevereFirst)
                {
                    float sc = Score(pawn, h);
                    if (sc > bestScore) { bestScore = sc; best = h; }
                }
                else (pool ?? (pool = new List<Hediff>())).Add(h);
            }
            if (s.preferSevereFirst) return best;
            return pool != null && pool.TryRandomElement(out var r) ? r : null;
        }

        internal static bool ShouldMessage(LOCfg s, int interval) =>
            s.healMessageMode == 2 || (s.healMessageMode == 1 && interval >= 2500);

        private static void HealHediff(Pawn pawn, Hediff hediff, LOCfg s, string cause, int interval)
        {
            if (s.instantCure)
            {
                CureWithMessage(pawn, hediff, s, cause, interval);
                return;
            }
            float mean = Mathf.Max(0.0005f, s.healMeanPercent);
            float pct = Mathf.Max(0.001f, Rand.Gaussian(mean, mean / 2f));
            float maxHP = hediff.Part == null ? 1f : hediff.Part.def.GetMaxHealth(pawn);
            float healAmount = hediff.IsPermanent() ? maxHP * pct : pct;
            if (hediff.Severity - healAmount < 0.01f) CureWithMessage(pawn, hediff, s, cause, interval);
            else hediff.Severity -= healAmount;
        }

        private static void CureWithMessage(Pawn pawn, Hediff hediff, LOCfg s, string cause, int interval)
        {
            string label = hediff.Label;
            HealthUtility.Cure(hediff); // honours cureAllAtOnceIfCuredByItem (B7)
            if (ShouldMessage(s, interval) && PawnUtility.ShouldSendNotificationAbout(pawn))
            {
                Messages.Message("MessagePermanentWoundHealed".Translate(cause, pawn.LabelShort, label, pawn.Named("PAWN")),
                    pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        // Chronic conditions may not get worse while this source is active (S2).
        private static void FreezeChronic(Pawn pawn, LOHealState st)
        {
            var seen = st.chronicSeen ?? (st.chronicSeen = new Dictionary<int, float>());
            var list = pawn.health.hediffSet.hediffs;
            var alive = new HashSet<int>();
            for (int i = 0; i < list.Count; i++)
            {
                var h = list[i];
                if (h?.def == null || !h.def.chronic) continue;
                alive.Add(h.loadID);
                if (seen.TryGetValue(h.loadID, out var before) && h.Severity > before) h.Severity = before;
                seen[h.loadID] = h.Severity;
            }
            if (seen.Count != alive.Count)
            {
                var dead = new List<int>();
                foreach (var k in seen.Keys) if (!alive.Contains(k)) dead.Add(k);
                foreach (var k in dead) seen.Remove(k);
            }
        }

        // Other drugs' addictions and tolerances, looked up from ChemicalDefs instead of a name heuristic (B8).
        private static HashSet<HediffDef> foreignDrugHediffs;
        public static HashSet<HediffDef> ForeignDrugHediffs
        {
            get
            {
                if (foreignDrugHediffs == null)
                {
                    foreignDrugHediffs = new HashSet<HediffDef>();
                    foreach (var c in DefDatabase<ChemicalDef>.AllDefsListForReading)
                    {
                        if (c.defName == "Luciferium") continue;
                        if (c.addictionHediff != null) foreignDrugHediffs.Add(c.addictionHediff);
                        if (c.toleranceHediff != null) foreignDrugHediffs.Add(c.toleranceHediff);
                    }
                    if (LuciHigh != null) foreignDrugHediffs.Remove(LuciHigh);
                    var luciAdd = DefDatabase<HediffDef>.GetNamedSilentFail("LuciferiumAddiction");
                    if (luciAdd != null) foreignDrugHediffs.Remove(luciAdd);
                }
                return foreignDrugHediffs;
            }
        }

        private static void TryCureOneAddiction(Pawn pawn, string cause, int interval)
        {
            var set = ForeignDrugHediffs;
            var list = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < list.Count; i++)
            {
                var h = list[i];
                if (h?.def == null || !set.Contains(h.def)) continue;
                string label = h.LabelCap;
                HealthUtility.Cure(h);
                if (ShouldMessage(LOMod.Cfg, interval) && PawnUtility.ShouldSendNotificationAbout(pawn))
                    Messages.Message("LO_MsgAddictionCured".Translate(pawn.Named("PAWN"), label.Named("HEDIFF"), cause.Named("CAUSE")),
                        pawn, MessageTypeDefOf.PositiveEvent);
                return;
            }
        }

        // ------------------------------------------------------------------ regrowth
        public static bool FoodOk(Pawn pawn, LOCfg s)
        {
            var food = pawn.needs?.food;
            if (food == null) return true;
            return food.CurLevelPercentage * 100f >= s.regrowFoodFloorPercent;
        }

        private static bool IsRegrowingAnything(Pawn pawn)
        {
            var list = pawn.health?.hediffSet?.hediffs;
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++) if (LOApi.IsRegrowing(list[i])) return true;
            return false;
        }

        private static void TryRegrow(Pawn pawn, LOHealState st, LOCfg s)
        {
            // Don't start regrowing on a pawn who is downed or badly wounded: the regrow injury could tip the lethal threshold.
            if (pawn.Downed) return;
            if (pawn.health?.summaryHealth != null && pawn.health.summaryHealth.SummaryHealthPercent < 0.5f) return;
            // One limb at a time, as the settings page says (the mirror of LOShed): the next one starts when this one is whole.
            // "Regrow several limbs at once" (2.3, off; on in the Cheat preset) lifts it.
            if (!s.regrowSeveral && IsRegrowingAnything(pawn)) return;

            BodyPartRecord part = LOApi.FindRegrowablePart(pawn, s);
            if (part == null) return;
            HediffDef regrowDef = LOApi.RegrowingDef;
            if (regrowDef == null) return;

            // Loop guard: the same part missing again right after we restored it means another mod keeps removing it.
            int now = Find.TickManager?.TicksGame ?? 0;
            bool quickRepeat = part.Index == st.lastRegrowPartIndex && now - st.lastRegrowTick < RegrowRepeatWindowTicks;
            st.lastRegrowTick = now;
            if (quickRepeat)
            {
                if (++st.regrowRepeats >= RegrowRepeatsToBlock)
                {
                    LOMod.K.Log.Warn("Watchdog", $"{pawn.LabelShort}'s {part.Label} (race {pawn.def?.defName}) went missing again " +
                                $"{st.regrowRepeats} times right after regrowing; another mod keeps removing it. Limb regrowth switched off for this pawn.");
                    st.regrowBlocked = true;
                    return;
                }
            }
            else
            {
                st.lastRegrowPartIndex = part.Index;
                st.regrowRepeats = 0;
            }
            pawn.health.RestorePart(part);
            pawn.health.AddHediff(HediffMaker.MakeHediff(regrowDef, pawn, part));
        }

        // ------------------------------------------------------------------ tooltip (S4)
        public static string Describe(Pawn pawn, LOHealSource src, LOHealState st)
        {
            var s = S;
            if (s == null || pawn == null) return null;
            var sb = new StringBuilder();
            var mode = LORaceModes.ModeFor(pawn);
            if (!SourceEnabled(src, s))
            {
                sb.Append("LO_TipSourceOff".Translate());
                return sb.ToString();
            }
            if (mode == LORaceMode.Off) return "LO_TipRaceOff".Translate(pawn.def.label.Named("RACE"));
            if (mode == LORaceMode.Vanilla) sb.AppendLine("LO_TipRaceVanilla".Translate(pawn.def.label.Named("RACE")));
            var healSrc = HealSourceFor(pawn);
            if (healSrc == src || (mode == LORaceMode.Vanilla && healSrc == src))
            {
                if (st.ticksToHeal > 0)
                    sb.AppendLine("LO_TipNextHeal".Translate(st.ticksToHeal.ToStringTicksToPeriod().Named("TIME")));
                if (mode == LORaceMode.Full)
                {
                    var next = SelectHediff(pawn, s);
                    sb.AppendLine(next != null ? "LO_TipNextTarget".Translate(next.LabelCap.Named("HEDIFF")).Resolve() : "LO_TipNothingToHeal".Translate().Resolve());
                    int laneB = LODiseaseLane.CountCandidates(pawn, s);
                    if (laneB > 0) sb.AppendLine("LO_TipAlsoCured".Translate(laneB.Named("COUNT")));
                    if (s.freezeChronicProgress) sb.AppendLine("LO_TipChronicFrozen".Translate());
                }
            }
            else if (healSrc != null)
            {
                sb.AppendLine("LO_TipSuperseded".Translate());
            }
            if (mode == LORaceMode.Full && RegrowSourceFor(pawn) == src)
            {
                if (st.regrowBlocked) sb.AppendLine("LO_TipRegrowBlocked".Translate());
                foreach (var h in pawn.health.hediffSet.hediffs)
                    if (h is Hediff_LORegrowing r) sb.AppendLine(r.ProgressLine());
            }
            return sb.ToString().TrimEndNewlines();
        }
    }
}
