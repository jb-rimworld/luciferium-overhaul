using System.Collections.Generic;
using System.Linq;
using JBFramework;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // Custom pages of the settings window: the per-race mode list (with search) and the performance diagnosis.
    // Both run inside the framework's UI fence; all texts are Keyed (LO_Page_*).
    public static class LOPages
    {
        private static Vector2 raceScroll, perfScroll;
        private static string raceFilter = "";
        private const float RowH = 32f;
        // height of the race list inside the Alien races page: intro, search, header and about nine rows (the list scrolls)
        public const float RaceListHeight = 460f;

        // height of the shed list inside the Limb regrowth page (intro line plus a few wrapped lines)
        public const float ShedListHeight = 110f;
        private static Vector2 shedScroll;
        private static List<string> shedSrc;   // the cached list the texts below were built from (a new list = defs reloaded)
        private static string shedText, shedIntro;

        // ------------------------------------------------------------------------------------------------ Shed list (read-only)
        // The artificial part types of the loaded mods that would come off, with their efficiency; everything else stays.
        public static void DrawShedList(Rect area)
        {
            var lines = LOProsthetics.ShedLines();
            if (!ReferenceEquals(lines, shedSrc))
            {
                shedSrc = lines;
                shedText = lines.Count == 0 ? "LO_Page_ShedNone".Translate().ToString() : string.Join(", ", lines);
                shedIntro = "LO_Page_ShedIntro".Translate(lines.Count.Named("COUNT")).ToString();
            }
            string text = shedText, intro = shedIntro;
            float introH = KitStyle.Paragraph(area.x, area.y, area.width, intro, KitStyle.Grey) + 4f;
            var outR = new Rect(area.x, area.y + introH, area.width, Mathf.Max(20f, area.height - introH));
            float h = Text.CalcHeight(text, outR.width - 18f);
            var view = new Rect(0f, 0f, outR.width - 18f, Mathf.Max(h, 20f));
            Widgets.BeginScrollView(outR, ref shedScroll, view);
            Widgets.Label(new Rect(0f, 0f, view.width, h), text);
            Widgets.EndScrollView();
        }

        // ------------------------------------------------------------------------------------------------ Races
        public static void DrawRaces(Rect area)
        {
            float y = area.y;
            // drawn inside the Alien races page (KitPage.EmbedInSection); the framework says above that it applies to every game
            y += KitStyle.Paragraph(area.x, y, area.width, "LO_Page_RacesIntro".Translate(), KitStyle.Grey) + 8f;

            // search field
            var searchR = new Rect(area.x, y, Mathf.Min(320f, area.width), 30f);
            Widgets.Label(new Rect(searchR.x, searchR.y + 4f, 90f, 24f), "LO_Page_Search".Translate());
            raceFilter = Widgets.TextField(new Rect(searchR.x + 94f, searchR.y, searchR.width - 94f, 30f), raceFilter ?? "");
            y += 38f;

            var races = LORaceModes.ConfigurableRaces().ToList();
            string f = (raceFilter ?? "").Trim();
            if (f.Length > 0)
                races = races.Where(r => (r.label ?? "").IndexOf(f, System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         r.defName.IndexOf(f, System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         (r.modContentPack?.Name ?? "").IndexOf(f, System.StringComparison.OrdinalIgnoreCase) >= 0).ToList();

            float modeW = Mathf.Clamp(area.width * 0.28f, 150f, 230f);
            float nameW = area.width - modeW - 20f;
            KitStyle.LabelColored(new Rect(area.x, y, nameW, 22f), "LO_Page_RaceCol".Translate(), KitStyle.DimGrey);
            KitStyle.LabelColored(new Rect(area.x + nameW, y, modeW, 22f), "LO_Page_ModeCol".Translate(), KitStyle.DimGrey);
            y += 24f;

            var outR = new Rect(area.x, y, area.width, area.yMax - y);
            var view = new Rect(0f, 0f, outR.width - 18f, Mathf.Max(races.Count * RowH + 4f, 30f));
            Widgets.BeginScrollView(outR, ref raceScroll, view);
            if (races.Count == 0) Widgets.Label(new Rect(0f, 0f, view.width, 26f), "LO_Page_NoRaces".Translate());
            var dupLabels = new HashSet<string>(races.GroupBy(x => x.label ?? "").Where(g => g.Count() > 1).Select(g => g.Key));
            for (int i = 0; i < races.Count; i++)
            {
                var r = races[i];
                var row = new Rect(0f, i * RowH, view.width, RowH);
                if (i % 2 == 1) Widgets.DrawBoxSolid(row, new Color(1f, 1f, 1f, 0.03f));
                string src = r.modContentPack?.Name ?? "?";
                Text.Anchor = TextAnchor.MiddleLeft;
                string name = r.LabelCap.ToString() + (dupLabels.Contains(r.label ?? "") ? " (" + r.defName + ")" : "");
                Widgets.Label(new Rect(row.x + 4f, row.y, nameW * 0.55f - 4f, RowH), name.Truncate(nameW * 0.55f - 8f));
                Text.Anchor = TextAnchor.UpperLeft;
                KitStyle.LabelColored(new Rect(row.x + 4f + nameW * 0.55f, row.y + 8f, nameW * 0.45f - 8f, RowH), src.Truncate(nameW * 0.45f - 8f), KitStyle.DimGrey, TextAnchor.UpperLeft, GameFont.Tiny);

                var ov = LORaceModes.OverrideFor(r);
                var def = LORaceModes.DefaultModeFor(r);
                string label = ov != null ? ModeLabel(ov.Value) : "LO_Page_DefaultMode".Translate(ModeLabel(def)).ToString();
                var btn = new Rect(row.x + nameW, row.y + 3f, modeW, RowH - 6f);
                if (Widgets.ButtonText(btn, label.Truncate(modeW - 10f)))
                {
                    var opts = new List<FloatMenuOption>
                    {
                        new FloatMenuOption("LO_Page_DefaultMode".Translate(ModeLabel(def)), () => LORaceModes.SetOverride(r, null)),
                    };
                    foreach (LORaceMode m in System.Enum.GetValues(typeof(LORaceMode)))
                    {
                        var mm = m;
                        opts.Add(new FloatMenuOption(ModeLabel(mm), () => LORaceModes.SetOverride(r, mm)));
                    }
                    Find.WindowStack.Add(new FloatMenu(opts));
                }
                TooltipHandler.TipRegion(row, r.defName + " (" + src + ")");
            }
            Widgets.EndScrollView();
        }

        public static string ModeLabel(LORaceMode m) => ("LO_RaceMode_" + m).Translate();

        // ------------------------------------------------------------------------------------------------ Luciferium mods
        // The known-mod data (Common/Defs/KnownMods_LO.xml): what each related mod does together with this one, and whether it is active.
        public static void DrawKnownMods(Rect area)
        {
            var defs = DefDatabase<LOKnownModDef>.AllDefsListForReading;
            float y = area.y, w = area.width;
            y += KitStyle.Paragraph(area.x, y, w, "LO_Page_ModsIntro".Translate(), KitStyle.Grey) + 8f;
            var outR = new Rect(area.x, y, w, area.yMax - y);
            float rowsH = 0f;
            float viewW = outR.width - 18f;
            foreach (var d in defs) rowsH += RowHeight(d, viewW);
            var view = new Rect(0f, 0f, viewW, Mathf.Max(rowsH, 30f));
            Widgets.BeginScrollView(outR, ref modsScroll, view);
            float ry = 0f;
            foreach (var d in defs)
            {
                var active = d.FindActive();
                float h = RowHeight(d, viewW);
                var row = new Rect(0f, ry, viewW, h);
                if (active != null) Widgets.DrawBoxSolid(row, new Color(1f, 1f, 1f, 0.04f));
                string head = d.LabelCap + "  ·  " + ("LO_KnownKind_" + d.kind).Translate();
                Widgets.Label(new Rect(4f, ry + 2f, viewW * 0.7f, 24f), head.Truncate(viewW * 0.7f));
                KitStyle.LabelColored(new Rect(viewW * 0.7f, ry + 2f, viewW * 0.3f - 4f, 24f),
                    active != null ? "LO_Page_ModActive".Translate().ToString() : "LO_Page_ModAbsent".Translate().ToString(),
                    active != null ? (d.kind == LOKnownModKind.Replaced ? KitStyle.Accent : KitStyle.Good) : KitStyle.DimGrey, TextAnchor.UpperRight);
                Text.Font = GameFont.Tiny;
                GUI.color = KitStyle.Grey;
                Widgets.Label(new Rect(4f, ry + 26f, viewW - 8f, h - 28f), d.description ?? "");
                GUI.color = Color.white;
                Text.Font = GameFont.Small;
                ry += h;
            }
            Widgets.EndScrollView();
        }

        private static Vector2 modsScroll;

        private static float RowHeight(LOKnownModDef d, float w)
        {
            Text.Font = GameFont.Tiny;
            float h = Text.CalcHeight(d.description ?? "", w - 8f);
            Text.Font = GameFont.Small;
            return 32f + h;
        }

        // ------------------------------------------------------------------------------------------------ Performance
        public static void DrawPerf(Rect area)
        {
            var s = LOMod.Cfg;
            var outR = area;
            var events = LODiagnostics.SlowEvents;
            float viewH = 260f + events.Count * 24f;
            var view = new Rect(0f, 0f, outR.width - 18f, viewH);
            Widgets.BeginScrollView(outR, ref perfScroll, view);
            float y = 0f, w = view.width;
            y += KitStyle.Paragraph(0f, y, w, "LO_Page_PerfIntro".Translate(), KitStyle.Grey) + 6f;
            y += KitStyle.Section(0f, y, w, "LO_Page_PerfNow".Translate());
            y += KitStyle.Paragraph(0f, y, w, "LO_Page_PerfProcs".Translate(LODiagnostics.ProcCount.ToString(), LODiagnostics.MeanMs,
                LODiagnostics.ProcMsMax.ToString("0.000")), Color.white) + 4f;
            y += KitStyle.Paragraph(0f, y, w, "LO_Page_PerfWatchdog".Translate(
                (s.slowProcWatchdog ? "LO_On" : "LO_Off").Translate(), s.watchdogThresholdMs.ToString("0")), Color.white) + 4f;
            y += KitStyle.Paragraph(0f, y, w, "LO_Page_PerfDerived".Translate(LOPresets.SummaryLocalized(s)), KitStyle.Grey) + 8f;

            y += KitStyle.Section(0f, y, w, "LO_Page_PerfSlow".Translate(LODiagnostics.MaxEvents));
            if (events.Count == 0) { y += KitStyle.Paragraph(0f, y, w, "LO_Page_PerfNoSlow".Translate(), KitStyle.Good) + 4f; }
            for (int i = events.Count - 1; i >= 0; i--)
            {
                var e = events[i];
                string line = "LO_Page_PerfEvent".Translate(e.pawn, e.race, e.source, e.totalMs.ToString("0.0"), e.healMs.ToString("0.0"), e.regrowMs.ToString("0.0"));
                Widgets.Label(new Rect(0f, y, w, 24f), line.Truncate(w));
                y += 24f;
            }
            y += 8f;
            float bw = Mathf.Min(260f, w);
            if (Widgets.ButtonText(new Rect(0f, y, bw, 32f), "LO_Page_CopyReport".Translate()))
            {
                GUIUtility.systemCopyBuffer = LODiagnostics.BuildReport();
                Messages.Message("LO_Page_Copied".Translate(), RimWorld.MessageTypeDefOf.NeutralEvent, false);
            }
            if (Widgets.ButtonText(new Rect(bw + 10f, y, Mathf.Min(200f, w - bw - 10f), 32f), "LO_Page_ClearStats".Translate()))
                LODiagnostics.Clear();
            Widgets.EndScrollView();
        }
    }
}
