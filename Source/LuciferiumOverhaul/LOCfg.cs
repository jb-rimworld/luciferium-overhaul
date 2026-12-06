using JBFramework;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // Read-only view of the current profile (this save, or the template outside a game) with the member names and units of the
    // old LOSettings fields, so the heal engine reads "s.healIntervalTicks" as before. Values come from the JB Framework registry
    // (clamped there); before the mod exists or while it is blocked the registered defaults are returned.
    public sealed class LOCfg
    {
        public static readonly LOCfg I = new LOCfg();
        private LOCfg() { }

        private static bool Ready { get { var k = LOMod.K; return k != null && !k.Blocked; } }
        private static float F(string field)
        {
            string key = "lo." + field;
            if (Ready) return LOMod.K.Get(key);
            return LOMod.Defaults.TryGetValue(key, out var d) ? d : 0f;
        }
        private static bool B(string field) => F(field) >= 0.5f;
        private static int N(string field) => Mathf.RoundToInt(F(field));

        // ---- areas (sections)
        public bool healingEnabled => LOAreas.IsOn(LOArea.Healing);
        public bool regrowLimbs => LOAreas.IsOn(LOArea.Regrowth);
        public bool genesEnabled => LOAreas.IsOn(LOArea.Genes);
        public bool ideologyEnabled => LOAreas.IsOn(LOArea.Ideology);

        // ---- mood and body
        public bool moodEnabled => B("moodEnabled");
        public int moodOffset => N("moodOffset");
        public float painFactor => F("painFactor");
        public float capConsciousness => F("capConsciousness");
        public float capMoving => F("capMoving");
        public float capSight => F("capSight");
        public float capHearing => F("capHearing");
        public float capBloodFiltration => F("capBloodFiltration");
        public float capBloodPumping => F("capBloodPumping");
        public float capMetabolism => F("capMetabolism");
        public float capBreathing => F("capBreathing");

        // ---- dose and withdrawal
        public float needFallPerDay => F("needFallPerDay");
        public float doseNeedOffset => F("doseNeedOffset");
        public bool withdrawalKills => B("withdrawalKills");
        public float withdrawalDeathMtbDays => F("withdrawalDeathMtbDays");
        public float withdrawalBerserkMtbDays => F("withdrawalBerserkMtbDays");
        public float withdrawalPainOffset => F("withdrawalPainOffset");
        public bool wearOffEnabled => B("wearOffEnabled");
        public float wearOffDays => F("wearOffDays");          // 0 = automatic

        // ---- healing
        public bool healPermanent => B("healPermanent");
        public bool healChronic => B("healChronic");
        public bool healToxic => B("healToxic");
        public bool healTraumaSavant => B("healTraumaSavant");
        public bool cureDiseases => B("cureDiseases");
        public bool cureParasites => B("cureParasites");
        public bool cureChronic => B("cureChronic");
        public bool cureModded => B("cureModded");
        public bool cureSubstances => B("cureSubstances");
        public bool cureAddictions => B("cureAddictions");
        public bool instantCure => B("instantCure");
        public bool preferSevereFirst => B("preferSevereFirst");
        public bool freezeChronicProgress => B("freezeChronicProgress");
        public float healMeanPercent => F("healMeanPercent");
        public bool useRandomVanillaInterval => B("useRandomVanillaInterval");
        public float healIntervalHours => F("healIntervalHours");
        public int healIntervalTicks => Mathf.Clamp(Mathf.RoundToInt(healIntervalHours * 2500f), 60, 1800000);
        public int healMessageMode => N("healMessages");
        public bool reduceAge => B("reduceAge");
        public bool increaseAge => B("increaseAge");
        public int optimalAge => N("optimalAge");
        public float ageGapPercentPerDay => F("ageGapPercentPerDay") * 100f;   // old unit: percent
        public bool showAgingMessages => B("showAgingMessages");

        // ---- regrowth
        public float regrowPercentPerDay => F("regrowPercentPerDay");
        public float regrowFoodFloorPercent => F("regrowFoodFloorPercent") * 100f;   // old unit: percent
        public float regrowNutritionPerPercent => F("regrowNutritionPerPercent");
        public bool regrowNeedsSource => B("regrowNeedsSource");
        public bool regrowSkipSurgical => B("regrowSkipSurgical");
        public bool regrowShedInferior => B("regrowShedInferior");
        public bool regrowSeveral => B("regrowSeveral");
        public bool respectIdeology => B("respectIdeology");

        // ---- genes
        public bool genesOnNPCs => B("genesOnNPCs");
        public bool genesInGenepacks => B("genesInGenepacks");
        public float hostGenePowerPercent => F("hostGenePowerPercent") * 100f;     // old unit: percent
        public bool hostGeneHeals => B("hostGeneHeals");
        public bool regenGeneRegrowsLimbs => B("regenGeneRegrowsLimbs");
        public float stableNeedFloorPercent => F("stableNeedFloorPercent") * 100f; // old unit: percent
        public bool scarlessUseEngine => B("scarlessUseEngine");
        public int scarlessHealIntervalTicks => Mathf.Clamp(Mathf.RoundToInt(F("scarlessHealIntervalDays") * 60000f), 2500, 1800000);

        // ---- ideology
        public float ideoMoodPercent => F("ideoMoodPercent") * 100f;
        public float ideoOpinionPercent => F("ideoOpinionPercent") * 100f;
        public bool ideoCommunionNonUserPenalty => B("ideoCommunionNonUserPenalty");
        public bool preceptsOnNPCs => B("preceptsOnNPCs");

        // ---- psychic powers (Royalty): fractions, 1 = 100 %
        public float psySensitivityOffset => F("psySensitivityOffset");
        public float psyHeatLimitFactor => F("psyHeatLimitFactor");
        public float psyHeatRecoveryFactor => F("psyHeatRecoveryFactor");
        public float psyHeatGainFactor => F("psyHeatGainFactor");
        public float psyMeditationOffset => F("psyMeditationOffset");
        public float psyfocusFallFactor => F("psyfocusFallFactor");
        public float psyfocusRegenPerDay => F("psyfocusRegenPerDay");
        public float psyfocusCostFactor => F("psyfocusCostFactor");
        public int psylinkGrantLevel => N("psylinkGrantLevel");

        // ---- races, general
        public LORaceMode alienHumanlikeMode => (LORaceMode)Mathf.Clamp(N("alienHumanlikeMode"), 0, 2);
        public bool alienRacesVanillaHealing => B("alienRacesVanillaHealing");
        public bool offStopsAll => B("offStopsAll");
        public bool compatWarnings => B("compatWarnings");
        public bool slowProcWatchdog => B("slowProcWatchdog");
        public float watchdogThresholdMs => F("watchdogThresholdMs");
        public bool debugFastHealing => B("debugFastHealing");

        // ---- derived numbers
        public int EffectiveHealInterval
        {
            get
            {
                if (debugFastHealing) return 625;
                if (useRandomVanillaInterval) return Rand.Range(15, 30) * 60000;
                return healIntervalTicks;
            }
        }

        public float MeanHealIntervalTicks => debugFastHealing ? 625f : useRandomVanillaInterval ? 22.5f * 60000f : healIntervalTicks;

        public float DaysPerDose => needFallPerDay <= 0f ? float.PositiveInfinity : Mathf.Clamp01(doseNeedOffset) / needFallPerDay;

        public float EffectiveWearOffDays
        {
            get
            {
                if (wearOffDays > 0f) return Mathf.Clamp(wearOffDays, 0.5f, 60f);
                float d = DaysPerDose;
                return float.IsInfinity(d) ? float.PositiveInfinity : Mathf.Clamp(d, 1f, 60f);
            }
        }
    }
}
