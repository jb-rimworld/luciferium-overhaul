using System;
using System.Collections.Generic;
using System.Linq;
using JBFramework;
using Verse;

namespace LuciferiumOverhaul
{
    // 2.1 added fourteen keys (the disease lane and the psychic section). A profile stored by 2.0 has none of them, and a key the
    // profile never stored reads the registered default, which is the Better number. So an old Vanilla, Crazy or Cheat profile would
    // silently start curing flu and buffing psycasters. Once per profile (template and every save) the new keys are written from the
    // preset the old keys are closest to: Vanilla stays stock, Better stays Better. The free-text marker below says it was done.
    public static class LOMigration
    {
        public const string Marker = "lo.migrated21";

        // The keys new in 2.1 (the presets' "psy*", "cure*" and psylinkGrantLevel).
        public static readonly string[] NewKeys =
        {
            "lo.cureDiseases", "lo.cureParasites", "lo.cureChronic", "lo.cureModded", "lo.cureSubstances",
            "lo.psySensitivityOffset", "lo.psyHeatLimitFactor", "lo.psyHeatRecoveryFactor", "lo.psyHeatGainFactor", "lo.psyMeditationOffset",
            "lo.psyfocusFallFactor", "lo.psyfocusRegenPerDay", "lo.psyfocusCostFactor", "lo.psylinkGrantLevel",
        };

        // Better first: it wins every tie (it is also what an untouched profile reads).
        private static readonly (string id, LOPresets.Values v)[] Order =
        {
            ("better", LOPresets.Better), ("vanilla", LOPresets.Vanilla), ("crazy", LOPresets.Crazy), ("cheat", LOPresets.Cheat),
        };

        // The preset whose OLD numbers match the profile best, and how many of them match.
        public static string Nearest(KitProfile p, out LOPresets.Values values, out int matches)
        {
            string bestId = "better"; values = LOPresets.Better; matches = -1;
            foreach (var (id, v) in Order)
            {
                int n = 0;
                foreach (var kv in v)
                    if (!NewKeys.Contains(kv.Key) && Math.Abs(p.Get(kv.Key) - kv.Value) < 1e-3f) n++;
                if (n > matches) { matches = n; bestId = id; values = v; }
            }
            return bestId;
        }

        // Migrates one profile (once). Returns the preset id whose new numbers were written, or null when nothing was to do.
        // The free psylink grant is never taken over: a permanent gift must be switched on by hand, not arrive with an update.
        public static string Run(KitProfile p)
        {
            if (p == null || p.GetText(Marker) != null) return null;
            string id = Nearest(p, out var v, out int matches);
            foreach (var key in NewKeys)
                p.Set(key, key == "lo.psylinkGrantLevel" ? 0f : v[key]);
            p.SetText(Marker, "1");
            LOMod.K?.Log.Info("Core", "Profile from before 2.1: the new disease and psychic numbers follow the " + id + " preset (" + matches + " old numbers match).");
            return id;
        }
    }
}
