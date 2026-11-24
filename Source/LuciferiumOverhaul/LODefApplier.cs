using System.Collections.Generic;
using System.Globalization;
using System.Text;
using JBFramework;
using RimWorld;
using Verse;

namespace LuciferiumOverhaul
{
    // Pushes the current profile into the loaded vanilla defs, so mood / capacity buffs / need decay / withdrawal lethality /
    // gene numbers / precept thought strengths change live. Called after defs load, whenever a setting or section changes
    // (OnSettingsChanged, once per real change) and when a game starts or loads (per-save profile).
    // Top-level def fields go through the framework's KitDefEdits (shared ledger with restore); values inside stage objects
    // (lists of HediffStage / ThoughtStage) go through a small own ledger, because KitDefEdits paths cannot index lists.
    // FW-REQUEST: KitDefEdits.Set(object holder, ...) or list-index paths ("stages.0.painFactor"); see handoff/FW_requests/LuciferiumOverhaul.md.
    public static class LODefApplier
    {
        public const string GroupDose = "dose", GroupGenes = "genes";

        private static HediffDef luciHigh;
        private static HediffDef luciAddiction;
        private static NeedDef luciNeed;
        private static ThingDef luciDrug;
        private static ThoughtDef moodThought;
        private static bool withdrawalStageChecked;
        private static HediffStage withdrawalStage;
        private static string lastFingerprint;
        public static int ApplyCount;   // tests: how many times the defs were written

        public static readonly (string cap, System.Func<LOCfg, float> get)[] CapMap =
        {
            ("Consciousness", s => s.capConsciousness),
            ("Moving", s => s.capMoving),
            ("Sight", s => s.capSight),
            ("Hearing", s => s.capHearing),
            ("BloodFiltration", s => s.capBloodFiltration),
            ("BloodPumping", s => s.capBloodPumping),
            ("Metabolism", s => s.capMetabolism),
            ("Breathing", s => s.capBreathing),
        };

        public static HediffDef LuciHigh { get { Resolve(); return luciHigh; } }
        public static HediffDef LuciAddiction { get { Resolve(); return luciAddiction; } }
        public static NeedDef LuciNeed { get { Resolve(); return luciNeed; } }
        public static ThingDef LuciDrug { get { Resolve(); return luciDrug; } }
        public static ThoughtDef MoodThought { get { Resolve(); return moodThought; } }

        private static void Resolve()
        {
            if (luciHigh == null) luciHigh = DefDatabase<HediffDef>.GetNamedSilentFail("LuciferiumHigh");
            if (luciAddiction == null) luciAddiction = DefDatabase<HediffDef>.GetNamedSilentFail("LuciferiumAddiction");
            if (luciNeed == null) luciNeed = DefDatabase<NeedDef>.GetNamedSilentFail("Chemical_Luciferium");
            if (luciDrug == null) luciDrug = DefDatabase<ThingDef>.GetNamedSilentFail("Luciferium");
            if (moodThought == null) moodThought = DefDatabase<ThoughtDef>.GetNamedSilentFail("LO_Nanomachines");
        }

        // A string that changes whenever a value or a section state that reaches the defs changes.
        public static string Fingerprint()
        {
            var k = LOMod.K;
            if (k == null) return "";
            var sb = new StringBuilder(1024);
            foreach (var key in LOMod.Keys) sb.Append(k.Get(key).ToString("R", CultureInfo.InvariantCulture)).Append('|');
            foreach (LOArea a in System.Enum.GetValues(typeof(LOArea))) sb.Append(LOAreas.IsOn(a) ? '1' : '0').Append(LOAreas.Works(a) ? '1' : '0');
            return sb.ToString();
        }

        // Writes the defs only when something that reaches them changed since the last write.
        public static void ApplyIfChanged()
        {
            string fp = Fingerprint();
            if (fp == lastFingerprint) return;
            ApplyAll();
        }

        public static void ApplyAll()
        {
            var k = LOMod.K;
            if (k == null || k.Blocked) return;
            k.Run(KitMod.Core, "ApplyDefs", () =>
            {
                Resolve();
                var s = LOMod.Cfg;
                lastFingerprint = Fingerprint();
                ApplyCount++;

                ApplyMoodAndBody(s);
                ApplyNeed(s, k);
                ApplyWithdrawal(s);
                LORaceModes.ClearCache();
                k.Run(LOMod.SecGenes, "ApplyGeneDefs", () => LOGenes.ApplyDefs(s));
                k.Run(LOMod.SecIdeology, "ApplyIdeologyDefs", () => LOIdeology.ApplyDefs(s));
                RefreshLivePawns();
            });
        }

        // ------------------------------------------------------------------ mood and body (section mood: off = vanilla numbers)
        private static void ApplyMoodAndBody(LOCfg s)
        {
            bool on = LOMod.K.On(LOMod.SecMood);
            if (moodThought?.stages != null && moodThought.stages.Count > 0)
            {
                // The thought worker hides the thought completely at 0 or while the area is off (B10); the value is kept in sync.
                StageLedger.Set(moodThought.stages[0], "baseMoodEffect", on && s.moodEnabled ? s.moodOffset : 0f, true);
            }
            var stage = FirstStage(luciHigh);
            if (stage == null) return;
            StageLedger.SetPain(stage, s.painFactor, on);
            foreach (var (capName, get) in CapMap)
                StageLedger.SetCap(stage, capName, get(s), on);
        }

        // ------------------------------------------------------------------ dose (always applied: the drug itself)
        private static void ApplyNeed(LOCfg s, KitMod k)
        {
            if (luciNeed != null) KitDefEdits.For(k).Set(luciNeed, "fallPerDay", s.needFallPerDay, GroupDose);
            var drugComp = luciDrug?.GetCompProperties<CompProperties_Drug>();
            if (drugComp != null) StageLedger.Set(drugComp, "needLevelOffset", s.doseNeedOffset, true);
        }

        // Vanilla Hediff_Addiction.CurStageIndex returns 1 whenever the need is in withdrawal, so stage 1 IS the
        // withdrawal stage by definition, as long as the hediff class is Hediff_Addiction (B9). If another mod swaps
        // the class or removes the stage, we leave the def alone and say so once.
        public static HediffStage WithdrawalStage()
        {
            if (withdrawalStageChecked) return withdrawalStage;
            Resolve();
            withdrawalStageChecked = true;
            if (luciAddiction == null) return null;
            if (luciAddiction.hediffClass == null || !typeof(Hediff_Addiction).IsAssignableFrom(luciAddiction.hediffClass) ||
                luciAddiction.stages == null || luciAddiction.stages.Count < 2)
            {
                LOMod.K?.Log.Warn("Defs", "LuciferiumAddiction has been changed by another mod (class " + luciAddiction.hediffClass +
                                          ", " + (luciAddiction.stages?.Count ?? 0) + " stages). Withdrawal settings are not applied.");
                return null;
            }
            withdrawalStage = luciAddiction.stages[1];
            return withdrawalStage;
        }

        private static void ApplyWithdrawal(LOCfg s)
        {
            var unmet = WithdrawalStage();
            if (unmet == null) return;
            StageLedger.Set(unmet, "lifeThreatening", s.withdrawalKills, true);
            StageLedger.Set(unmet, "deathMtbDays", s.withdrawalKills ? s.withdrawalDeathMtbDays : -1f, true);
            StageLedger.Set(unmet, "painOffset", s.withdrawalPainOffset, true);
            // Berserk follows its own value, independent of lethality (B4).
            ApplyBerserk(unmet, s.withdrawalBerserkMtbDays);
        }

        private static void ApplyBerserk(HediffStage stage, float mtbDays)
        {
            var berserk = MentalStateDefOf.Berserk;
            if (stage.mentalStateGivers == null) stage.mentalStateGivers = new List<MentalStateGiver>();
            var existing = stage.mentalStateGivers.Find(g => g.mentalState == berserk);
            if (mtbDays > 0f)
            {
                if (existing == null)
                {
                    existing = new MentalStateGiver { mentalState = berserk };
                    stage.mentalStateGivers.Add(existing);
                }
                existing.mtbDays = mtbDays;
            }
            else if (existing != null)
            {
                stage.mentalStateGivers.Remove(existing);
            }
        }

        public static void SetCapMod(List<PawnCapacityModifier> list, string capName, float offset)
        {
            var cap = DefDatabase<PawnCapacityDef>.GetNamedSilentFail(capName);
            if (cap == null) return;
            var mod = list.Find(m => m.capacity == cap);
            if (mod == null)
            {
                mod = new PawnCapacityModifier { capacity = cap };
                list.Add(mod);
            }
            mod.offset = offset;
        }

        // The live capacity offset of the luciferium high (what the drug gives right now; vanilla numbers while mood is off).
        public static float LiveCap(string capName)
        {
            var stage = FirstStage(LuciHigh);
            var cap = DefDatabase<PawnCapacityDef>.GetNamedSilentFail(capName);
            if (stage?.capMods == null || cap == null) return 0f;
            var m = stage.capMods.Find(x => x.capacity == cap);
            return m?.offset ?? 0f;
        }

        public static float LivePainFactor => FirstStage(LuciHigh)?.painFactor ?? 1f;

        public static HediffStage FirstStage(HediffDef def)
        {
            if (def?.stages == null || def.stages.Count == 0) return null;
            return def.stages[0];
        }

        // Refresh pawns with mechanites so capacity buffs update at once.
        private static void RefreshLivePawns()
        {
            if (Current.Game == null || luciHigh == null) return;
            var maps = Find.Maps;
            if (maps == null) return;
            var host = LOGenes.HostHediff;
            for (int m = 0; m < maps.Count; m++)
            {
                var pawns = maps[m].mapPawns?.AllPawnsSpawned;
                if (pawns == null) continue;
                for (int i = 0; i < pawns.Count; i++)
                {
                    var p = pawns[i];
                    var hs = p?.health?.hediffSet;
                    if (hs == null) continue;
                    if (hs.HasHediff(luciHigh) || (host != null && hs.HasHediff(host)))
                        p.health.capacities?.Notify_CapacityLevelsDirty();
                }
            }
        }

        // ------------------------------------------------------------------ own ledger for values inside stage objects
        // Records the original value the first time a field of an object is written; "edit = false" puts the original back.
        private static class StageLedger
        {
            private sealed class Orig { public object value; public bool hadCap; }
            private static readonly Dictionary<(object, string), Orig> originals = new Dictionary<(object, string), Orig>();

            public static void Set(object holder, string field, object value, bool edit)
            {
                if (holder == null) return;
                var f = holder.GetType().GetField(field);
                if (f == null) return;
                var key = (holder, field);
                if (!originals.TryGetValue(key, out var o)) { o = new Orig { value = f.GetValue(holder) }; originals[key] = o; }
                object v = edit ? System.Convert.ChangeType(value, f.FieldType, CultureInfo.InvariantCulture) : o.value;
                f.SetValue(holder, v);
            }

            public static void SetPain(HediffStage stage, float value, bool edit) => Set(stage, "painFactor", value, edit);

            public static void SetCap(HediffStage stage, string capName, float offset, bool edit)
            {
                var cap = DefDatabase<PawnCapacityDef>.GetNamedSilentFail(capName);
                if (cap == null) return;
                if (stage.capMods == null) stage.capMods = new List<PawnCapacityModifier>();
                var key = ((object)stage, "cap:" + capName);
                var mod = stage.capMods.Find(m => m.capacity == cap);
                if (!originals.TryGetValue(key, out var o)) { o = new Orig { hadCap = mod != null, value = mod?.offset ?? 0f }; originals[key] = o; }
                if (edit)
                {
                    if (mod == null) { mod = new PawnCapacityModifier { capacity = cap }; stage.capMods.Add(mod); }
                    mod.offset = offset;
                }
                else if (o.hadCap) { if (mod != null) mod.offset = (float)o.value; }
                else if (mod != null) stage.capMods.Remove(mod);
            }
        }
    }
}
