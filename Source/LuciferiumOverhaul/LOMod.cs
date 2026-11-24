using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    public class LOMod : Mod
    {
        public static LOSettings Settings;

        public LOMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<LOSettings>();
        }

        public override string SettingsCategory() => "Luciferium Overhaul";

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var s = Settings;

            // Header: preset picker.
            var top = new Listing_Standard { maxOneColumn = true };
            top.Begin(new Rect(inRect.x, inRect.y, inRect.width, 92f));
            top.Label("Luciferium Overhaul — one drug, every knob. Changes apply instantly, no restart.");
            if (top.ButtonTextLabeled("Preset", s.currentPreset.ToString()))
            {
                var opts = new List<FloatMenuOption>();
                foreach (LOPreset p in Enum.GetValues(typeof(LOPreset)))
                {
                    LOPreset captured = p;
                    opts.Add(new FloatMenuOption(PresetLabel(captured), () =>
                    {
                        s.ApplyPreset(captured);
                        LODefApplier.ApplyAll();
                    }));
                }
                Find.WindowStack.Add(new FloatMenu(opts));
            }
            top.Label(PresetDesc(s.currentPreset));
            top.End();

            // Scrollable body.
            Rect outRect = new Rect(inRect.x, inRect.y + 96f, inRect.width, inRect.height - 96f);
            Rect viewRect = new Rect(0f, 0f, outRect.width - 20f, 1650f);
            Widgets.BeginScrollView(outRect, ref scroll, viewRect);
            var l = new Listing_Standard { maxOneColumn = true };
            l.Begin(viewRect);

            Header(l, "Mood");
            Check(l, "Give a mood bonus while on Luciferium", ref s.moodEnabled,
                "Vanilla Luciferium gives no mood. Turn this on for the 'nanomachines, son' feel.");
            if (s.moodEnabled)
                IntSlider(l, "Mood offset", ref s.moodOffset, -100, 100);

            Header(l, "Body enhancement (while high)");
            Slider(l, "Pain factor (lower = less pain)", ref s.painFactor, 0f, 1f, "{0:0.00}");
            Slider(l, "Consciousness", ref s.capConsciousness, 0f, 2f, "+{0:0.00}");
            Slider(l, "Moving", ref s.capMoving, 0f, 2f, "+{0:0.00}");
            Slider(l, "Sight", ref s.capSight, 0f, 2f, "+{0:0.00}");
            Slider(l, "Hearing", ref s.capHearing, 0f, 2f, "+{0:0.00}");
            Slider(l, "Blood filtration", ref s.capBloodFiltration, 0f, 3f, "+{0:0.00}");
            Slider(l, "Blood pumping", ref s.capBloodPumping, 0f, 2f, "+{0:0.00}");
            Slider(l, "Metabolism", ref s.capMetabolism, 0f, 2f, "+{0:0.00}");
            Slider(l, "Breathing", ref s.capBreathing, 0f, 2f, "+{0:0.00}");

            Header(l, "Dose & withdrawal");
            Slider(l, "Need fall per day (lower = a dose lasts longer; 0 = never need one)", ref s.needFallPerDay, 0f, 0.3f, "{0:0.000}");
            Slider(l, "Need refilled per dose", ref s.doseNeedOffset, 0.1f, 1f, "{0:0.00}");
            Check(l, "Withdrawal is lethal (going without a dose kills)", ref s.withdrawalKills,
                "Off = the mechanites never kill and never drive the pawn permanently insane (cheat).");
            if (s.withdrawalKills)
            {
                Slider(l, "Mean days to death when in withdrawal", ref s.withdrawalDeathMtbDays, 1f, 120f, "{0:0} d");
                Slider(l, "Berserk frequency in withdrawal (mean days; 0 = never)", ref s.withdrawalBerserkMtbDays, 0f, 10f, "{0:0.0} d");
                Slider(l, "Withdrawal pain", ref s.withdrawalPainOffset, 0f, 1f, "+{0:0.00}");
            }

            Header(l, "Healing");
            Check(l, "Heal while on Luciferium", ref s.healingEnabled, null);
            if (s.healingEnabled)
            {
                Check(l, "   Heal permanent injuries & scars", ref s.healPermanent, null);
                Check(l, "   Heal chronic diseases", ref s.healChronic, "Bad back, cataracts, carcinoma, etc.");
                Check(l, "   Heal toxic damage (cirrhosis, chemical damage)", ref s.healToxic, null);
                Check(l, "   Heal trauma savant", ref s.healTraumaSavant, null);
                Check(l, "   Also cure OTHER drug addictions & tolerances", ref s.cureAddictions,
                    "Extension: the mechanites also clean out non-Luciferium addictions and drug tolerances over time.");
                Check(l, "   Cure the whole wound at once (off = heal gradually in ticks)", ref s.instantCure,
                    "On = each heal event fully removes one condition (vanilla style / cheat). Off = shave it down bit by bit.");
                Check(l, "   Heal the worst condition first (off = random)", ref s.preferSevereFirst, null);
                Check(l, "   Use vanilla 15-30 day cadence", ref s.useRandomVanillaInterval,
                    "On = one heal event every 15-30 in-game days like stock Luciferium. Off = use the interval below.");
                if (!s.useRandomVanillaInterval)
                    IntSlider(l, "   Ticks between heal events (2500 = 1h, 10000 = 4h)", ref s.healIntervalTicks, 60, 120000);
                if (!s.instantCure)
                    Slider(l, "   Heal per event (% of part max HP)", ref s.healMeanPercent, 0.001f, 1f, "{0:0.0%}");
            }

            Header(l, "Limb regrowth");
            Check(l, "Regrow missing limbs & organs", ref s.regrowLimbs, null);
            if (s.regrowLimbs)
            {
                Slider(l, "   Regrow speed (% of limb per day)", ref s.regrowPercentPerDay, 0.01f, 5f, "{0:0.0%}");
                Slider(l, "   Don't regrow while food need below", ref s.regrowFoodFloorPercent, 0f, 100f, "{0:0}%");
            }

            Header(l, "Age reversal (advanced)");
            Check(l, "Reverse aging toward optimal age", ref s.reduceAge, "Older pawns get biologically younger over time.");
            Check(l, "Advance aging toward optimal age", ref s.increaseAge, "Younger pawns mature faster toward optimal age.");
            if (s.reduceAge || s.increaseAge)
            {
                IntSlider(l, "   Optimal biological age", ref s.optimalAge, 13, 100);
                Check(l, "   Show a message on each age change", ref s.showAgingMessages, null);
            }

            Header(l, "Compatibility & performance");
            Check(l, "Alien races (HAR etc.) use vanilla Luciferium healing only", ref s.alienRacesVanillaHealing,
                "On = pawns of any race other than the vanilla human get stock Luciferium healing (one full cure every 15-30 days, " +
                "no limb regrowth, no age change). Mood, buffs and withdrawal still apply. Use this if a race mod reacts badly to the extra healing.");
            Check(l, "Performance watchdog", ref s.slowProcWatchdog,
                "Times every heal event. If one keeps getting expensive on a pawn (or a limb keeps vanishing and regrowing), " +
                "limb regrowth is switched off for that pawn and a warning naming the pawn and race is written to the log.");

            Header(l, "Debug");
            Check(l, "Fast healing (heal every ~15 min for testing)", ref s.debugFastHealing, null);

            l.End();
            Widgets.EndScrollView();
        }

        public override void WriteSettings()
        {
            base.WriteSettings();
            LODefApplier.ApplyAll();
        }

        // --- small UI helpers ---
        private Vector2 scroll;

        private static void Header(Listing_Standard l, string text)
        {
            l.Gap(8f);
            Text.Font = GameFont.Medium;
            l.Label(text);
            Text.Font = GameFont.Small;
            l.GapLine(4f);
        }

        private static void Check(Listing_Standard l, string label, ref bool val, string tip)
        {
            l.CheckboxLabeled(label, ref val, tip);
        }

        private static void Slider(Listing_Standard l, string label, ref float val, float min, float max, string fmt)
        {
            l.Label(label + ":  " + string.Format(fmt, val));
            val = l.Slider(val, min, max);
        }

        private static void IntSlider(Listing_Standard l, string label, ref int val, int min, int max)
        {
            l.Label(label + ":  " + val);
            val = Mathf.RoundToInt(l.Slider(val, min, max));
        }

        private static string PresetLabel(LOPreset p)
        {
            switch (p)
            {
                case LOPreset.Vanilla: return "Vanilla";
                case LOPreset.BetterLuciferium: return "Better Luciferium";
                case LOPreset.Crazy: return "Crazy Luciferium";
                case LOPreset.Cheat: return "Cheat Luciferium";
                default: return p.ToString();
            }
        }

        private static string PresetDesc(LOPreset p)
        {
            switch (p)
            {
                case LOPreset.Vanilla: return "Stock behaviour: no mood, one full cure every 15-30 days, no limb regrow, standard buffs and lethal withdrawal.";
                case LOPreset.BetterLuciferium: return "Light mood boost, stronger buffs, doses last longer, gradual tick-healing of scars/chronic/toxic (worst first), slow limb regrow.";
                case LOPreset.Crazy: return "Everything strong but not game-breaking: big buffs, fast healing, ~10-day limb regrow, cures other addictions, milder withdrawal.";
                case LOPreset.Cheat: return "God mode: never need a dose, non-lethal withdrawal, wounds cured in seconds, near-instant limb regrow, max buffs.";
                default: return "";
            }
        }
    }
}
