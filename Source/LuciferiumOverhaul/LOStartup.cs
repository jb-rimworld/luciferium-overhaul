using System;
using System.Collections.Generic;
using Verse;

namespace LuciferiumOverhaul
{
    // Runs after all defs load (and after any XML comp swaps from the old mods): replaces whatever
    // permanent-heal comp is on LuciferiumHigh with ours, then pushes the current settings into the live defs.
    [StaticConstructorOnStartup]
    public static class LOStartup
    {
        static LOStartup()
        {
            try
            {
                SwapHealComp();
                LODefApplier.ApplyAll();
                Log.Message("[LuciferiumOverhaul] Startup complete.");
            }
            catch (Exception e)
            {
                Log.Error("[LuciferiumOverhaul] Startup failed: " + e);
            }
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

            // Drop vanilla's HealPermanentWounds comp, Luci Heals More's comp, and any previous copy of ours,
            // so exactly one heal comp (ours) drives LuciferiumHigh.
            luciHigh.comps.RemoveAll(c =>
                c is HediffCompProperties_HealPermanentWounds ||
                (c?.GetType()?.Name?.Contains("LuciferiumHeal") ?? false) ||
                (c?.compClass?.Name?.Contains("LuciferiumHeal") ?? false));

            // Comps are instantiated per-hediff from def.comps at creation time, so mutating the list is enough —
            // no def-level ResolveReferences needed (and re-running it post-load could have side effects).
            luciHigh.comps.Add(new HediffCompProperties_LOHeal());
        }
    }
}
