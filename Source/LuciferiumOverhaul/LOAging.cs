using Verse;

namespace LuciferiumOverhaul
{
    // Optional age-reversal (ported from Luci Heals More). Humanlike only; pulls biological age toward the
    // configured optimal each heal proc. Wrapped defensively so it can never crash the heal loop.
    public static class LOAging
    {
        private const long TicksPerYear = 3600000L;
        private const long StepTicks = 10000L; // ~4h of aging per proc when advancing

        public static void AffectAge(Pawn pawn, LOSettings s)
        {
            try
            {
                if (pawn?.ageTracker == null || pawn.RaceProps == null || !pawn.RaceProps.Humanlike) return;
                int optimal = s.optimalAge;
                long optimalTicks = optimal * TicksPerYear;

                if (s.reduceAge && pawn.ageTracker.AgeBiologicalYears > optimal)
                {
                    long diff = pawn.ageTracker.AgeBiologicalTicks - optimalTicks;
                    if (diff > 0) pawn.ageTracker.AgeBiologicalTicks -= diff / 600;
                    pawn.ageTracker.ResetAgeReversalDemand(Pawn_AgeTracker.AgeReversalReason.ViaTreatment);
                }
                else if (s.increaseAge && pawn.ageTracker.AgeBiologicalYears < optimal)
                {
                    pawn.ageTracker.AgeBiologicalTicks += StepTicks;
                }
            }
            catch (System.Exception e)
            {
                Log.WarningOnce("[LuciferiumOverhaul] Age reversal failed: " + e.Message, 0x10CA9E);
            }
        }
    }
}
