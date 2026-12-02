using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using Verse;

namespace LuciferiumOverhaul
{
    // Which artificial body parts are worse than the natural part they replace (2.2: "inferior prosthetics come off and the limb regrows").
    // The rule is deliberately narrow: a false negative keeps a part that could have come off, a false positive would strip a part that
    // is better than the limb it replaces, so anything unknown or unusual counts as NOT inferior. Pure: no state beyond a per-def cache.
    //
    // A def is inferior only when ALL of these hold:
    //   * a plain Hediff_AddedPart (no subclass, no def subclass, no mod extension) with addedPartProps
    //   * partEfficiency < 1 (natural = 1), not betterThanNatural, not a good weapon
    //   * spawnThingOnRemoved is set (there is an item to drop), the hediff is not "bad", not organic (Anomaly mutations)
    //   * no abilities, no hediff givers, no stage effect of any kind (capMods, stat offsets/factors, pain, hunger, rest, ...: every field
    //     of every stage equals a bare stage, labels aside), no other def field that differs from a bare def beyond names and prices
    //   * comps: none, or only a VerbGiver whose tools are no better than the natural fist (the vanilla prosthetic arm)
    // An instance adds: the part is a limb or sense organ (never a vital organ: a missing heart kills), and nothing else sits on the part
    // or below it that the swap would wipe (LOApi.IsInferiorProsthetic).
    public static class LOProsthetics
    {
        private static readonly Dictionary<HediffDef, KeyValuePair<bool, string>> cache = new Dictionary<HediffDef, KeyValuePair<bool, string>>();

        // HediffDef fields that may differ from a bare def without making a part special: the ones checked on their own below, names,
        // prices, colours and pure drawing. Every other public field must equal a freshly made HediffDef.
        private static readonly HashSet<string> NeutralDefFields = new HashSet<string>
        {
            "hediffClass", "comps", "stages", "isBad", "spawnThingOnRemoved", "addedPartProps",
            "descriptionShort", "debugLabelExtra", "labelNoun", "labelNounPretty", "battleStateLabel", "targetPrefix",
            "overrideTooltip", "extraTooltip", "inspectString", "priceImpact", "priceOffset", "defaultLabelColor",
            "countsAsAddedPartOrImplant", "allowMothballIfLowPriorityWorldPawn", "defaultInstallPart",
            "displayWound", "woundAnchorRange", "renderNodeProperties", "forceRenderTreeRecache",
        };

        // HediffStage fields that are only names.
        private static readonly HashSet<string> NeutralStageFields = new HashSet<string>
        {
            "minSeverity", "label", "overrideLabel", "untranslatedLabel", "becomeVisible", "overrideTooltip", "extraTooltip",
        };

        // Body part tags of parts that may come off: limbs and the senses on the head ("Mirrored" only marks left/right pairs). Anything else (heart, lungs, brain, liver, kidneys,
        // stomach, jaw, neck, spine ...) is never touched: losing it would kill, down or starve the pawn while it grows back.
        private static readonly HashSet<string> SafeTags = new HashSet<string>
        {
            "MovingLimbCore", "MovingLimbSegment", "MovingLimbDigit",
            "ManipulationLimbCore", "ManipulationLimbSegment", "ManipulationLimbDigit",
            "SightSource", "HearingSource", "Mirrored",
        };

        private static FieldInfo[] defFields, stageFields;
        private static HediffDef bareDef;
        private static HediffStage bareStage;

        private static List<string> shedLines;   // computed once per def load: the loaded defs do not change during a session

        public static void ClearCache() { cache.Clear(); shedLines = null; }

        // ------------------------------------------------------------------------------------------------ def level
        public static bool IsInferiorDef(HediffDef def, out string why)
        {
            if (def == null) { why = "no def"; return false; }
            if (!cache.TryGetValue(def, out var v))
            {
                string w;
                bool ok;
                try { ok = Classify(def, out w); }
                catch (Exception e) { ok = false; w = "classifier error: " + e.GetType().Name; }
                cache[def] = v = new KeyValuePair<bool, string>(ok, w);
            }
            why = v.Value;
            return v.Key;
        }

        private static bool Classify(HediffDef def, out string why)
        {
            why = null;
            if (def.GetType() != typeof(HediffDef)) return No(out why, "def subclass " + def.GetType().Name);
            if (def.hediffClass != typeof(Hediff_AddedPart)) return No(out why, "hediff class " + (def.hediffClass?.Name ?? "none"));
            var p = def.addedPartProps;
            if (p == null) return No(out why, "no addedPartProps");
            if (!(p.partEfficiency < 1f)) return No(out why, "efficiency " + p.partEfficiency.ToString("0.##") + " is not below the natural 1");
            if (p.betterThanNatural) return No(out why, "better than natural");
            if (p.isGoodWeapon) return No(out why, "good weapon");
            if (def.spawnThingOnRemoved == null) return No(out why, "no item to drop");
            if (def.isBad) return No(out why, "isBad");
            if (def.organicAddedBodypart) return No(out why, "organic part (mutation)");
            if (def.keepOnBodyPartRestoration) return No(out why, "kept on part restoration");
            if (!def.abilities.NullOrEmpty()) return No(out why, "grants abilities");
            if (!def.hediffGivers.NullOrEmpty()) return No(out why, "has hediff givers");
            if (!def.modExtensions.NullOrEmpty()) return No(out why, "mod extension " + def.modExtensions[0]?.GetType().Name);
            if (def.stages != null)
                foreach (var st in def.stages)
                {
                    string f = StageEffect(st);
                    if (f != null) return No(out why, "stage effect " + f);
                }
            if (def.comps != null)
                foreach (var c in def.comps)
                {
                    string cw = CompVerdict(c);
                    if (cw != null) return No(out why, cw);
                }
            string extra = ExtraDefField(def);
            if (extra != null) return No(out why, "unusual field " + extra);
            return true;
        }

        private static bool No(out string why, string w) { why = w; return false; }

        // First field of a stage that differs from a bare stage (null = a stage with nothing but a name).
        private static string StageEffect(HediffStage st)
        {
            if (st == null) return null;
            stageFields = stageFields ?? typeof(HediffStage).GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            bareStage = bareStage ?? new HediffStage();
            foreach (var f in stageFields)
            {
                if (NeutralStageFields.Contains(f.Name)) continue;
                if (!SameAsBare(f.GetValue(st), f.GetValue(bareStage))) return f.Name;
            }
            return null;
        }

        private static string ExtraDefField(HediffDef def)
        {
            defFields = defFields ?? typeof(HediffDef).GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            bareDef = bareDef ?? new HediffDef();
            foreach (var f in defFields)
            {
                if (f.IsLiteral || NeutralDefFields.Contains(f.Name)) continue;
                if (!SameAsBare(f.GetValue(def), f.GetValue(bareDef))) return f.Name;
            }
            return null;
        }

        private static int Count(object o)
        {
            if (o == null) return 0;
            int n = 0;
            foreach (var _ in (IEnumerable)o) n++;
            return n;
        }

        private static bool SameAsBare(object cur, object bare)
        {
            if (cur == null && bare == null) return true;
            if (cur is string || bare is string) return (string.IsNullOrEmpty(cur as string) && string.IsNullOrEmpty(bare as string)) || Equals(cur, bare);
            if (cur is SimpleCurve || bare is SimpleCurve) return true;   // a per-instance default object, only used by redress rules
            if (cur is IEnumerable || bare is IEnumerable) return Count(cur) == 0 && Count(bare) == 0;
            if (cur == null || bare == null) return false;
            return cur.Equals(bare);
        }

        // null = this comp changes nothing worth keeping; else the reason.
        private static string CompVerdict(HediffCompProperties c)
        {
            if (c == null) return null;
            if (c.GetType() != typeof(HediffCompProperties_VerbGiver) || c.compClass != typeof(HediffComp_VerbGiver))
                return "comp " + c.GetType().Name;
            var vg = (HediffCompProperties_VerbGiver)c;
            if (!vg.verbs.NullOrEmpty()) return "gives a verb";
            if (vg.ownerTypeOverride != null) return "verb owner override";
            if (vg.tools.NullOrEmpty()) return null;
            var human = ThingDefOf.Human;
            var natural = human?.tools?.Where(t => IsBluntOnly(t) && (t.linkedBodyPartsGroup?.defName ?? "").IndexOf("Hand", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (natural.NullOrEmpty()) return "no natural fist to compare with";
            float power = natural.Max(t => t.power), cooldown = natural.Min(t => t.cooldownTime), pen = natural.Max(t => t.armorPenetration);
            foreach (var t in vg.tools)
            {
                if (!IsBluntOnly(t)) return "tool " + t.label + " is not a plain fist";
                if (t.power > power + 0.001f) return "tool " + t.label + " hits harder than a fist";
                if (t.cooldownTime < cooldown - 0.001f) return "tool " + t.label + " is faster than a fist";
                if (t.armorPenetration > pen + 0.001f) return "tool " + t.label + " penetrates armour";
                if (t.chanceFactor > 1f + 0.001f || t.alwaysTreatAsWeapon || t.hediff != null || t.surpriseAttack != null || !t.extraMeleeDamages.NullOrEmpty())
                    return "tool " + t.label + " has an extra effect";
            }
            return null;
        }

        private static bool IsBluntOnly(Tool t) => t?.capacities != null && t.capacities.Count == 1 && t.capacities[0]?.defName == "Blunt";

        // ------------------------------------------------------------------------------------------------ part level
        // Limbs and senses only: no vital organ, nothing on the body part or below it that is not a limb or a sense.
        public static bool PartTagsOk(BodyPartRecord part, out string why)
        {
            why = null;
            if (part == null) { why = "no body part"; return false; }
            // the part itself must carry a limb/sense tag: an untagged part (torso, waist) is not one
            bool own = false;
            if (part.def?.tags != null)
                foreach (var t in part.def.tags) if (t != null && SafeTags.Contains(t.defName) && t.defName != "Mirrored") { own = true; break; }
            if (!own) { why = "the part is not a limb or a sense (it has no limb or sense tag)"; return false; }
            string bad = FirstUnsafeTag(part);
            if (bad == null) return true;
            why = "the part is not a limb or a sense (" + bad + "): losing it would hurt more than the prosthetic helps";
            return false;
        }

        private static string FirstUnsafeTag(BodyPartRecord part)
        {
            var tags = part.def?.tags;
            if (tags != null)
                foreach (var t in tags)
                    if (t != null && !SafeTags.Contains(t.defName)) return t.defName;
            foreach (var c in part.parts)
            {
                string r = FirstUnsafeTag(c);
                if (r != null) return r;
            }
            return null;
        }

        // Removing the added part and putting a missing part there wipes every hediff on the part and below it (RestorePart). Only the
        // part's own injuries and the missing-part markers below may go.
        public static bool NothingElseLost(Hediff added, out string why)
        {
            why = null;
            var pawn = added.pawn;
            var hs = pawn?.health?.hediffSet;
            if (hs == null || added.Part == null) { why = "no pawn"; return false; }
            var part = added.Part;
            if (part.parent != null && hs.PartOrAnyAncestorHasDirectlyAddedParts(part.parent)) { why = "an ancestor of the part is artificial too"; return false; }
            if (part.parent != null && hs.PartIsMissing(part.parent)) { why = "the parent part is missing"; return false; }
            var below = new HashSet<BodyPartRecord>(part.GetPartAndAllChildParts());
            foreach (var h in hs.hediffs)
            {
                if (h == added || h.Part == null || !below.Contains(h.Part)) continue;
                if (h.Part == part && h is Hediff_Injury && !LOApi.IsRegrowing(h)) continue;   // damage to the artificial part goes with it
                if (h.Part != part && h is Hediff_MissingPart) continue;                       // markers the installation made for the parts below
                why = "the part also carries " + h.def.defName + ", which the swap would wipe";
                return false;
            }
            return true;
        }

        // ------------------------------------------------------------------------------------------------ lists (settings page, diagnosis, tests)
        public static IEnumerable<HediffDef> AllAddedPartDefs() =>
            DefDatabase<HediffDef>.AllDefsListForReading.Where(d => d.addedPartProps != null);

        // The body parts a def can be installed on, from the surgery recipes (plus defaultInstallPart); empty = unknown.
        public static List<BodyPartDef> InstallParts(HediffDef def)
        {
            var list = new List<BodyPartDef>();
            foreach (var r in DefDatabase<RecipeDef>.AllDefsListForReading)
                if (r.addsHediff == def && r.appliedOnFixedBodyParts != null)
                    foreach (var bp in r.appliedOnFixedBodyParts) if (bp != null && !list.Contains(bp)) list.Add(bp);
            if (def.defaultInstallPart != null && !list.Contains(def.defaultInstallPart)) list.Add(def.defaultInstallPart);
            return list;
        }

        // Def level plus "every part it is made for is a limb or a sense". The list the settings page and the diagnosis show; the
        // instance check (LOApi.IsInferiorProsthetic) still looks at the real part and the real pawn.
        public static bool WouldComeOff(HediffDef def, out string why)
        {
            if (!IsInferiorDef(def, out why)) return false;
            var parts = InstallParts(def);
            foreach (var bpd in parts)
                foreach (var body in DefDatabase<BodyDef>.AllDefsListForReading)
                    foreach (var rec in body.AllParts)
                        if (rec.def == bpd && !PartTagsOk(rec, out why)) return false;
            why = null;
            return true;
        }

        // One line per type that would come off: "peg leg 60 %". For the settings page and the report.
        public static List<string> ShedLines() => shedLines ?? (shedLines = ComputeShedLines());

        private static List<string> ComputeShedLines()
        {
            var lines = new List<KeyValuePair<float, string>>();
            foreach (var d in AllAddedPartDefs())
                if (WouldComeOff(d, out _))
                    lines.Add(new KeyValuePair<float, string>(d.addedPartProps.partEfficiency, d.LabelCap + " " + (d.addedPartProps.partEfficiency * 100f).ToString("0.#") + " %"));
            return lines.OrderBy(k => k.Key).ThenBy(k => k.Value).Select(k => k.Value).ToList();
        }
    }
}
