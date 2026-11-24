using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LuciferiumOverhaul
{
    // Pushes the current settings straight into the loaded vanilla defs, so mood / capacity buffs / need decay /
    // withdrawal lethality / gene numbers / precept thought strengths change live. Called at startup, by the settings
    // window (debounced, on every change) and when the settings are written.
    public static class LODefApplier
    {
        private static HediffDef luciHigh;
        private static HediffDef luciAddiction;
        private static NeedDef luciNeed;
        private static ThingDef luciDrug;
        private static ThoughtDef moodThought;
        private static bool withdrawalStageChecked;
        private static HediffStage withdrawalStage;

        public static readonly (string cap, System.Func<LOSettings, float> get)[] CapMap =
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

        private static void Resolve()
        {
            if (luciHigh == null) luciHigh = DefDatabase<HediffDef>.GetNamedSilentFail("LuciferiumHigh");
            if (luciAddiction == null) luciAddiction = DefDatabase<HediffDef>.GetNamedSilentFail("LuciferiumAddiction");
            if (luciNeed == null) luciNeed = DefDatabase<NeedDef>.GetNamedSilentFail("Chemical_Luciferium");
            if (luciDrug == null) luciDrug = DefDatabase<ThingDef>.GetNamedSilentFail("Luciferium");
            if (moodThought == null) moodThought = DefDatabase<ThoughtDef>.GetNamedSilentFail("LO_Nanomachines");
        }

        public static void ApplyAll()
        {
            var s = LOMod.Settings;
            if (s == null) return;
            s.ClampAll();
            Resolve();

            ApplyMood(s);
            ApplyBodyHigh(s);
            ApplyNeed(s);
            ApplyWithdrawal(s);
            LORaceModes.ClearCache();
            try { LOGenes.ApplyDefs(s); }
            catch (System.Exception e) { Log.Warning("[LuciferiumOverhaul] Applying gene settings failed: " + e); }
            try { LOIdeology.ApplyDefs(s); }
            catch (System.Exception e) { Log.Warning("[LuciferiumOverhaul] Applying ideology settings failed: " + e); }

            RefreshLivePawns();
        }

        private static void ApplyMood(LOSettings s)
        {
            if (moodThought?.stages == null || moodThought.stages.Count == 0) return;
            // The thought worker hides the thought completely at 0 (B10); the value is still kept in sync.
            moodThought.stages[0].baseMoodEffect = s.moodEnabled ? s.moodOffset : 0;
        }

        private static void ApplyBodyHigh(LOSettings s)
        {
            var stage = FirstStage(luciHigh);
            if (stage == null) return;
            stage.painFactor = s.painFactor;
            if (stage.capMods == null) stage.capMods = new List<PawnCapacityModifier>();
            foreach (var (capName, get) in CapMap)
                SetCapMod(stage.capMods, capName, get(s));
        }

        private static void ApplyNeed(LOSettings s)
        {
            if (luciNeed != null) luciNeed.fallPerDay = s.needFallPerDay;
            var drugComp = luciDrug?.GetCompProperties<CompProperties_Drug>();
            if (drugComp != null) drugComp.needLevelOffset = s.doseNeedOffset;
        }

        // Vanilla Hediff_Addiction.CurStageIndex returns 1 whenever the need is in withdrawal, so stage 1 IS the
        // withdrawal stage by definition, as long as the hediff class is Hediff_Addiction (B9). If another mod swaps
        // the class or removes the stage, we leave the def alone and say so once.
        private static HediffStage WithdrawalStage()
        {
            if (withdrawalStageChecked) return withdrawalStage;
            withdrawalStageChecked = true;
            if (luciAddiction == null) return null;
            if (luciAddiction.hediffClass == null || !typeof(Hediff_Addiction).IsAssignableFrom(luciAddiction.hediffClass) ||
                luciAddiction.stages == null || luciAddiction.stages.Count < 2)
            {
                Log.Warning("[LuciferiumOverhaul] LuciferiumAddiction has been changed by another mod (class " + luciAddiction.hediffClass +
                            ", " + (luciAddiction.stages?.Count ?? 0) + " stages). Withdrawal settings are not applied.");
                return null;
            }
            withdrawalStage = luciAddiction.stages[1];
            return withdrawalStage;
        }

        private static void ApplyWithdrawal(LOSettings s)
        {
            var unmet = WithdrawalStage();
            if (unmet == null) return;
            unmet.lifeThreatening = s.withdrawalKills;
            unmet.deathMtbDays = s.withdrawalKills ? s.withdrawalDeathMtbDays : -1f;
            unmet.painOffset = s.withdrawalPainOffset;
            // Berserk follows its own slider, independent of lethality (B4); the window says so.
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

        private static HediffStage FirstStage(HediffDef def)
        {
            if (def?.stages == null || def.stages.Count == 0) return null;
            return def.stages[0];
        }

        // Refresh spawned pawns with mechanites so capacity buffs update at once.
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
    }
}
