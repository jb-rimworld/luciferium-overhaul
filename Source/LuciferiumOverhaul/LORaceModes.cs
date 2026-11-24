using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace LuciferiumOverhaul
{
    // Per-race healing mode (M10). Explicit overrides win; otherwise:
    //  - the legacy switch "alien races use vanilla healing" sends every non-human race to Vanilla (old behaviour);
    //  - humans, and humanlike races that use the human body, get Full;
    //  - other humanlike races (HAR aliens with their own body) get alienHumanlikeMode (default Vanilla);
    //  - animals, mechanoids and everything else get Full (as before).
    public static class LORaceModes
    {
        public static LORaceMode? OverrideFor(ThingDef race)
        {
            var x = LOMod.Extra;
            if (race == null || x?.raceModeOverrides == null) return null;
            return x.raceModeOverrides.TryGetValue(race.defName, out var o) ? o : (LORaceMode?)null;
        }

        private static readonly Dictionary<ThingDef, LORaceMode> Cache = new Dictionary<ThingDef, LORaceMode>();

        public static void ClearCache() => Cache.Clear();

        public static LORaceMode ModeFor(Pawn p)
        {
            if (p?.def == null) return LORaceMode.Full;
            if (!LOAreas.IsOn(LOArea.Races)) return LORaceMode.Full;   // area off: every race heals like a human
            if (Cache.TryGetValue(p.def, out var m)) return m;
            m = Compute(p.def);
            Cache[p.def] = m;
            return m;
        }

        public static LORaceMode DefaultModeFor(ThingDef race)
        {
            var s = LOMod.Cfg;
            if (race == null || s == null) return LORaceMode.Full;
            if (race == ThingDefOf.Human) return LORaceMode.Full;
            if (s.alienRacesVanillaHealing) return LORaceMode.Vanilla;
            var rp = race.race;
            if (rp != null && rp.Humanlike)
                return rp.body == BodyDefOf.Human ? LORaceMode.Full : s.alienHumanlikeMode;
            return LORaceMode.Full;
        }

        private static LORaceMode Compute(ThingDef race)
        {
            var x = LOMod.Extra;
            if (x?.raceModeOverrides != null && x.raceModeOverrides.TryGetValue(race.defName, out var o)) return o;
            return DefaultModeFor(race);
        }

        // Every race the player may want to configure: humanlike races, sorted, humans first.
        public static IEnumerable<ThingDef> ConfigurableRaces() =>
            DefDatabase<ThingDef>.AllDefsListForReading
                .Where(d => d.category == ThingCategory.Pawn && d.race != null && d.race.Humanlike)
                .OrderBy(d => d == ThingDefOf.Human ? 0 : 1).ThenBy(d => d.label);

        public static void SetOverride(ThingDef race, LORaceMode? mode)
        {
            var x = LOMod.Extra;
            if (x == null || race == null) return;
            if (mode == null) x.raceModeOverrides.Remove(race.defName);
            else x.raceModeOverrides[race.defName] = mode.Value;
            ClearCache();
            LOMod.K?.WriteSettings();
        }
    }
}
