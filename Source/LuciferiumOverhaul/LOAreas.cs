using Verse;

namespace LuciferiumOverhaul
{
    // Switchable feature areas. Sections of the JB Framework window (mood, healing, regrowth, genes, ideology, races) plus a few
    // switches of the general page. LOAreas is the single place every piece of code asks.
    public enum LOArea
    {
        Mood,            // mood thought and body buffs while high          (section mood)
        Healing,         // heal engine                                     (section healing)
        Regrowth,        // limb regrowth                                   (section regrowth)
        Aging,           // age reversal / advance                          (section healing + its switches)
        Genes,           // Biotech gene family + xenotype                  (section genes, needs Biotech)
        WearOff,         // the high fades on non-addicted pawns            (general switch)
        ScarlessParity,  // vanilla scarless gene runs the heal engine      (section genes + its switch)
        Ideology,        // Luciferium precepts                             (section ideology, needs Ideology)
        CompatWarnings,  // warning about replaced Luciferium mods          (general switch)
        Watchdog,        // performance watchdog                            (general switch)
        Races,           // per-race healing modes                          (section races)
        Psychic,         // psycaster buffs, neural heat, psyfocus, psylink  (section psychic, needs Royalty)
    }

    public static class LOAreas
    {
        public static string SectionOf(LOArea a)
        {
            switch (a)
            {
                case LOArea.Mood: return LOMod.SecMood;
                case LOArea.Healing: case LOArea.Aging: return LOMod.SecHealing;
                case LOArea.Regrowth: return LOMod.SecRegrowth;
                case LOArea.Genes: case LOArea.ScarlessParity: return LOMod.SecGenes;
                case LOArea.Ideology: return LOMod.SecIdeology;
                case LOArea.Races: return LOMod.SecRaces;
                case LOArea.Psychic: return LOMod.SecPsychic;
                default: return JBFramework.KitMod.Core;
            }
        }

        // On: new effects of the area may start now (section available, not paused, switched on, plus the area's own switch).
        public static bool IsOn(LOArea area)
        {
            var k = LOMod.K;
            if (k == null || k.Blocked) return false;
            var s = LOMod.Cfg;
            switch (area)
            {
                case LOArea.Mood: return k.On(LOMod.SecMood) && s.moodEnabled && s.moodOffset != 0;
                case LOArea.Healing: return k.On(LOMod.SecHealing);
                case LOArea.Regrowth: return k.On(LOMod.SecRegrowth);
                case LOArea.Aging: return k.On(LOMod.SecHealing) && (s.reduceAge || s.increaseAge);
                case LOArea.Genes: return k.On(LOMod.SecGenes);
                case LOArea.WearOff: return s.wearOffEnabled;
                case LOArea.ScarlessParity: return k.On(LOMod.SecGenes) && s.scarlessUseEngine;
                case LOArea.Ideology: return k.On(LOMod.SecIdeology);
                case LOArea.CompatWarnings: return s.compatWarnings;
                case LOArea.Watchdog: return s.slowProcWatchdog;
                case LOArea.Races: return k.On(LOMod.SecRaces);
                case LOArea.Psychic: return k.On(LOMod.SecPsychic) && ModsConfig.RoyaltyActive;
                default: return false;
            }
        }

        // Works: what already exists in the save (carried genes, adopted precepts, a limb already regrowing) keeps working while its
        // area is switched off, unless "Switched-off areas also stop working" is on (PLAN G13a). Never true when the DLC is missing
        // or the area paused itself after errors.
        public static bool Works(LOArea area)
        {
            if (IsOn(area)) return true;
            var k = LOMod.K;
            if (k == null || k.Blocked || LOMod.Cfg.offStopsAll) return false;
            string sec = SectionOf(area);
            if (sec == JBFramework.KitMod.Core) return false;
            if (k.IsPaused(sec)) return false;
            // switched off by the player (not unavailable): WhyOff is the "switched off" text only in that case
            return k.Current.SectionOn(sec) == false && Available(sec);
        }

        private static bool Available(string sec)
        {
            if (sec == LOMod.SecGenes) return ModsConfig.BiotechActive;
            if (sec == LOMod.SecIdeology) return ModsConfig.IdeologyActive;
            if (sec == LOMod.SecPsychic) return ModsConfig.RoyaltyActive;
            return true;
        }
    }
}
