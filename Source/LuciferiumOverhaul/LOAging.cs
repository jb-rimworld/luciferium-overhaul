using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // Optional age-reversal (ported from Luci Heals More). Humanlike only. Scaled by the time since the last heal
    // event, so the speed no longer depends on the heal interval (B13):
    //  - reduce: closes ageGapPercentPerDay % of the gap to the optimal age per day (1 % = the old speed at 4 h).
    //  - increase: young pawns age one extra day per day (double speed), as before at the 4 h interval.
    public static class LOAging
    {
        private const long TicksPerYear = 3600000L;

        public static void AffectAge(Pawn pawn, LOSettings s, int elapsedTicks)
        {
            try
            {
                if (pawn?.ageTracker == null || pawn.RaceProps == null || !pawn.RaceProps.Humanlike) return;
                int optimal = s.optimalAge;
                long optimalTicks = optimal * TicksPerYear;
                float days = Mathf.Max(0f, elapsedTicks) / 60000f;
                int yearsBefore = pawn.ageTracker.AgeBiologicalYears;

                if (s.reduceAge && pawn.ageTracker.AgeBiologicalYears > optimal)
                {
                    long diff = pawn.ageTracker.AgeBiologicalTicks - optimalTicks;
                    float frac = Mathf.Clamp01(s.ageGapPercentPerDay / 100f * days);
                    long step = (long)(diff * frac);
                    if (diff > 0 && step > 0) pawn.ageTracker.AgeBiologicalTicks -= step;
                    pawn.ageTracker.ResetAgeReversalDemand(Pawn_AgeTracker.AgeReversalReason.ViaTreatment);
                }
                else if (s.increaseAge && pawn.ageTracker.AgeBiologicalYears < optimal)
                {
                    pawn.ageTracker.AgeBiologicalTicks += Mathf.Max(0, elapsedTicks);
                }

                if (s.showAgingMessages && yearsBefore != pawn.ageTracker.AgeBiologicalYears && RimWorld.PawnUtility.ShouldSendNotificationAbout(pawn))
                    Messages.Message("LO_MsgAgeChanged".Translate(pawn.Named("PAWN"), pawn.ageTracker.AgeBiologicalYears.Named("AGE")),
                        pawn, RimWorld.MessageTypeDefOf.NeutralEvent);
            }
            catch (System.Exception e)
            {
                Log.WarningOnce("[LuciferiumOverhaul] Age reversal failed: " + e.Message, 0x10CA9E);
            }
        }
    }
}
