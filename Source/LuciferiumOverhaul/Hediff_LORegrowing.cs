using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // A limb "growing back": the part is physically restored, then this injury is applied at near-max severity
    // so the part is present but nearly non-functional, and its severity is driven down over time until the limb
    // is whole. Bleeding is suppressed and normal tending/natural healing cannot advance it — only the regrow
    // process (or nothing, if it lapses). Marked as regrowing so Luciferium Overhaul's own heal comp and
    // Hospital Beds Gen 2 never strip it.
    public class Hediff_LORegrowing : Hediff_Injury
    {
        private const int BaseHealInterval = 10000; // 6 procs/day
        private int intervalCounter;

        private float MaxHP => Part == null ? 1f : Part.def.GetMaxHealth(pawn);

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            // Part present but weak (~15% HP). Kept strictly below max so it is never counted as destroyed
            // (safe even for parts whose max HP is 1). Starting at 15% rather than ~0% also keeps the added
            // injury load modest so restoring a big part on a healthy pawn can't trip the lethal-damage check.
            Severity = Mathf.Clamp(MaxHP * 0.85f, 0.05f, MaxHP - 0.05f);

            // Mark permanent so the vanilla health tick does NOT treat it as a naturally-healing injury
            // (otherwise CanHealNaturally() is true, the toast "fully healed" spams during the multi-day regrow,
            // and natural-heal procs are wasted on our no-op Heal). Only our own tick advances it.
            var perm = this.TryGetComp<HediffComp_GetsPermanent>();
            if (perm != null) perm.IsPermanent = true;
        }

        // Permanent injuries don't auto-remove at severity 0, so force removal once fully regrown.
        public override bool ShouldRemove => Severity <= 0.001f;

        // Regrowing tissue doesn't bleed.
        public override float BleedRate => 0f;

        // A dull ache that fades as the limb fills back in, never the agony a max-severity injury would cause.
        public override float PainOffset
        {
            get
            {
                if (pawn.Dead || causesNoPain) return 0f;
                float maxHP = MaxHP;
                float frac = maxHP <= 0f ? 0f : Mathf.Clamp01(Severity / maxHP);
                return 0.1f * frac * frac; // small, shrinks quadratically as it heals
            }
        }

        // Only the regrow process advances this; block normal tend/natural healing.
        public override void Heal(float amount)
        {
            // no-op
        }

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (pawn == null || pawn.Dead) return;

            intervalCounter += delta;
            int interval = (LOMod.Settings != null && LOMod.Settings.debugFastHealing) ? 625 : BaseHealInterval;
            if (intervalCounter < interval) return;
            intervalCounter = 0;

            float perDay = LOMod.Settings?.regrowPercentPerDay ?? 0.03f;
            float meanPerProc = Mathf.Max(0.0005f, perDay / 6f);
            float amt = MaxHP * Mathf.Max(0.0005f, Rand.Gaussian(meanPerProc, meanPerProc / 2f));
            Severity -= amt; // as severity (HP lost) falls, the part's health rises back to full
        }

        // Remove (and announce) once the limb is whole again. The part is already restored; severity 0 = full HP.
        public override void PostRemoved()
        {
            base.PostRemoved();
            if (pawn != null && !pawn.Dead && PawnUtility.ShouldSendNotificationAbout(pawn) && Part != null)
            {
                Messages.Message(pawn.LabelShortCap + "'s " + Part.Label + " has regrown.",
                    pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref intervalCounter, "loRegrowCounter", 0);
        }
    }
}
