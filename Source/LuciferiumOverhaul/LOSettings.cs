using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    public enum LOPreset { Vanilla, BetterLuciferium, Crazy, Cheat }

    // Every knob for the unified Luciferium experience. Healing knobs are read live by the heal comp each proc;
    // def-field knobs (mood / capacities / need / withdrawal) are pushed into the live defs by LODefApplier on
    // settings-write and startup — so nothing needs a restart.
    public class LOSettings : ModSettings
    {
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

        // ---- Limb regrow ----
        public bool regrowLimbs = true;
        public float regrowFoodFloorPercent = 20f;   // don't regrow if food need below this % (regrow costs upkeep)
        public float regrowPercentPerDay = 0.03f;     // 0.03 = ~33-day limb

        // ---- Age reversal (advanced, default off) ----
        public bool reduceAge = false;
        public bool increaseAge = false;
        public int optimalAge = 21;
        public bool showAgingMessages = false;

        // ---- Compatibility / performance (not touched by presets) ----
        public bool alienRacesVanillaHealing = false; // true = non-human races (HAR etc.) get only vanilla Luciferium healing
        public bool slowProcWatchdog = true;          // log + auto-disable regrowth on a pawn whose heal events get expensive

        // ---- Debug ----
        public bool debugFastHealing = false;

        // Which preset is currently selected in the UI (bookkeeping only).
        public LOPreset currentPreset = LOPreset.BetterLuciferium;

        // Effective interval in ticks, read live by the comp.
        public int EffectiveHealInterval
        {
            get
            {
                if (debugFastHealing) return 625;                       // ~15 min
                if (useRandomVanillaInterval) return Rand.Range(15, 30) * 60000; // vanilla 15-30 days
                return Mathf.Max(60, healIntervalTicks);
            }
        }

        public void ApplyPreset(LOPreset p)
        {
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
                    healIntervalTicks = 1320000; healMeanPercent = 0.006667f;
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
                    healIntervalTicks = 10000; healMeanPercent = 0.006667f;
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
                    healIntervalTicks = 2500; healMeanPercent = 0.02f;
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
                    healIntervalTicks = 250; healMeanPercent = 1.0f;
                    regrowLimbs = true; regrowFoodFloorPercent = 0f; regrowPercentPerDay = 3.0f;
                    reduceAge = true; increaseAge = true; optimalAge = 25;
                    debugFastHealing = false;
                    break;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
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
            Scribe_Values.Look(ref regrowLimbs, "regrowLimbs", true);
            Scribe_Values.Look(ref regrowFoodFloorPercent, "regrowFoodFloorPercent", 20f);
            Scribe_Values.Look(ref regrowPercentPerDay, "regrowPercentPerDay", 0.03f);
            Scribe_Values.Look(ref reduceAge, "reduceAge", false);
            Scribe_Values.Look(ref increaseAge, "increaseAge", false);
            Scribe_Values.Look(ref optimalAge, "optimalAge", 21);
            Scribe_Values.Look(ref showAgingMessages, "showAgingMessages", false);
            Scribe_Values.Look(ref debugFastHealing, "debugFastHealing", false);
            Scribe_Values.Look(ref alienRacesVanillaHealing, "alienRacesVanillaHealing", false);
            Scribe_Values.Look(ref slowProcWatchdog, "slowProcWatchdog", true);
            Scribe_Values.Look(ref currentPreset, "currentPreset", LOPreset.BetterLuciferium);
        }
    }
}
