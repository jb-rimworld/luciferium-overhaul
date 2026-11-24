using RimWorld;
using Verse;

namespace LuciferiumOverhaul
{
    // Switchable feature areas. The settings kit (next wave) shows one master switch per area;
    // LOAreas.IsOn is the single function every piece of code asks.
    public enum LOArea
    {
        Mood,            // mood thought while high
        Healing,         // heal engine on the drug
        Regrowth,        // limb regrowth by the drug
        Aging,           // age reversal / advance
        Genes,           // Biotech gene family + xenotype (needs Biotech)
        WearOff,         // the high fades on non-addicted pawns
        ScarlessParity,  // vanilla scarless gene runs the heal engine (needs Biotech)
        Ideology,        // Luciferium precepts (needs Ideology)
        CompatWarnings,  // warning about replaced Luciferium mods
        Watchdog,        // performance watchdog
    }

    public static class LOAreas
    {
        public static bool IsOn(LOArea area)
        {
            var s = LOMod.Settings;
            if (s == null) return false;
            switch (area)
            {
                case LOArea.Mood: return s.moodEnabled && s.moodOffset != 0;
                case LOArea.Healing: return s.healingEnabled;
                case LOArea.Regrowth: return s.regrowLimbs;
                case LOArea.Aging: return s.reduceAge || s.increaseAge;
                case LOArea.Genes: return s.genesEnabled && ModsConfig.BiotechActive;
                case LOArea.WearOff: return s.wearOffEnabled;
                case LOArea.ScarlessParity: return s.scarlessUseEngine && ModsConfig.BiotechActive;
                case LOArea.Ideology: return s.ideologyEnabled && ModsConfig.IdeologyActive;
                case LOArea.CompatWarnings: return s.compatWarnings;
                case LOArea.Watchdog: return s.slowProcWatchdog;
                default: return false;
            }
        }
    }
}
