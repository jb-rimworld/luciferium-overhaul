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
                LOPsylink.EnsureLevel(ingester);

                if (!LOAreas.IsOn(LOArea.Ideology)) return;
                if (ingested == null) ingested = DefDatabase<HistoryEventDef>.GetNamedSilentFail("LO_IngestedLuciferium");
                if (ingested != null)
                    Find.HistoryEventsManager.RecordEvent(new HistoryEvent(ingested, ingester.Named(HistoryEventArgsNames.Doer)));
            }
            catch (System.Exception e)
            {
                LOMod.K?.Fail(JBFramework.KitMod.Core, "IngestionHook", e);
            }
        }
    }

    // Self: "the mechanites are in me" (communion: good, abhorrent: bad).
    public class ThoughtWorker_Precept_LOOnLuciferium : ThoughtWorker_Precept
    {
        protected override ThoughtState ShouldHaveThought(Pawn p) => LOAreas.Works(LOArea.Ideology) && LOApi.HasMechanites(p);
    }

    // Self, communion only: "not yet joined" while the pawn carries no mechanites.
    public class ThoughtWorker_Precept_LONotOnLuciferium : ThoughtWorker_Precept
    {
        protected override ThoughtState ShouldHaveThought(Pawn p)
        {
            var s = LOMod.Cfg;
            if (!s.ideoCommunionNonUserPenalty || !LOAreas.Works(LOArea.Ideology)) return false;
            if (p.IsMutant || p.RaceProps == null || !p.RaceProps.Humanlike) return false;
            return !LOApi.HasMechanites(p);
        }
    }

    // Social: opinion of others by whether they carry mechanites.
    public class ThoughtWorker_Precept_LOOnLuciferium_Social : ThoughtWorker_Precept_Social
    {
        protected override ThoughtState ShouldHaveThought(Pawn p, Pawn otherPawn) =>
            LOAreas.Works(LOArea.Ideology) && LOApi.HasMechanites(otherPawn);
    }

    public static class LOIdeology
    {
        public const string ThoughtPrefix = "LO_Ideo_";
        public static readonly string[] PreceptNames = { "LO_Luciferium_Abhorrent", "LO_Luciferium_Tolerated", "LO_Luciferium_Communion" };
        private static readonly Dictionary<ThoughtStage, (float mood, float opinion)> BaseValues = new Dictionary<ThoughtStage, (float, float)>();

        // Scales our precept thoughts by the strength settings.
        public static void ApplyDefs(LOCfg s)
        {
            if (!ModsConfig.IdeologyActive) return;

            // Every generated ideoligion takes one precept of every issue (IdeoFoundation.RandomizePrecepts). Our precepts in NPC and
            // random ideoligions would make removing the mod a red "could not load reference" per ideoligion; so they appear only
            // when the player picks them in the editor, unless "precepts in generated ideoligions" is on.
            var ed = JBFramework.KitDefEdits.For(LOMod.K);
            bool npc = LOAreas.IsOn(LOArea.Ideology) && s.preceptsOnNPCs;
            foreach (var name in PreceptNames)
            {
                var pd = DefDatabase<PreceptDef>.GetNamedSilentFail(name);
                if (pd == null) continue;
                if (npc) ed.RestoreDef(pd);
                else
                {
                    ed.Set(pd, "defaultSelectionWeight", 0f, LOMod.SecIdeology);   // one precept per issue (RandomizePrecepts)
                    ed.Set(pd, "selectionWeight", 0f, LOMod.SecIdeology);          // meme-driven precepts (AddPreceptsOfImpact)
                }
            }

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
