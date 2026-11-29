using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using JBFramework;
using RimWorld;
using Verse;

namespace LuciferiumOverhaul
{
    // Pushes the current profile into the loaded vanilla defs, so mood / capacity buffs / need decay / withdrawal lethality /
    // gene numbers / precept thought strengths change live. Called after defs load, whenever a setting or section changes
    // (OnSettingsChanged, once per real change) and when a game starts or loads (per-save profile).
    // Every vanilla def value goes through the framework's KitDefEdits (one shared ledger with restore for all mods; list-index paths
    // such as "stages.0.painFactor" reach values inside stages, whole lists are replaced with modified copies). Our own defs (host
    // mechanites, precept thoughts) are written directly.
    public static class LODefApplier
    {
        public const string GroupDose = "dose", GroupGenes = "genes", GroupMood = "moodThought", GroupBody = "body", GroupWithdrawal = "withdrawal";

        private static HediffDef luciHigh;
        private static HediffDef luciAddiction;
        private static NeedDef luciNeed;
        private static ThingDef luciDrug;
        private static ThoughtDef moodThought;
        private static bool withdrawalStageChecked;
        private static HediffStage withdrawalStage;
        private static int withdrawalStageIndex = -1;
        private static List<MentalStateGiver> originalGivers;   // the withdrawal stage's givers before our first edit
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

        private static bool psychicPaused;

        // A pause (three errors) or a resume changes no setting, so nobody asks for a re-apply: look for it every half second.
        public static void CheckPsychicPause()
        {
            var k = LOMod.K;
            if (k == null || k.Blocked || k.IsPaused(LOMod.SecPsychic) == psychicPaused) return;
            ApplyAll();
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
                // A paused section skips its fence, but its def edits must not stay live while the UI shows it as off: restore them outside it.
                if (k.IsPaused(LOMod.SecPsychic)) ApplyPsychic(s);
                else k.Run(LOMod.SecPsychic, "ApplyPsychicDefs", () => ApplyPsychic(s));
                psychicPaused = k.IsPaused(LOMod.SecPsychic);
                RefreshLivePawns();
            });
        }

        // ------------------------------------------------------------------ mood and body (section mood: off = vanilla numbers)
        private static void ApplyMoodAndBody(LOCfg s)
        {
            var ed = KitDefEdits.For(LOMod.K);
            bool on = LOMod.K.On(LOMod.SecMood);
            // The thought worker hides the thought completely at 0 or while the area is off (B10); the value is kept in sync.
            if (moodThought?.stages != null && moodThought.stages.Count > 0)
                ed.Set(moodThought, "stages.0.baseMoodEffect", on && s.moodEnabled ? (float)s.moodOffset : 0f, GroupMood);
            var stage = FirstStage(luciHigh);
            if (stage == null) return;
            if (!on) { ed.Restore(GroupBody); return; }
            // capMods: a modified copy of the ORIGINAL list (restore puts the original back, caps vanilla lacks are removed again)
            ed.Restore(GroupBody);
            var caps = new List<PawnCapacityModifier>();
            if (stage.capMods != null)
                foreach (var m in stage.capMods) caps.Add(new PawnCapacityModifier { capacity = m.capacity, offset = m.offset, setMax = m.setMax, postFactor = m.postFactor, setMaxCurveOverride = m.setMaxCurveOverride, setMaxCurveEvaluateStat = m.setMaxCurveEvaluateStat, statFactorMod = m.statFactorMod });
            foreach (var (capName, get) in CapMap) SetCapMod(caps, capName, get(s));
            ed.Set(luciHigh, "stages.0.painFactor", s.painFactor, GroupBody);
            ed.Set(luciHigh, "stages.0.capMods", caps, GroupBody);
        }

        // ------------------------------------------------------------------ psychic powers (section psychic, Royalty: off = vanilla)
        // Stat offsets and factors on the stage of the high (a modified COPY of the original lists, restored when the area is off) and,
        // scaled by the host strength, on both stages of our own host mechanites.
        private static void ApplyPsychic(LOCfg s)
        {
            var ed = KitDefEdits.For(LOMod.K);
            ed.Restore(LOPsy.GroupPsychic);
            bool on = ModsConfig.RoyaltyActive && LOAreas.IsOn(LOArea.Psychic);
            var host = LOGenes.HostHediff;
            if (host?.stages != null)
                foreach (var st in host.stages) { st.statOffsets = null; st.statFactors = null; }
            if (!on) return;
            var live = LOPsy.Live(s);
            var stage = FirstStage(luciHigh);
            if (stage != null)
            {
                var offs = LOPsy.Offsets(stage.statOffsets, live);
                var facs = LOPsy.Factors(stage.statFactors, live);
                if (offs != null) ed.Set(luciHigh, "stages.0.statOffsets", offs, LOPsy.GroupPsychic);
                if (facs != null) ed.Set(luciHigh, "stages.0.statFactors", facs, LOPsy.GroupPsychic);
            }
            if (host?.stages != null)
            {
                var scaled = LOPsy.Scaled(live, Mathf.Clamp01(s.hostGenePowerPercent / 100f));
                foreach (var st in host.stages)
                {
                    st.statOffsets = LOPsy.Offsets(null, scaled);
                    st.statFactors = LOPsy.Factors(null, scaled);
                }
            }
        }

        // ------------------------------------------------------------------ dose (always applied: the drug itself)
        private static void ApplyNeed(LOCfg s, KitMod k)
        {
            var ed = KitDefEdits.For(k);
            if (luciNeed != null) ed.Set(luciNeed, "fallPerDay", s.needFallPerDay, GroupDose);
            if (luciDrug?.GetCompProperties<CompProperties_Drug>() != null)
                ed.SetComp<CompProperties_Drug>(luciDrug, "needLevelOffset", s.doseNeedOffset, GroupDose);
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
            withdrawalStageIndex = 1;
            withdrawalStage = luciAddiction.stages[1];
            return withdrawalStage;
        }

        private static void ApplyWithdrawal(LOCfg s)
        {
            var unmet = WithdrawalStage();
            if (unmet == null) return;
            var ed = KitDefEdits.For(LOMod.K);
            string st = "stages." + withdrawalStageIndex + ".";
            ed.Set(luciAddiction, st + "lifeThreatening", s.withdrawalKills, GroupWithdrawal);
            ed.Set(luciAddiction, st + "deathMtbDays", s.withdrawalKills ? s.withdrawalDeathMtbDays : -1f, GroupWithdrawal);
            ed.Set(luciAddiction, st + "painOffset", s.withdrawalPainOffset, GroupWithdrawal);
            // Berserk follows its own value, independent of lethality (B4): a new list from the original givers, ours replacing
            // vanilla's berserk giver (the original objects are never changed).
            if (originalGivers == null) originalGivers = unmet.mentalStateGivers != null ? new List<MentalStateGiver>(unmet.mentalStateGivers) : new List<MentalStateGiver>();
            var berserk = MentalStateDefOf.Berserk;
            var givers = new List<MentalStateGiver>();
            foreach (var g in originalGivers) if (g != null && g.mentalState != berserk) givers.Add(g);
            if (s.withdrawalBerserkMtbDays > 0f) givers.Add(new MentalStateGiver { mentalState = berserk, mtbDays = s.withdrawalBerserkMtbDays });
            ed.Set(luciAddiction, st + "mentalStateGivers", givers, GroupWithdrawal);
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
                    {
                        p.health.capacities?.Notify_CapacityLevelsDirty();
                        hs.DirtyCache();
                    }
                }
            }
        }
    }
}
