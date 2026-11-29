using System.Collections.Generic;
using JBFramework;
using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // The second heal lane (2.1). Lane A (LOHealEngine.SelectHediff) rations scars, chronic and toxic conditions: one per heal event.
    // Lane B cures the short-lived rest, all at once, so a dozen flu-like conditions never dilute scar healing: diseases and
    // emergencies, parasites (gut worms, muscle parasites: no severity, so removal), optionally surgery-only conditions, modded
    // conditions and drug side effects. What counts as a condition comes from JBFramework.KitHealth (never anesthesia, addictions,
    // implants, pregnancy ...). Lane B never touches what lane A owns, so healTraumaSavant and healToxic keep their meaning.
    public static class LODiseaseLane
    {
        // mean time one heal event needs to cure a short-lived condition when "cure at once" is off (stateless, see KitHealth.Chance)
        private const float MeanCureTicks = 2500f;

        public static void RegisterSkips()
        {
            KitHealth.AddSkip(h => LOApi.IsRegrowing(h) || (LOMod.Cfg.respectIdeology && LOApi.IsRitualMark(h.pawn, h)));
        }

        public static bool Enabled(LOCfg s) => s.cureDiseases || s.cureParasites || s.cureChronic || s.cureModded || s.cureSubstances;

        public static KitHealMask MaskFor(LOCfg s)
        {
            var m = KitHealMask.None;
            if (s.cureDiseases) m |= KitHealMask.Disease | KitHealMask.Acute | KitHealMask.Temporary;
            if (s.cureParasites) m |= KitHealMask.Parasite;
            if (s.cureChronic) m |= KitHealMask.Chronic;
            if (s.cureModded) m |= KitHealMask.Acute | KitHealMask.Temporary | KitHealMask.Modded;
            if (s.cureSubstances) m |= KitHealMask.Substances;
            return m;
        }

        // Hunger and weather: the cause stays while the pawn stays hungry or outside, so curing the hediff would only make a starving
        // pawn immune to starving. Never cured by lane B (KitHealth lists them as emergencies).
        private static readonly HashSet<string> NeedOrWeather = new HashSet<string> { "Malnutrition", "Heatstroke", "Hypothermia" };
        public static bool IsNeedOrWeather(HediffDef d) => d != null && NeedOrWeather.Contains(d.defName);

        // Lane A rations these; lane B leaves them to it.
        private static bool OwnedByLaneA(Hediff h) =>
            h.IsPermanent() || h.def.chronic || h.def.defName == "TraumaSavant" || LOHealEngine.ToxicDefNames.Contains(h.def.defName);

        // Is this hediff one lane B would cure at the next heal event?
        public static bool IsCandidate(Hediff h, LOCfg s, KitHealMask mask)
        {
            if (h?.def == null || h.pawn == null) return false;
            if (OwnedByLaneA(h) || IsNeedOrWeather(h.def)) return false;
            if (!KitHealth.IsCurable(h, mask)) return false;
            if (KitHealth.IsSubstance(h.def)) return s.cureSubstances;
            switch (KitHealth.Kind(h))
            {
                case KitHealKind.Disease: return s.cureDiseases;
                case KitHealKind.Parasite: return s.cureParasites;
                case KitHealKind.Chronic: return s.cureChronic;
                case KitHealKind.Acute:
                case KitHealKind.Temporary:
                case KitHealKind.Derived:
                    return KitHealth.IsModded(h.def) ? s.cureModded : s.cureDiseases;
                default: return false;
            }
        }

        public static int CountCandidates(Pawn pawn, LOCfg s)
        {
            if (!Enabled(s)) return 0;
            var mask = MaskFor(s);
            var list = pawn.health.hediffSet.hediffs;
            int n = 0;
            for (int i = 0; i < list.Count; i++)
                if (IsCandidate(list[i], s, mask) && KitHealth.Kind(list[i]) != KitHealKind.Derived) n++;
            return n;
        }

        // One heal event of lane B. Returns the number of conditions cured (derived ones are removed but not counted).
        public static int Run(Pawn pawn, LOCfg s, string cause, int interval)
        {
            if (!Enabled(s)) return 0;
            var mask = MaskFor(s);
            var list = pawn.health.hediffSet.hediffs;
            List<Hediff> pick = null;
            for (int i = 0; i < list.Count; i++)
            {
                var h = list[i];
                if (IsCandidate(h, s, mask)) (pick ?? (pick = new List<Hediff>())).Add(h);
            }
            if (pick == null) return 0;
            // worst first, linked (derived) conditions last: they come back while their cause lasts, so cure the cause first
            pick.Sort((a, b) =>
            {
                int ra = KitHealth.Kind(a) == KitHealKind.Derived ? 1 : 0, rb = KitHealth.Kind(b) == KitHealKind.Derived ? 1 : 0;
                return ra != rb ? ra.CompareTo(rb) : KitHealth.Priority(b).CompareTo(KitHealth.Priority(a));
            });

            float chance = s.instantCure ? 1f : KitHealth.Chance(interval, MeanCureTicks);
            List<string> labels = null;
            int n = 0;
            for (int i = 0; i < pick.Count; i++)
            {
                var h = pick[i];
                if (!list.Contains(h)) continue; // a cure-all-at-once sibling already went
                var k = KitHealth.Kind(h);
                string label = h.LabelCap;
                bool cured;
                if (chance >= 1f || Rand.Value < chance) cured = KitHealth.Cure(h);
                else
                {
                    // not this time: conditions with a severity still lose a bite of it, parasites have none to lose
                    if (k == KitHealKind.Disease || k == KitHealKind.Acute) Drain(h, s);
                    cured = false;
                }
                if (!cured || k == KitHealKind.Derived) continue;
                n++;
                (labels ?? (labels = new List<string>())).Add(label);
            }
            if (labels != null) Announce(pawn, s, cause, interval, labels);
            return n;
        }

        private static void Drain(Hediff h, LOCfg s)
        {
            float mean = Mathf.Max(0.0005f, s.healMeanPercent);
            float bite = Mathf.Max(0.001f, Rand.Gaussian(mean, mean / 2f));
            if (h.Severity - bite < 0.01f) KitHealth.Cure(h);
            else h.Severity -= bite;
        }

        private static void Announce(Pawn pawn, LOCfg s, string cause, int interval, List<string> labels)
        {
            if (!LOHealEngine.ShouldMessage(s, interval) || !PawnUtility.ShouldSendNotificationAbout(pawn)) return;
            Messages.Message("LO_MsgCuredMany".Translate(cause.Named("CAUSE"), pawn.Named("PAWN"), string.Join(", ", labels).Named("LIST")),
                pawn, MessageTypeDefOf.PositiveEvent);
        }
    }
}
