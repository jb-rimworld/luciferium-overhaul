using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LuciferiumOverhaul
{
    // Pushes the current settings straight into the loaded vanilla defs, so mood / capacity buffs / need decay /
    // withdrawal lethality all change live (the game re-reads these def fields continuously). Called at startup
    // and whenever the settings window closes or a preset is applied.
    public static class LODefApplier
    {
        private static HediffDef luciHigh;
        private static HediffDef luciAddiction;
        private static NeedDef luciNeed;
        private static ThingDef luciDrug;
        private static ThoughtDef moodThought;

        private static readonly (string cap, System.Func<LOSettings, float> get)[] CapMap =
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
            Resolve();

            ApplyMood(s);
            ApplyBodyHigh(s);
            ApplyNeed(s);
            ApplyWithdrawal(s);

            RefreshLivePawns();
        }

        private static void ApplyMood(LOSettings s)
        {
            if (moodThought?.stages == null || moodThought.stages.Count == 0) return;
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

        private static void ApplyWithdrawal(LOSettings s)
        {
            if (luciAddiction?.stages == null || luciAddiction.stages.Count < 2) return;
            var unmet = luciAddiction.stages[1]; // stage[0] = satisfied, stage[1] = "unmet"
            unmet.lifeThreatening = s.withdrawalKills;
            unmet.deathMtbDays = s.withdrawalKills ? s.withdrawalDeathMtbDays : -1f;
            unmet.painOffset = s.withdrawalPainOffset;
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

        private static void SetCapMod(List<PawnCapacityModifier> list, string capName, float offset)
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

        // Refresh currently-spawned pawns who are on Luciferium so capacity buffs update at once.
        private static void RefreshLivePawns()
        {
            if (Current.Game == null || luciHigh == null) return;
            var maps = Find.Maps;
            if (maps == null) return;
            for (int m = 0; m < maps.Count; m++)
            {
                var pawns = maps[m].mapPawns?.AllPawnsSpawned;
                if (pawns == null) continue;
                for (int i = 0; i < pawns.Count; i++)
                {
                    var p = pawns[i];
                    if (p?.health?.hediffSet != null && p.health.hediffSet.HasHediff(luciHigh))
                        p.health.capacities?.Notify_CapacityLevelsDirty();
                }
            }
        }
    }
}
