using System.Collections.Generic;
using System.Text;
using RimWorld;
using Verse;

namespace LuciferiumOverhaul
{
    // Performance diagnosis data (M10): the last slow heal events and a plain-text report for bug reports.
    // Not saved; lives for the session. The kit's diagnosis page (next wave) renders this.
    public static class LODiagnostics
    {
        public struct SlowEvent
        {
            public string pawn;
            public string race;
            public string source;
            public double totalMs, healMs, regrowMs;
            public int tick;
        }

        public const int MaxEvents = 20;
        private static readonly List<SlowEvent> events = new List<SlowEvent>();
        public static IReadOnlyList<SlowEvent> SlowEvents => events;

        public static long ProcCount;
        public static double ProcMsTotal;
        public static double ProcMsMax;

        public static void RecordProc(double ms)
        {
            ProcCount++;
            ProcMsTotal += ms;
            if (ms > ProcMsMax) ProcMsMax = ms;
        }

        public static void RecordSlow(Pawn p, LOHealSource source, double total, double heal, double regrow)
        {
            if (events.Count >= MaxEvents) events.RemoveAt(0);
            events.Add(new SlowEvent
            {
                pawn = p?.LabelShort ?? "?",
                race = p?.def?.defName ?? "?",
                source = source.ToString(),
                totalMs = total, healMs = heal, regrowMs = regrow,
                tick = Find.TickManager?.TicksGame ?? 0,
            });
        }

        public static void Clear()
        {
            events.Clear();
            ProcCount = 0; ProcMsTotal = 0; ProcMsMax = 0;
        }

        public static string MeanMs => ProcCount > 0 ? (ProcMsTotal / ProcCount).ToString("0.000") : "-";

        // Lines for the healing section on the framework's Diagnosis page.
        public static IEnumerable<string> SectionLines()
        {
            yield return "Heal events this session: " + ProcCount + ", mean " + MeanMs + " ms, max " + ProcMsMax.ToString("0.000") + " ms";
            yield return "Slow heal events (over " + LOMod.Cfg.watchdogThresholdMs.ToString("0") + " ms): " + events.Count;
        }

        // The mod's own block of the diagnosis report (English on purpose: it goes into bug reports read by the author).
        public static IEnumerable<string> ReportLines()
        {
            var s = LOMod.Cfg;
            yield return "Derived: " + LOPresets.Summary(s);
            yield return "Heal interval " + s.healIntervalTicks + " ticks (vanilla cadence " + s.useRandomVanillaInterval + "), watchdog " + s.slowProcWatchdog + " (" + s.watchdogThresholdMs + " ms)";
            yield return "Inferior prosthetics come off: " + s.regrowShedInferior + " (types that would: " + string.Join(", ", LOProsthetics.ShedLines()) + ")";
            yield return "Disease lane: diseases " + s.cureDiseases + ", parasites " + s.cureParasites + ", surgery-only " + s.cureChronic + ", modded " + s.cureModded + ", substances " + s.cureSubstances;
            var sb = new StringBuilder("Areas: ");
            foreach (LOArea a in System.Enum.GetValues(typeof(LOArea)))
                sb.Append(a).Append('=').Append(LOAreas.IsOn(a) ? "on" : LOAreas.Works(a) ? "existing-only" : "off").Append(' ');
            yield return sb.ToString().TrimEnd();
            foreach (var l in SectionLines()) yield return l;
            yield return "Race modes:";
            foreach (var r in LORaceModes.ConfigurableRaces())
            {
                var o = LORaceModes.OverrideFor(r);
                yield return "  " + r.defName + ": " + (o != null ? o + " (override)" : LORaceModes.DefaultModeFor(r) + " (default)");
            }
            yield return "Detected Luciferium-related mods:";
            foreach (var line in LOCompat.DetectedSummary()) yield return "  " + line;
            yield return "Slow heal events (last " + MaxEvents + "):";
            if (events.Count == 0) yield return "  none";
            foreach (var e in events)
                yield return $"  tick {e.tick}: {e.pawn} ({e.race}) via {e.source}: {e.totalMs:0.0} ms (heal {e.healMs:0.0}, regrow {e.regrowMs:0.0})";
        }

        public static string BuildReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Luciferium Overhaul report");
            sb.AppendLine("Game version: " + VersionControl.CurrentVersionStringWithRev);
            foreach (var l in ReportLines()) sb.AppendLine(l);
            return sb.ToString();
        }
    }
}
