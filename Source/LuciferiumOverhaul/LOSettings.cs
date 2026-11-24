using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // Custom is appended last so enum values saved by older versions keep their meaning.
    public enum LOPreset { Vanilla, BetterLuciferium, Crazy, Cheat, Custom }

    // Healing mode per race. Full = this mod's engine, Vanilla = stock Luciferium (one cure every 15-30 days),
    // Off = no Luciferium healing at all (buffs, mood and withdrawal still apply).
    public enum LORaceMode { Full, Vanilla, Off }

    // Every knob for the unified Luciferium experience. Healing knobs are read live by the heal engine each proc;
    // def-field knobs (mood / capacities / need / withdrawal / genes / thoughts) are pushed into the live defs by
    // LODefApplier on startup, on every change in the settings window (debounced) and on settings-write.
    public class LOSettings : ModSettings
    {
        public const int CurrentSettingsVersion = 2;
        public int settingsVersion = CurrentSettingsVersion;

        // ---- Mood ----
        public bool moodEnabled = true;
        public int moodOffset = 15;            // -100..+100

        // ---- Body high (LuciferiumHigh stage capMods + pain) ----
        public float painFactor = 0.7f;
        public float capConsciousness = 0.20f;
        public float capMoving = 0.10f;
        public float capSight = 0.20f;
        public float capHearing = 0.10f;
        public float capBloodFiltration = 0.80f;
        public float capBloodPumping = 0.25f;
        public float capMetabolism = 0.30f;
        public float capBreathing = 0.20f;

        // ---- Dose / need ----
        public float needFallPerDay = 0.10f;   // vanilla 0.15
        public float doseNeedOffset = 0.9f;     // refill per pill

        // ---- Withdrawal lethality ----
        public bool withdrawalKills = true;
        public float withdrawalDeathMtbDays = 10f;
        public float withdrawalBerserkMtbDays = 0.4f;   // <= 0 -> no berserk
        public float withdrawalPainOffset = 0.4f;

        // ---- Healing ----
        public bool healingEnabled = true;
        public bool healPermanent = true;
        public bool healChronic = true;
        public bool healToxic = true;             // Cirrhosis + ChemicalDamage
        public bool healTraumaSavant = false;
        public bool cureAddictions = false;       // extension: mechanites clean out other drug addictions/tolerances
        public bool instantCure = false;          // true = fully cure the picked hediff each proc; false = gradual chip
        public bool preferSevereFirst = true;     // heal the worst condition first instead of random ("acute preferred")
        public int healIntervalTicks = 10000;     // ticks between heal procs (10000 = ~4h)
        public bool useRandomVanillaInterval = false; // vanilla 15-30 day random cadence
        public float healMeanPercent = 0.006667f; // mean heal per proc (fraction of part max HP; deviation = half)
        public bool freezeChronicProgress = true; // chronic conditions cannot get worse while a heal source is active
        public int healMessageMode = 1;           // 0 = never, 1 = only when heal events are at least 1 h apart, 2 = always

        // ---- Limb regrow ----
        public bool regrowLimbs = true;
        public float regrowFoodFloorPercent = 20f;   // don't regrow if food need below this % (regrow costs upkeep)
        public float regrowPercentPerDay = 0.03f;     // 0.03 = ~33-day limb
        public float regrowNutritionPerPercent = 0.02f; // nutrition drained per 1 % of a part's HP regrown
        public bool regrowNeedsSource = true;         // a regrowing part pauses when no regrowing source is active
        public bool regrowSkipSurgical = true;        // parts removed by surgery (or a blinding ritual) stay removed
        public bool respectIdeology = true;           // no eye regrowth for blindness-approving ideos, scarifications stay

        // ---- Age reversal (advanced, default off) ----
        public bool reduceAge = false;
        public bool increaseAge = false;
        public int optimalAge = 21;
        public bool showAgingMessages = false;
        public float ageGapPercentPerDay = 1f;       // % of the gap to the optimal age closed per day (reduce)

        // ---- Biotech genes ----
        public bool genesEnabled = true;
        public bool genesOnNPCs = false;             // genes / xenotype may generate on NPCs and in genepacks
        public float hostGenePowerPercent = 35f;     // buffs and heal frequency of the mechanite host gene vs. the drug
        public bool hostGeneHeals = true;
        public bool regenGeneRegrowsLimbs = true;
        public float stableNeedFloorPercent = 8f;    // stable mechanites keep the Luciferium need at least this high
        public bool wearOffEnabled = true;           // the high fades on pawns who are not addicted (impervious etc.)
        public float wearOffDays = -1f;              // <= 0 = automatic (one dose)

        // ---- Scarless gene parity ----
        public bool scarlessUseEngine = false;
        public int scarlessHealIntervalTicks = 60000;

        // ---- Ideology ----
        public bool ideologyEnabled = true;
        public float ideoMoodPercent = 100f;
        public float ideoOpinionPercent = 100f;
        public bool ideoCommunionNonUserPenalty = true;

        // ---- Compatibility / performance (not touched by presets) ----
        public bool alienRacesVanillaHealing = false; // legacy: every non-human race gets vanilla healing
        public LORaceMode alienHumanlikeMode = LORaceMode.Vanilla; // default for humanlike races with a non-human body
        public Dictionary<string, LORaceMode> raceModeOverrides = new Dictionary<string, LORaceMode>();
        public bool slowProcWatchdog = true;          // log + auto-disable regrowth on a pawn whose heal events get expensive
        public float watchdogThresholdMs = 20f;
        public bool compatWarnings = true;
        public string lastCompatWarningSignature = "";

        // ---- Debug ----
        public bool debugFastHealing = false;

        // Which preset is currently selected in the UI (bookkeeping only). Custom when any preset field differs.
        public LOPreset currentPreset = LOPreset.BetterLuciferium;

        // Effective interval in ticks, read live by the engine.
        public int EffectiveHealInterval
        {
            get
            {
                if (debugFastHealing) return 625;                       // ~15 min
                if (useRandomVanillaInterval) return Rand.Range(15, 30) * 60000; // vanilla 15-30 days
                return Mathf.Max(60, healIntervalTicks);
            }
        }

        // Mean interval for derived numbers (no randomness).
        public float MeanHealIntervalTicks => debugFastHealing ? 625f : useRandomVanillaInterval ? 22.5f * 60000f : Mathf.Max(60, healIntervalTicks);

        // Days one dose lasts (need from full to empty). Infinity when the need never falls.
        public float DaysPerDose => needFallPerDay <= 0f ? float.PositiveInfinity : Mathf.Clamp01(doseNeedOffset) / needFallPerDay;

        public float EffectiveWearOffDays
        {
            get
            {
                if (wearOffDays > 0f) return wearOffDays;
                float d = DaysPerDose;
                return float.IsInfinity(d) ? float.PositiveInfinity : Mathf.Clamp(d, 1f, 60f);
            }
        }

        // ------------------------------------------------------------------ presets
        // Every field a preset writes. Used to detect "Custom" (B1). Keep in sync with ApplyPreset.
        private static readonly string[] PresetFieldNames =
        {
            "moodEnabled", "moodOffset", "painFactor", "capConsciousness", "capMoving", "capSight", "capHearing",
            "capBloodFiltration", "capBloodPumping", "capMetabolism", "capBreathing", "needFallPerDay", "doseNeedOffset",
            "withdrawalKills", "withdrawalDeathMtbDays", "withdrawalBerserkMtbDays", "withdrawalPainOffset",
            "healingEnabled", "healPermanent", "healChronic", "healToxic", "healTraumaSavant", "cureAddictions",
            "instantCure", "preferSevereFirst", "useRandomVanillaInterval", "healIntervalTicks", "healMeanPercent",
            "freezeChronicProgress", "regrowLimbs", "regrowFoodFloorPercent", "regrowPercentPerDay",
            "reduceAge", "increaseAge", "optimalAge", "debugFastHealing",
        };

        private static FieldInfo[] presetFields;
        private static FieldInfo[] PresetFields
        {
            get
            {
                if (presetFields == null)
                {
                    var list = new List<FieldInfo>();
                    foreach (var n in PresetFieldNames)
                    {
                        var f = typeof(LOSettings).GetField(n, BindingFlags.Public | BindingFlags.Instance);
                        if (f != null) list.Add(f);
                    }
                    presetFields = list.ToArray();
                }
                return presetFields;
            }
        }

        private static bool SameValue(object a, object b)
        {
            if (a is float fa && b is float fb) return Mathf.Abs(fa - fb) < 0.00001f;
            return Equals(a, b);
        }

        // True when every preset-controlled field equals what ApplyPreset(p) would write.
        public bool Matches(LOPreset p)
        {
            if (p == LOPreset.Custom) return false;
            var probe = new LOSettings();
            probe.ApplyPreset(p);
            foreach (var f in PresetFields)
                if (!SameValue(f.GetValue(this), f.GetValue(probe))) return false;
            return true;
        }

        // Sets currentPreset to the preset the values match, or Custom (B1). Cheap enough to call on every change.
        public void RefreshPresetState()
        {
            if (currentPreset != LOPreset.Custom && Matches(currentPreset)) return;
            foreach (LOPreset p in new[] { LOPreset.BetterLuciferium, LOPreset.Vanilla, LOPreset.Crazy, LOPreset.Cheat })
            {
                if (Matches(p)) { currentPreset = p; return; }
            }
            currentPreset = LOPreset.Custom;
        }

        // A string that changes whenever any setting changes. The window compares it frame to frame to push changes live.
        public string Fingerprint()
        {
            var sb = new StringBuilder(512);
            foreach (var f in typeof(LOSettings).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (f.Name == "currentPreset" || f.Name == "lastCompatWarningSignature") continue;
                var v = f.GetValue(this);
                if (v is Dictionary<string, LORaceMode> d)
                {
                    foreach (var kv in d) sb.Append(kv.Key).Append('=').Append((int)kv.Value).Append(',');
                }
                else sb.Append(v);
                sb.Append('|');
            }
            return sb.ToString();
        }

        public void ApplyPreset(LOPreset p)
        {
            if (p == LOPreset.Custom) { currentPreset = p; return; }
            currentPreset = p;
            switch (p)
            {
                case LOPreset.Vanilla:
                    moodEnabled = false; moodOffset = 0;
                    painFactor = 0.8f; capConsciousness = 0.10f; capMoving = 0.05f; capSight = 0.15f; capHearing = 0f;
                    capBloodFiltration = 0.70f; capBloodPumping = 0.15f; capMetabolism = 0.20f; capBreathing = 0.10f;
                    needFallPerDay = 0.15f; doseNeedOffset = 0.9f;
                    withdrawalKills = true; withdrawalDeathMtbDays = 10f; withdrawalBerserkMtbDays = 0.4f; withdrawalPainOffset = 0.4f;
                    healingEnabled = true; healPermanent = true; healChronic = true; healToxic = false; healTraumaSavant = false;
                    cureAddictions = false; instantCure = true; preferSevereFirst = false; useRandomVanillaInterval = true;
                    healIntervalTicks = 1320000; healMeanPercent = 0.006667f; freezeChronicProgress = false;
                    regrowLimbs = false; regrowFoodFloorPercent = 20f; regrowPercentPerDay = 0.03f;
                    reduceAge = false; increaseAge = false; optimalAge = 21;
                    debugFastHealing = false;
                    break;

                case LOPreset.BetterLuciferium:
                    moodEnabled = true; moodOffset = 15;
                    painFactor = 0.7f; capConsciousness = 0.20f; capMoving = 0.10f; capSight = 0.20f; capHearing = 0.10f;
                    capBloodFiltration = 0.80f; capBloodPumping = 0.25f; capMetabolism = 0.30f; capBreathing = 0.20f;
                    needFallPerDay = 0.10f; doseNeedOffset = 0.9f;
                    withdrawalKills = true; withdrawalDeathMtbDays = 10f; withdrawalBerserkMtbDays = 0.4f; withdrawalPainOffset = 0.4f;
                    healingEnabled = true; healPermanent = true; healChronic = true; healToxic = true; healTraumaSavant = false;
                    cureAddictions = false; instantCure = false; preferSevereFirst = true; useRandomVanillaInterval = false;
                    healIntervalTicks = 10000; healMeanPercent = 0.006667f; freezeChronicProgress = true;
                    regrowLimbs = true; regrowFoodFloorPercent = 20f; regrowPercentPerDay = 0.03f;
                    reduceAge = false; increaseAge = false; optimalAge = 21;
                    debugFastHealing = false;
                    break;

                case LOPreset.Crazy:
                    moodEnabled = true; moodOffset = 30;
                    painFactor = 0.5f; capConsciousness = 0.40f; capMoving = 0.20f; capSight = 0.40f; capHearing = 0.30f;
                    capBloodFiltration = 1.00f; capBloodPumping = 0.40f; capMetabolism = 0.50f; capBreathing = 0.40f;
                    needFallPerDay = 0.07f; doseNeedOffset = 0.9f;
                    withdrawalKills = true; withdrawalDeathMtbDays = 30f; withdrawalBerserkMtbDays = 1.0f; withdrawalPainOffset = 0.2f;
                    healingEnabled = true; healPermanent = true; healChronic = true; healToxic = true; healTraumaSavant = true;
                    cureAddictions = true; instantCure = false; preferSevereFirst = true; useRandomVanillaInterval = false;
                    healIntervalTicks = 2500; healMeanPercent = 0.02f; freezeChronicProgress = true;
                    regrowLimbs = true; regrowFoodFloorPercent = 20f; regrowPercentPerDay = 0.10f;
                    reduceAge = true; increaseAge = false; optimalAge = 25;
                    debugFastHealing = false;
                    break;

                case LOPreset.Cheat:
                    moodEnabled = true; moodOffset = 50;
                    painFactor = 0.0f; capConsciousness = 1.00f; capMoving = 0.50f; capSight = 1.00f; capHearing = 1.00f;
                    capBloodFiltration = 2.00f; capBloodPumping = 1.00f; capMetabolism = 1.00f; capBreathing = 1.00f;
                    needFallPerDay = 0.0f; doseNeedOffset = 0.9f;
                    withdrawalKills = false; withdrawalDeathMtbDays = 999999f; withdrawalBerserkMtbDays = 0f; withdrawalPainOffset = 0f;
                    healingEnabled = true; healPermanent = true; healChronic = true; healToxic = true; healTraumaSavant = true;
                    cureAddictions = true; instantCure = true; preferSevereFirst = true; useRandomVanillaInterval = false;
                    healIntervalTicks = 250; healMeanPercent = 1.0f; freezeChronicProgress = true;
                    regrowLimbs = true; regrowFoodFloorPercent = 0f; regrowPercentPerDay = 3.0f;
                    reduceAge = true; increaseAge = true; optimalAge = 25;
                    debugFastHealing = false;
                    break;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref settingsVersion, "settingsVersion", 1);
            Scribe_Values.Look(ref moodEnabled, "moodEnabled", true);
            Scribe_Values.Look(ref moodOffset, "moodOffset", 15);
            Scribe_Values.Look(ref painFactor, "painFactor", 0.7f);
            Scribe_Values.Look(ref capConsciousness, "capConsciousness", 0.20f);
            Scribe_Values.Look(ref capMoving, "capMoving", 0.10f);
            Scribe_Values.Look(ref capSight, "capSight", 0.20f);
            Scribe_Values.Look(ref capHearing, "capHearing", 0.10f);
            Scribe_Values.Look(ref capBloodFiltration, "capBloodFiltration", 0.80f);
            Scribe_Values.Look(ref capBloodPumping, "capBloodPumping", 0.25f);
            Scribe_Values.Look(ref capMetabolism, "capMetabolism", 0.30f);
            Scribe_Values.Look(ref capBreathing, "capBreathing", 0.20f);
            Scribe_Values.Look(ref needFallPerDay, "needFallPerDay", 0.10f);
            Scribe_Values.Look(ref doseNeedOffset, "doseNeedOffset", 0.9f);
            Scribe_Values.Look(ref withdrawalKills, "withdrawalKills", true);
            Scribe_Values.Look(ref withdrawalDeathMtbDays, "withdrawalDeathMtbDays", 10f);
            Scribe_Values.Look(ref withdrawalBerserkMtbDays, "withdrawalBerserkMtbDays", 0.4f);
            Scribe_Values.Look(ref withdrawalPainOffset, "withdrawalPainOffset", 0.4f);
            Scribe_Values.Look(ref healingEnabled, "healingEnabled", true);
            Scribe_Values.Look(ref healPermanent, "healPermanent", true);
            Scribe_Values.Look(ref healChronic, "healChronic", true);
            Scribe_Values.Look(ref healToxic, "healToxic", true);
            Scribe_Values.Look(ref healTraumaSavant, "healTraumaSavant", false);
            Scribe_Values.Look(ref cureAddictions, "cureAddictions", false);
            Scribe_Values.Look(ref instantCure, "instantCure", false);
            Scribe_Values.Look(ref preferSevereFirst, "preferSevereFirst", true);
            Scribe_Values.Look(ref healIntervalTicks, "healIntervalTicks", 10000);
            Scribe_Values.Look(ref useRandomVanillaInterval, "useRandomVanillaInterval", false);
            Scribe_Values.Look(ref healMeanPercent, "healMeanPercent", 0.006667f);
            Scribe_Values.Look(ref freezeChronicProgress, "freezeChronicProgress", true);
            Scribe_Values.Look(ref healMessageMode, "healMessageMode", 1);
            Scribe_Values.Look(ref regrowLimbs, "regrowLimbs", true);
            Scribe_Values.Look(ref regrowFoodFloorPercent, "regrowFoodFloorPercent", 20f);
            Scribe_Values.Look(ref regrowPercentPerDay, "regrowPercentPerDay", 0.03f);
            Scribe_Values.Look(ref regrowNutritionPerPercent, "regrowNutritionPerPercent", 0.02f);
            Scribe_Values.Look(ref regrowNeedsSource, "regrowNeedsSource", true);
            Scribe_Values.Look(ref regrowSkipSurgical, "regrowSkipSurgical", true);
            Scribe_Values.Look(ref respectIdeology, "respectIdeology", true);
            Scribe_Values.Look(ref reduceAge, "reduceAge", false);
            Scribe_Values.Look(ref increaseAge, "increaseAge", false);
            Scribe_Values.Look(ref optimalAge, "optimalAge", 21);
            Scribe_Values.Look(ref showAgingMessages, "showAgingMessages", false);
            Scribe_Values.Look(ref ageGapPercentPerDay, "ageGapPercentPerDay", 1f);
            Scribe_Values.Look(ref genesEnabled, "genesEnabled", true);
            Scribe_Values.Look(ref genesOnNPCs, "genesOnNPCs", false);
            Scribe_Values.Look(ref hostGenePowerPercent, "hostGenePowerPercent", 35f);
            Scribe_Values.Look(ref hostGeneHeals, "hostGeneHeals", true);
            Scribe_Values.Look(ref regenGeneRegrowsLimbs, "regenGeneRegrowsLimbs", true);
            Scribe_Values.Look(ref stableNeedFloorPercent, "stableNeedFloorPercent", 8f);
            Scribe_Values.Look(ref wearOffEnabled, "wearOffEnabled", true);
            Scribe_Values.Look(ref wearOffDays, "wearOffDays", -1f);
            Scribe_Values.Look(ref scarlessUseEngine, "scarlessUseEngine", false);
            Scribe_Values.Look(ref scarlessHealIntervalTicks, "scarlessHealIntervalTicks", 60000);
            Scribe_Values.Look(ref ideologyEnabled, "ideologyEnabled", true);
            Scribe_Values.Look(ref ideoMoodPercent, "ideoMoodPercent", 100f);
            Scribe_Values.Look(ref ideoOpinionPercent, "ideoOpinionPercent", 100f);
            Scribe_Values.Look(ref ideoCommunionNonUserPenalty, "ideoCommunionNonUserPenalty", true);
            Scribe_Values.Look(ref debugFastHealing, "debugFastHealing", false);
            Scribe_Values.Look(ref alienRacesVanillaHealing, "alienRacesVanillaHealing", false);
            Scribe_Values.Look(ref alienHumanlikeMode, "alienHumanlikeMode", LORaceMode.Vanilla);
            Scribe_Collections.Look(ref raceModeOverrides, "raceModeOverrides", LookMode.Value, LookMode.Value);
            Scribe_Values.Look(ref slowProcWatchdog, "slowProcWatchdog", true);
            Scribe_Values.Look(ref watchdogThresholdMs, "watchdogThresholdMs", 20f);
            Scribe_Values.Look(ref compatWarnings, "compatWarnings", true);
            Scribe_Values.Look(ref lastCompatWarningSignature, "lastCompatWarningSignature", "");
            Scribe_Values.Look(ref currentPreset, "currentPreset", LOPreset.BetterLuciferium);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (raceModeOverrides == null) raceModeOverrides = new Dictionary<string, LORaceMode>();
                if (settingsVersion < 2)
                {
                    // v1 had no Custom state: the stored preset may lie (B1). Re-derive it from the values.
                    RefreshPresetState();
                    settingsVersion = CurrentSettingsVersion;
                }
                ClampAll();
            }
        }

        // Hard limits, applied on load and before values are pushed into defs.
        public void ClampAll()
        {
            moodOffset = Mathf.Clamp(moodOffset, -100, 100);
            healIntervalTicks = Mathf.Clamp(healIntervalTicks, 60, 1800000);
            regrowNutritionPerPercent = Mathf.Clamp(regrowNutritionPerPercent, 0f, 0.2f);
            ageGapPercentPerDay = Mathf.Clamp(ageGapPercentPerDay, 0.1f, 20f);
            hostGenePowerPercent = Mathf.Clamp(hostGenePowerPercent, 0f, 100f);
            stableNeedFloorPercent = Mathf.Clamp(stableNeedFloorPercent, 2f, 9f);
            if (wearOffDays > 0f) wearOffDays = Mathf.Clamp(wearOffDays, 0.5f, 60f);
            scarlessHealIntervalTicks = Mathf.Clamp(scarlessHealIntervalTicks, 2500, 1800000);
            ideoMoodPercent = Mathf.Clamp(ideoMoodPercent, 0f, 300f);
            ideoOpinionPercent = Mathf.Clamp(ideoOpinionPercent, 0f, 300f);
            watchdogThresholdMs = Mathf.Clamp(watchdogThresholdMs, 5f, 200f);
            healMessageMode = Mathf.Clamp(healMessageMode, 0, 2);
        }
    }
}
