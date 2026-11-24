using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // Interim settings window. The JB.Kit window replaces it in the next wave; until then every row reads its label
    // and tooltip from Keyed strings "LO_Set_<field>" / "LO_Set_<field>_Desc", which the kit registration can reuse.
    public class LOMod : Mod
    {
        public static LOSettings Settings;

        public LOMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<LOSettings>();
        }

        public override string SettingsCategory() => "LO_ModName".Translate();

        private Vector2 scroll;
        private float contentHeight = 2400f;
        private string lastFingerprint;
        private float applyAt = -1f;
        private const float ApplyDebounceSeconds = 0.3f;

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var s = Settings;

            // Header: preset picker.
            var top = new Listing_Standard { maxOneColumn = true };
            top.Begin(new Rect(inRect.x, inRect.y, inRect.width, 92f));
            top.Label("LO_WindowHeader".Translate());
            if (top.ButtonTextLabeled("LO_Preset".Translate(), PresetLabel(s.currentPreset)))
            {
                var opts = new List<FloatMenuOption>();
                foreach (LOPreset p in Enum.GetValues(typeof(LOPreset)))
                {
                    if (p == LOPreset.Custom) continue;
                    LOPreset captured = p;
                    opts.Add(new FloatMenuOption(PresetLabel(captured), () =>
                    {
                        s.ApplyPreset(captured);
                        LODefApplier.ApplyAll();
                        lastFingerprint = s.Fingerprint();
                    }));
                }
                Find.WindowStack.Add(new FloatMenu(opts));
            }
            top.Label(PresetDesc(s.currentPreset));
            top.End();

            // Scrollable body; the view height is the measured content height of the previous frame (B3).
            Rect outRect = new Rect(inRect.x, inRect.y + 96f, inRect.width, inRect.height - 96f);
            Rect viewRect = new Rect(0f, 0f, outRect.width - 20f, Mathf.Max(contentHeight, outRect.height));
            Widgets.BeginScrollView(outRect, ref scroll, viewRect);
            var l = new Listing_Standard { maxOneColumn = true };
            l.Begin(new Rect(0f, 0f, viewRect.width, 100000f));

            Header(l, "LO_Hdr_Mood");
            Check(l, "moodEnabled", ref s.moodEnabled);
            if (s.moodEnabled) IntSlider(l, "moodOffset", ref s.moodOffset, -100, 100);

            Header(l, "LO_Hdr_Body");
            Slider(l, "painFactor", ref s.painFactor, 0f, 1f, "{0:0.00}");
            Slider(l, "capConsciousness", ref s.capConsciousness, 0f, 2f, "+{0:0.00}");
            Slider(l, "capMoving", ref s.capMoving, 0f, 2f, "+{0:0.00}");
            Slider(l, "capSight", ref s.capSight, 0f, 2f, "+{0:0.00}");
            Slider(l, "capHearing", ref s.capHearing, 0f, 2f, "+{0:0.00}");
            Slider(l, "capBloodFiltration", ref s.capBloodFiltration, 0f, 3f, "+{0:0.00}");
            Slider(l, "capBloodPumping", ref s.capBloodPumping, 0f, 2f, "+{0:0.00}");
            Slider(l, "capMetabolism", ref s.capMetabolism, 0f, 2f, "+{0:0.00}");
            Slider(l, "capBreathing", ref s.capBreathing, 0f, 2f, "+{0:0.00}");

            Header(l, "LO_Hdr_Dose");
            Slider(l, "needFallPerDay", ref s.needFallPerDay, 0f, 0.3f, "{0:0.000}");
            Slider(l, "doseNeedOffset", ref s.doseNeedOffset, 0.1f, 1f, "{0:0.00}");
            l.Label("LO_DerivedDose".Translate(float.IsInfinity(s.DaysPerDose) ? "∞" : s.DaysPerDose.ToString("0.0")));
            Check(l, "withdrawalKills", ref s.withdrawalKills);
            if (s.withdrawalKills) Slider(l, "withdrawalDeathMtbDays", ref s.withdrawalDeathMtbDays, 1f, 120f, "{0:0} d");
            // Berserk and pain apply whether or not withdrawal is lethal (B4).
            Slider(l, "withdrawalBerserkMtbDays", ref s.withdrawalBerserkMtbDays, 0f, 10f, "{0:0.0} d");
            Slider(l, "withdrawalPainOffset", ref s.withdrawalPainOffset, 0f, 1f, "+{0:0.00}");

            Header(l, "LO_Hdr_Healing");
            Check(l, "healingEnabled", ref s.healingEnabled);
            if (s.healingEnabled)
            {
                Check(l, "healPermanent", ref s.healPermanent);
                Check(l, "healChronic", ref s.healChronic);
                Check(l, "healToxic", ref s.healToxic);
                Check(l, "healTraumaSavant", ref s.healTraumaSavant);
                Check(l, "cureAddictions", ref s.cureAddictions);
                Check(l, "instantCure", ref s.instantCure);
                Check(l, "preferSevereFirst", ref s.preferSevereFirst);
                Check(l, "freezeChronicProgress", ref s.freezeChronicProgress);
                Check(l, "useRandomVanillaInterval", ref s.useRandomVanillaInterval);
                if (!s.useRandomVanillaInterval)
                    IntSlider(l, "healIntervalTicks", ref s.healIntervalTicks, 60, 120000);
                if (!s.instantCure)
                    Slider(l, "healMeanPercent", ref s.healMeanPercent, 0.001f, 1f, "{0:0.0%}");
                IntSlider(l, "healMessageMode", ref s.healMessageMode, 0, 2);
            }

            Header(l, "LO_Hdr_Regrow");
            Check(l, "regrowLimbs", ref s.regrowLimbs);
            if (s.regrowLimbs)
            {
                Slider(l, "regrowPercentPerDay", ref s.regrowPercentPerDay, 0.01f, 5f, "{0:0.0%}");
                Slider(l, "regrowFoodFloorPercent", ref s.regrowFoodFloorPercent, 0f, 100f, "{0:0}%");
                Slider(l, "regrowNutritionPerPercent", ref s.regrowNutritionPerPercent, 0f, 0.2f, "{0:0.000}");
                Check(l, "regrowNeedsSource", ref s.regrowNeedsSource);
                Check(l, "regrowSkipSurgical", ref s.regrowSkipSurgical);
            }
            Check(l, "respectIdeology", ref s.respectIdeology);

            Header(l, "LO_Hdr_Age");
            Check(l, "reduceAge", ref s.reduceAge);
            Check(l, "increaseAge", ref s.increaseAge);
            if (s.reduceAge || s.increaseAge)
            {
                IntSlider(l, "optimalAge", ref s.optimalAge, 13, 100);
                Slider(l, "ageGapPercentPerDay", ref s.ageGapPercentPerDay, 0.1f, 20f, "{0:0.0}%");
                Check(l, "showAgingMessages", ref s.showAgingMessages);
            }

            Header(l, "LO_Hdr_Genes");
            if (!ModsConfig.BiotechActive) l.Label("LO_NeedsBiotech".Translate());
            Check(l, "genesEnabled", ref s.genesEnabled);
            Check(l, "genesOnNPCs", ref s.genesOnNPCs);
            Slider(l, "hostGenePowerPercent", ref s.hostGenePowerPercent, 0f, 100f, "{0:0}%");
            Check(l, "hostGeneHeals", ref s.hostGeneHeals);
            Check(l, "regenGeneRegrowsLimbs", ref s.regenGeneRegrowsLimbs);
            Slider(l, "stableNeedFloorPercent", ref s.stableNeedFloorPercent, 2f, 9f, "{0:0}%");
            Check(l, "wearOffEnabled", ref s.wearOffEnabled);
            Slider(l, "wearOffDays", ref s.wearOffDays, -1f, 60f, "{0:0.0} d");
            Check(l, "scarlessUseEngine", ref s.scarlessUseEngine);
            if (s.scarlessUseEngine) IntSlider(l, "scarlessHealIntervalTicks", ref s.scarlessHealIntervalTicks, 2500, 1800000);

            Header(l, "LO_Hdr_Ideology");
            if (!ModsConfig.IdeologyActive) l.Label("LO_NeedsIdeology".Translate());
            Check(l, "ideologyEnabled", ref s.ideologyEnabled);
            Slider(l, "ideoMoodPercent", ref s.ideoMoodPercent, 0f, 300f, "{0:0}%");
            Slider(l, "ideoOpinionPercent", ref s.ideoOpinionPercent, 0f, 300f, "{0:0}%");
            Check(l, "ideoCommunionNonUserPenalty", ref s.ideoCommunionNonUserPenalty);

            Header(l, "LO_Hdr_Compat");
            Check(l, "alienRacesVanillaHealing", ref s.alienRacesVanillaHealing);
            Check(l, "slowProcWatchdog", ref s.slowProcWatchdog);
            Slider(l, "watchdogThresholdMs", ref s.watchdogThresholdMs, 5f, 200f, "{0:0} ms");
            Check(l, "compatWarnings", ref s.compatWarnings);

            Header(l, "LO_Hdr_Debug");
            Check(l, "debugFastHealing", ref s.debugFastHealing);

            contentHeight = l.CurHeight + 12f;
            l.End();
            Widgets.EndScrollView();

            // Live apply (B2): any change is pushed into the defs 0.3 s after the last edit, and the preset label
            // switches to Custom when the values no longer match a preset (B1).
            string fp = s.Fingerprint();
            if (lastFingerprint == null) lastFingerprint = fp;
            else if (fp != lastFingerprint)
            {
                lastFingerprint = fp;
                s.RefreshPresetState();
                applyAt = Time.realtimeSinceStartup + ApplyDebounceSeconds;
            }
            if (applyAt > 0f && Time.realtimeSinceStartup >= applyAt)
            {
                applyAt = -1f;
                LODefApplier.ApplyAll();
            }
        }

        public override void WriteSettings()
        {
            base.WriteSettings();
            applyAt = -1f;
            LODefApplier.ApplyAll();
        }

        // --- small UI helpers ---
        private static string Lbl(string field) => ("LO_Set_" + field).Translate();
        private static string Tip(string field)
        {
            string key = "LO_Set_" + field + "_Desc";
            return key.CanTranslate() ? key.Translate().ToString() : null;
        }

        private static void Header(Listing_Standard l, string key)
        {
            l.Gap(8f);
            Text.Font = GameFont.Medium;
            l.Label(key.Translate());
            Text.Font = GameFont.Small;
            l.GapLine(4f);
        }

        private static void Check(Listing_Standard l, string field, ref bool val)
        {
            l.CheckboxLabeled(Lbl(field), ref val, Tip(field));
        }

        private static void Slider(Listing_Standard l, string field, ref float val, float min, float max, string fmt)
        {
            l.Label(Lbl(field) + ":  " + string.Format(fmt, val), -1f, (TipSignal?)Tip(field));
            val = l.Slider(val, min, max);
        }

        private static void IntSlider(Listing_Standard l, string field, ref int val, int min, int max)
        {
            l.Label(Lbl(field) + ":  " + val, -1f, (TipSignal?)Tip(field));
            val = Mathf.RoundToInt(l.Slider(val, min, max));
        }

        public static string PresetLabel(LOPreset p) => ("LO_Preset_" + p).Translate();
        public static string PresetDesc(LOPreset p) => ("LO_Preset_" + p + "_Desc").Translate();
    }
}
