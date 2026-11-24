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

        // Plain text for "copy report". English on purpose: it goes into bug reports read by the author.
        public static string BuildReport()
        {
            var s = LOMod.Settings;
            var sb = new StringBuilder();
            sb.AppendLine("Luciferium Overhaul report");
            sb.AppendLine("Game version: " + VersionControl.CurrentVersionStringWithRev);
            sb.AppendLine("DLC: Royalty=" + ModsConfig.RoyaltyActive + " Ideology=" + ModsConfig.IdeologyActive + " Biotech=" + ModsConfig.BiotechActive +
                          " Anomaly=" + ModsConfig.AnomalyActive + " Odyssey=" + ModsConfig.OdysseyActive);
            if (s != null)
            {
                sb.AppendLine("Preset: " + s.currentPreset + " | heal interval " + s.healIntervalTicks + " ticks | regrow " + s.regrowLimbs +
                              " | watchdog " + s.slowProcWatchdog + " (" + s.watchdogThresholdMs + " ms)");
                foreach (LOArea a in System.Enum.GetValues(typeof(LOArea)))
                    sb.Append(a).Append('=').Append(LOAreas.IsOn(a) ? "on" : "off").Append(' ');
                sb.AppendLine();
            }
            sb.AppendLine("Heal procs this session: " + ProcCount + ", mean " + (ProcCount > 0 ? (ProcMsTotal / ProcCount).ToString("0.000") : "-") +
                          " ms, max " + ProcMsMax.ToString("0.000") + " ms");
            sb.AppendLine("Race modes:");
            foreach (var r in LORaceModes.ConfigurableRaces())
            {
                var probeMode = s != null && s.raceModeOverrides.TryGetValue(r.defName, out var o) ? o + " (override)" : LORaceModes.DefaultModeFor(r) + " (default)";
                sb.AppendLine("  " + r.defName + ": " + probeMode);
            }
            sb.AppendLine("Detected mods:");
            foreach (var line in LOCompat.DetectedSummary()) sb.AppendLine("  " + line);
            sb.AppendLine("Slow heal events (last " + MaxEvents + "):");
            if (events.Count == 0) sb.AppendLine("  none");
            foreach (var e in events)
                sb.AppendLine($"  tick {e.tick}: {e.pawn} ({e.race}) via {e.source}: {e.totalMs:0.0} ms (heal {e.healMs:0.0}, regrow {e.regrowMs:0.0})");
            return sb.ToString();
        }
    }
}
