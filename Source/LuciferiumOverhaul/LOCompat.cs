using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace LuciferiumOverhaul
{
    public enum LOKnownModKind
    {
        Replaced,    // this mod replaces it: double effects, disable it (also in About.xml incompatibleWith)
        Production,  // makes Luciferium: fine together
        Genes,       // brings Luciferium genes: ours share the exclusion tag
        Race,        // race framework: per-race healing modes matter
        Companion,   // works together by design
    }

    // Data for the compatibility doctor (M9). One def per known mod, matched by packageId, Workshop folder id or name.
    // Defs: Common/Defs/KnownMods_LO.xml. The kit's compatibility page (next wave) lists these.
    public class LOKnownModDef : Def
    {
        public LOKnownModKind kind = LOKnownModKind.Companion;
        public List<string> packageIds = new List<string>();
        public List<string> workshopIds = new List<string>();
        public List<string> nameContains = new List<string>();
        // description = the one-line integration state shown to the player.

        public ModMetaData FindActive()
        {
            foreach (var m in ModsConfig.ActiveModsInLoadOrder)
            {
                string pid = m.PackageId?.ToLowerInvariant() ?? "";
                foreach (var id in packageIds)
                    if (!id.NullOrEmpty() && (pid == id.ToLowerInvariant() || pid.StartsWith(id.ToLowerInvariant() + "_"))) return m;
                string folder = null;
                try { folder = m.FolderName; } catch { /* official content has no folder */ }
                if (folder != null && workshopIds.Contains(folder)) return m;
                string name = m.Name ?? "";
                foreach (var n in nameContains)
                    if (!n.NullOrEmpty() && name.IndexOf(n, System.StringComparison.OrdinalIgnoreCase) >= 0) return m;
            }
            return null;
        }
    }

    public static class LOCompat
    {
        public static IEnumerable<(LOKnownModDef def, ModMetaData mod)> Detected()
        {
            foreach (var d in DefDatabase<LOKnownModDef>.AllDefsListForReading)
            {
                var m = d.FindActive();
                if (m != null) yield return (d, m);
            }
        }

        public static IEnumerable<string> DetectedSummary()
        {
            bool any = false;
            foreach (var (d, m) in Detected())
            {
                any = true;
                yield return m.Name + " [" + d.kind + "]: " + d.description;
            }
            if (!any) yield return "none";
        }

        public static void LogDetected()
        {
            var list = Detected().ToList();
            if (list.Count == 0) return;
            Log.Message("[LuciferiumOverhaul] Related mods: " + string.Join("; ", list.Select(x => x.mod.Name + " (" + x.def.kind + ")")));
            foreach (var (d, m) in list)
                if (d.kind == LOKnownModKind.Replaced)
                    Log.Warning("[LuciferiumOverhaul] " + m.Name + " is active. Luciferium Overhaul replaces it; keeping both doubles effects (mood stacks). Disable it.");
        }

        // One dialog at the main menu while a replaced mod is active. Shown again only when the set of such mods changes.
        public static void MaybeShowWarningDialog()
        {
            var s = LOMod.Settings;
            if (s == null || !LOAreas.IsOn(LOArea.CompatWarnings)) return;
            var replaced = Detected().Where(x => x.def.kind == LOKnownModKind.Replaced).ToList();
            string sig = string.Join(",", replaced.Select(x => x.def.defName));
            if (replaced.Count == 0 || sig == s.lastCompatWarningSignature) return;
            s.lastCompatWarningSignature = sig;
            s.Write();
            string names = string.Join("\n", replaced.Select(x => "  - " + x.mod.Name));
            Find.WindowStack?.Add(new Dialog_MessageBox("LO_CompatWarningText".Translate(names.Named("MODS")),
                title: "LO_CompatWarningTitle".Translate()));
        }
    }
}
