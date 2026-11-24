using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // A limb "growing back": the part is physically restored, then this injury is applied at near-max severity
    // so the part is present but nearly non-functional, and its severity is driven down over time until the limb
    // is whole. Bleeding is suppressed and normal tending/natural healing cannot advance it — only the regrow
    // process. It pauses while the pawn is too hungry or (setting) while no regrowing source is active, and each
    // step costs nutrition (setting). Marked as regrowing so the heal engine and Hospital Beds Gen 2 never strip it.
    public class Hediff_LORegrowing : Hediff_Injury
    {
        private const int BaseHealInterval = 10000; // 6 steps/day
        private int intervalCounter;

        public enum PauseReason { None, NoSource, Hungry, AreaOff }
        [Unsaved] public PauseReason paused;

        private float MaxHP => Part == null ? 1f : Part.def.GetMaxHealth(pawn);
        public float GrownFraction => MaxHP <= 0f ? 1f : Mathf.Clamp01(1f - Severity / MaxHP);

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            // Part present but weak (~15% HP). Kept strictly below max so it is never counted as destroyed.
            Severity = Mathf.Clamp(MaxHP * 0.85f, 0.05f, MaxHP - 0.05f);
            // Marked permanent so the vanilla health tick does not treat it as a naturally-healing injury.
            var perm = this.TryGetComp<HediffComp_GetsPermanent>();
            if (perm != null) perm.IsPermanent = true;
        }

        public override bool ShouldRemove => Severity <= 0.001f;

        public override float BleedRate => 0f;

        // A dull ache that fades as the limb fills back in.
        public override float PainOffset
        {
            get
            {
                if (pawn.Dead || causesNoPain) return 0f;
                float maxHP = MaxHP;
                float frac = maxHP <= 0f ? 0f : Mathf.Clamp01(Severity / maxHP);
                return 0.1f * frac * frac;
            }
        }

        public override void Heal(float amount)
        {
            // no-op: only the regrow process advances this
        }

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (pawn == null || pawn.Dead) return;

            var s = LOMod.Cfg;
            intervalCounter += delta;
            int interval = (s != null && s.debugFastHealing) ? 625 : BaseHealInterval;
            if (intervalCounter < interval) return;
            intervalCounter = 0;
            if (s == null) return;
            try { Step(s, interval); }
            catch (System.Exception e) { LOMod.K?.Fail(LOMod.SecRegrowth, "Hediff_LORegrowing.Step", e); }
        }

        private void Step(LOCfg s, int interval)
        {
            // Area switched off: a limb that already started finishes (G13a), unless "switched-off areas also stop working".
            if (!LOAreas.Works(LOArea.Regrowth)) { paused = PauseReason.AreaOff; return; }
            // B11: regrowth needs a live source and food, every step, not only at the start.
            if (s.regrowNeedsSource && !LOHealEngine.HasRegrowSourceIgnoringSwitch(pawn)) { paused = PauseReason.NoSource; return; }
            if (!LOHealEngine.FoodOk(pawn, s)) { paused = PauseReason.Hungry; return; }
            paused = PauseReason.None;

            float perDay = s.regrowPercentPerDay;
            float meanPerProc = Mathf.Max(0.0005f, perDay * interval / 60000f);
            float amt = MaxHP * Mathf.Max(0.0005f, Rand.Gaussian(meanPerProc, meanPerProc / 2f));
            amt = Mathf.Min(amt, Severity);
            Severity -= amt;

            // S3: regrown tissue costs nutrition.
            var food = pawn.needs?.food;
            if (food != null && s.regrowNutritionPerPercent > 0f && MaxHP > 0f)
                food.CurLevel = Mathf.Max(0f, food.CurLevel - amt / MaxHP * 100f * s.regrowNutritionPerPercent);
        }

        public string ProgressLine()
        {
            var s = LOMod.Cfg;
            string part = Part?.LabelCap ?? def.LabelCap.ToString();
            string line = "LO_TipRegrowing".Translate(part.Named("PART"), GrownFraction.ToStringPercent().Named("PCT"));
            float perDay = s?.regrowPercentPerDay ?? 0.03f;
            if (perDay > 0f)
            {
                float daysLeft = (Severity / Mathf.Max(0.0001f, MaxHP)) / perDay;
                line += " " + "LO_TipRegrowDaysLeft".Translate(daysLeft.ToString("0.#").Named("DAYS"));
            }
            if (paused == PauseReason.NoSource) line += " " + "LO_TipRegrowPausedSource".Translate();
            else if (paused == PauseReason.Hungry) line += " " + "LO_TipRegrowPausedHungry".Translate();
            else if (paused == PauseReason.AreaOff) line += " " + "LO_TipRegrowPausedArea".Translate();
            return line;
        }

        public override string TipStringExtra
        {
            get
            {
                string b = base.TipStringExtra;
                string p = ProgressLine();
                return b.NullOrEmpty() ? p : b + "\n" + p;
            }
        }

        // Announce only a completed regrowth (not a removal by surgery, ghoul conversion etc.).
        public override void PostRemoved()
        {
            base.PostRemoved();
            if (Severity > 0.001f)
            {
                PutPartBack();
                return;
            }
            if (pawn != null && !pawn.Dead && PawnUtility.ShouldSendNotificationAbout(pawn) && Part != null)
            {
                Messages.Message("LO_MsgRegrown".Translate(pawn.Named("PAWN"), Part.Label.Named("PART")),
                    pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        // Removed unfinished by a ghoul conversion (vanilla removes all injuries): the part was only physically restored for the
        // regrowth, so it goes missing again instead of being handed out whole. Legs stay when the mutant restores legs anyway.
        // Other removals (death, the part destroyed again, a mod's cure) are left alone. Deferred to the next tick: vanilla is still
        // walking its own copy of the hediff list, and a missing part added now would remove hediffs that list removes again.
        private void PutPartBack()
        {
            if (pawn == null || pawn.Dead || Part == null || !pawn.IsMutant) return;
            PendingMissing.Add((pawn, Part));
        }

        internal static readonly System.Collections.Generic.List<(Pawn pawn, BodyPartRecord part)> PendingMissing =
            new System.Collections.Generic.List<(Pawn, BodyPartRecord)>();

        // From LOMod.OnTick (fenced by the framework).
        internal static void FlushPendingMissing()
        {
            if (PendingMissing.Count == 0) return;
            var list = PendingMissing.ToArray();
            PendingMissing.Clear();
            foreach (var (p, part) in list)
            {
                if (p == null || p.Dead || p.Destroyed || !p.IsMutant || p.health?.hediffSet == null) continue;
                if (p.health.hediffSet.PartIsMissing(part)) continue;
                var tags = part.def.tags;
                bool leg = tags != null && (tags.Contains(BodyPartTagDefOf.MovingLimbCore) || tags.Contains(BodyPartTagDefOf.MovingLimbSegment));
                if (leg && p.mutant?.Def != null && p.mutant.Def.restoreLegs) continue;
                var mp = (Hediff_MissingPart)HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, p, part);
                mp.IsFresh = false;
                p.health.AddHediff(mp, part);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref intervalCounter, "loRegrowCounter", 0);
        }
    }
}
