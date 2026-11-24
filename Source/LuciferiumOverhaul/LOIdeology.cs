using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // Mood thought while high: inactive (not "+0") when the mood bonus is off or zero (B10).
    public class ThoughtWorker_LONanomachines : ThoughtWorker_Hediff
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (!LOAreas.IsOn(LOArea.Mood)) return ThoughtState.Inactive;
            return base.CurrentStateInternal(p);
        }
    }

    // ---------------------------------------------------------------------- Ideology (M7), Harmony-free

    // Records LO_IngestedLuciferium for precepts and resets the wear-off clock. Added to the Luciferium ThingDef by patch.
    public class CompProperties_LOLuciferium : CompProperties
    {
        public CompProperties_LOLuciferium() { compClass = typeof(CompLOLuciferium); }
    }

    public class CompLOLuciferium : ThingComp
    {
        private static HistoryEventDef ingested;

        public override void PostIngested(Pawn ingester)
        {
            base.PostIngested(ingester);
            if (ingester == null) return;
            try
            {
                var high = LOHealEngine.LuciHigh;
                var h = high == null ? null : ingester.health?.hediffSet?.GetFirstHediffOfDef(high);
                h?.TryGetComp<HediffComp_LOWearOff>()?.Notify_Dosed();

                if (!LOAreas.IsOn(LOArea.Ideology)) return;
                if (ingested == null) ingested = DefDatabase<HistoryEventDef>.GetNamedSilentFail("LO_IngestedLuciferium");
                if (ingested != null)
                    Find.HistoryEventsManager.RecordEvent(new HistoryEvent(ingested, ingester.Named(HistoryEventArgsNames.Doer)));
            }
            catch (System.Exception e)
            {
                Log.WarningOnce("[LuciferiumOverhaul] Luciferium ingestion hook failed: " + e.Message, 0x10CA02);
            }
        }
    }

    // Self: "the mechanites are in me" (communion: good, abhorrent: bad).
    public class ThoughtWorker_Precept_LOOnLuciferium : ThoughtWorker_Precept
    {
        protected override ThoughtState ShouldHaveThought(Pawn p) => LOAreas.IsOn(LOArea.Ideology) && LOApi.HasMechanites(p);
    }

    // Self, communion only: "not yet joined" while the pawn carries no mechanites.
    public class ThoughtWorker_Precept_LONotOnLuciferium : ThoughtWorker_Precept
    {
        protected override ThoughtState ShouldHaveThought(Pawn p)
        {
            var s = LOMod.Settings;
            if (s == null || !s.ideoCommunionNonUserPenalty || !LOAreas.IsOn(LOArea.Ideology)) return false;
            if (p.IsMutant || p.RaceProps == null || !p.RaceProps.Humanlike) return false;
            return !LOApi.HasMechanites(p);
        }
    }

    // Social: opinion of others by whether they carry mechanites.
    public class ThoughtWorker_Precept_LOOnLuciferium_Social : ThoughtWorker_Precept_Social
    {
        protected override ThoughtState ShouldHaveThought(Pawn p, Pawn otherPawn) =>
            LOAreas.IsOn(LOArea.Ideology) && LOApi.HasMechanites(otherPawn);
    }

    public static class LOIdeology
    {
        public const string ThoughtPrefix = "LO_Ideo_";
        private static readonly Dictionary<ThoughtStage, (float mood, float opinion)> BaseValues = new Dictionary<ThoughtStage, (float, float)>();

        // Scales our precept thoughts by the strength settings.
        public static void ApplyDefs(LOSettings s)
        {
            if (!ModsConfig.IdeologyActive) return;
            float mf = s.ideoMoodPercent / 100f, of = s.ideoOpinionPercent / 100f;
            foreach (var t in DefDatabase<ThoughtDef>.AllDefsListForReading)
            {
                if (t.defName == null || !t.defName.StartsWith(ThoughtPrefix) || t.stages == null) continue;
                foreach (var st in t.stages)
                {
                    if (st == null) continue;
                    if (!BaseValues.TryGetValue(st, out var b)) { b = (st.baseMoodEffect, st.baseOpinionOffset); BaseValues[st] = b; }
                    st.baseMoodEffect = Mathf.Round(b.mood * mf);
                    st.baseOpinionOffset = Mathf.Round(b.opinion * of);
                }
            }
        }
    }
}
