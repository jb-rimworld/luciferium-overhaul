using System.Collections.Generic;
using JBFramework;
using Verse;

namespace LuciferiumOverhaul
{
    // Healing mode per race. Full = this mod's engine, Vanilla = stock Luciferium (one cure every 15-30 days),
    // Off = no Luciferium healing at all (buffs, mood and withdrawal still apply). Stored as the number: never renumber.
    public enum LORaceMode { Full, Vanilla, Off }

    // Settings file class: keeps the old name (LOSettings), so the old file Mod_<folder>_LOMod.xml is migrated.
    // Numeric values are framework registrations; only the non-numeric data stays here.
    public sealed class LOSettings : KitSettingsBase
    {
        // Race defName → mode. Global (an installation preference: which race mods you run), not per save.
        public Dictionary<string, LORaceMode> raceModeOverrides = new Dictionary<string, LORaceMode>();
        // Bookkeeping of the replaced-mods notice (shown again only when the set changes).
        public string lastCompatWarningSignature = "";

        protected override void ExposeExtra()
        {
            Scribe_Collections.Look(ref raceModeOverrides, "raceModeOverrides", LookMode.Value, LookMode.Value);
            Scribe_Values.Look(ref lastCompatWarningSignature, "lastCompatWarningSignature", "");
            if (Scribe.mode == LoadSaveMode.PostLoadInit || Scribe.mode == LoadSaveMode.LoadingVars)
            {
                if (raceModeOverrides == null) raceModeOverrides = new Dictionary<string, LORaceMode>();
                if (lastCompatWarningSignature == null) lastCompatWarningSignature = "";
            }
        }
    }

}
