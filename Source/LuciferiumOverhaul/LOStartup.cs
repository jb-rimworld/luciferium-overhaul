using System;
using System.Collections.Generic;
using Verse;

namespace LuciferiumOverhaul
{
    // Runs after all defs load (and after any XML comp swaps from the old mods): replaces whatever
    // permanent-heal comp is on LuciferiumHigh with ours, adds the wear-off comp, then pushes the settings into the defs.
    [StaticConstructorOnStartup]
    public static class LOStartup
    {
        static LOStartup()
        {
            try
            {
                SwapHealComp();
                LODefApplier.ApplyAll();
                LOCompat.LogDetected();
                LongEventHandler.ExecuteWhenFinished(LOCompat.MaybeShowWarningDialog);
                Log.Message("[LuciferiumOverhaul] Startup complete.");
            }
            catch (Exception e)
            {
                Log.Error("[LuciferiumOverhaul] Startup failed: " + e);
            }
        }

        private static bool IsReplaceable(HediffCompProperties c)
        {
            if (c == null) return false;
            if (c is HediffCompProperties_LOHeal) return true; // a previous copy of ours
            if (c.GetType() == typeof(HediffCompProperties_HealPermanentWounds)) return true; // vanilla
            if (c.compClass == typeof(HediffComp_HealPermanentWounds)) return true; // vanilla comp under another props class
            string n1 = c.GetType().Name, n2 = c.compClass?.Name ?? "";
            return n1.Contains("LuciferiumHeal") || n2.Contains("LuciferiumHeal"); // Luci Heals More
        }

        private static void SwapHealComp()
        {
            var luciHigh = DefDatabase<HediffDef>.GetNamedSilentFail("LuciferiumHigh");
            if (luciHigh == null)
            {
                Log.Warning("[LuciferiumOverhaul] HediffDef 'LuciferiumHigh' not found — healing disabled.");
                return;
            }
            if (luciHigh.comps == null) luciHigh.comps = new List<HediffCompProperties>();

            // Exactly one heal comp (ours) drives LuciferiumHigh. Removed comps are named in the log (B12); unknown
            // subclasses from other mods are kept and reported, since they may do more than healing.
            var removed = new List<string>();
            for (int i = luciHigh.comps.Count - 1; i >= 0; i--)
            {
                var c = luciHigh.comps[i];
                if (IsReplaceable(c))
                {
                    if (!(c is HediffCompProperties_LOHeal)) removed.Add(c.GetType().FullName + " -> " + c.compClass?.FullName);
                    luciHigh.comps.RemoveAt(i);
                }
                else if (c is HediffCompProperties_HealPermanentWounds || typeof(HediffComp_HealPermanentWounds).IsAssignableFrom(c?.compClass ?? typeof(object)))
                {
                    Log.Warning("[LuciferiumOverhaul] Another mod adds a permanent-wound healer to LuciferiumHigh (" + c.GetType().FullName +
                                "). It was kept; pawns may be healed twice.");
                }
            }
            if (removed.Count > 0)
                Log.Message("[LuciferiumOverhaul] Replaced heal comps on LuciferiumHigh: " + string.Join("; ", removed));

            // Comps are instantiated per hediff from def.comps at creation time, so mutating the list is enough.
            luciHigh.comps.Add(new HediffCompProperties_LOHeal { source = LOHealSource.Drug });
            if (!luciHigh.comps.Exists(c => c is HediffCompProperties_LOWearOff))
                luciHigh.comps.Add(new HediffCompProperties_LOWearOff());
        }
    }
}
