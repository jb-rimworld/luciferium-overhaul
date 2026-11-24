using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    public class HediffCompProperties_LOHeal : HediffCompProperties_HealPermanentWounds
    {
        public HediffCompProperties_LOHeal()
        {
            compClass = typeof(HediffComp_LOHeal);
        }
    }

    // The healing engine. Subclasses the vanilla HediffComp_HealPermanentWounds ON PURPOSE: Hospital Beds Gen 2
    // (and anything else) detects "this pawn is already being healed" via an `is HediffComp_HealPermanentWounds`
    // check, so cooperation / no-double-heal works with zero cross-references. All behaviour is read live from
    // LOMod.Settings each proc, so every setting change takes effect immediately.
    public class HediffComp_LOHeal : HediffComp_HealPermanentWounds
    {
        private static readonly HashSet<string> ToxicDefNames =
            new HashSet<string> { "Cirrhosis", "ChemicalDamageSevere", "ChemicalDamageModerate" };

        private int ticksToHeal = -1;

        // Performance watchdog state (see LOSettings.slowProcWatchdog).
        private const double SlowProcMs = 20.0;
        private const int SlowProcsToBlock = 3;
        private const int RegrowRepeatsToBlock = 3;
        private int slowProcs;
        private bool regrowBlocked;
        private int lastRegrowPartIndex = -1;
        private int regrowRepeats;
        private int lastRegrowTick = -999999;
        private const int RegrowRepeatWindowTicks = 120000; // 2 days
        private static readonly Stopwatch Watch = new Stopwatch();

        private static LOSettings S => LOMod.Settings;

        // The vanilla human race; everything else (HAR aliens, other race mods, animals) is "alien" for the
        // compatibility toggle.
        private static bool IsAlien(Pawn p) => p?.def != null && p.def != ThingDefOf.Human;
        private bool UseVanilla(LOSettings s) => s.alienRacesVanillaHealing && IsAlien(Pawn);

        public override void CompPostMake()
        {
            base.CompPostMake();
            ResetTicks();
        }

        private void ResetTicks()
        {
            var s = S;
            if (s != null && UseVanilla(s)) ticksToHeal = Rand.Range(15, 30) * 60000;
            else ticksToHeal = s?.EffectiveHealInterval ?? 10000;
        }

        // Fully replaces vanilla's 15-30 day cure. We deliberately do NOT call base.
        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            var s = S;
            if (s == null || !s.healingEnabled) return;
            if (ticksToHeal < 0) ResetTicks();
            ticksToHeal -= delta;
            if (ticksToHeal > 0) return;

            if (UseVanilla(s))
            {
                // Compatibility mode for race mods: stock Luciferium behaviour, nothing of ours runs.
                if (Pawn?.health?.hediffSet != null)
                    TryHealRandomPermanentWound(Pawn, parent.LabelCap);
            }
            else if (s.slowProcWatchdog)
            {
                Watch.Restart();
                double heal, regrow;
                DoHealProc(Pawn, s, out heal, out regrow);
                Watch.Stop();
                CheckSlowProc(s, Watch.Elapsed.TotalMilliseconds, heal, regrow);
            }
            else
            {
                DoHealProc(Pawn, s, out _, out _);
            }
            ResetTicks();
        }

        private void DoHealProc(Pawn pawn, LOSettings s, out double healMs, out double regrowMs)
        {
            healMs = regrowMs = 0;
            if (pawn?.health?.hediffSet == null) return;

            long t0 = Stopwatch.GetTimestamp();
            Hediff pick = SelectHediff(pawn, s);
            if (pick != null) HealHediff(pawn, pick, s);
            if (s.cureAddictions) TryCureOneAddiction(pawn);
            long t1 = Stopwatch.GetTimestamp();
            if (s.regrowLimbs && !regrowBlocked && FoodOk(pawn, s)) TryRegrow(pawn, s);
            long t2 = Stopwatch.GetTimestamp();
            if (s.reduceAge || s.increaseAge) LOAging.AffectAge(pawn, s);

            healMs = (t1 - t0) * 1000.0 / Stopwatch.Frequency;
            regrowMs = (t2 - t1) * 1000.0 / Stopwatch.Frequency;
        }

        // A single heal event normally costs well under a millisecond. If one keeps taking tens of ms, another mod
        // is reacting expensively to our health changes (usually the limb restore). Stop regrowing on that pawn
        // and say so in the log, so a stutter can always be traced back here.
        private void CheckSlowProc(LOSettings s, double totalMs, double healMs, double regrowMs)
        {
            if (totalMs < SlowProcMs) return;
            slowProcs++;
            var p = Pawn;
            Log.Warning($"[LuciferiumOverhaul] Slow heal event on {p?.LabelShort} (race {p?.def?.defName}): {totalMs:0.0} ms " +
                        $"(heal {healMs:0.0} ms, limb regrowth {regrowMs:0.0} ms). Another mod reacts expensively to health changes on this pawn.");
            if (!regrowBlocked && slowProcs >= SlowProcsToBlock && regrowMs >= healMs)
            {
                regrowBlocked = true;
                Log.Warning($"[LuciferiumOverhaul] Limb regrowth switched off for {p?.LabelShort} after {slowProcs} slow heal events. " +
                            "Healing continues. Tip: 'Alien races use vanilla Luciferium healing' in the mod settings.");
            }
        }

        private static Hediff SelectHediff(Pawn pawn, LOSettings s)
        {
            var candidates = pawn.health.hediffSet.hediffs.Where(h => IsCurable(h, s)).ToList();
            if (candidates.Count == 0) return null;
            if (s.preferSevereFirst)
                return candidates.OrderByDescending(h => h.Severity).First();
            return candidates.TryRandomElement(out var r) ? r : null;
        }

        private static bool IsCurable(Hediff h, LOSettings s)
        {
            if (h?.def == null) return false;
            if (LOApi.IsRegrowing(h)) return false;
            if (s.healPermanent && h.IsPermanent()) return true;
            if (s.healChronic && h.def.chronic) return true;
            if (s.healToxic && ToxicDefNames.Contains(h.def.defName)) return true;
            if (s.healTraumaSavant && h.def.defName == "TraumaSavant") return true;
            return false;
        }

        private static void HealHediff(Pawn pawn, Hediff hediff, LOSettings s)
        {
            if (s.instantCure)
            {
                RemoveWithMessage(pawn, hediff);
                return;
            }
            float mean = Mathf.Max(0.0005f, s.healMeanPercent);
            float pct = Mathf.Max(0.001f, Rand.Gaussian(mean, mean / 2f));
            float maxHP = hediff.Part == null ? 1f : hediff.Part.def.GetMaxHealth(pawn);
            float healAmount = hediff.IsPermanent() ? maxHP * pct : pct;
            if (hediff.Severity - healAmount < 0.01f) RemoveWithMessage(pawn, hediff);
            else hediff.Severity -= healAmount;
        }

        private static void RemoveWithMessage(Pawn pawn, Hediff hediff)
        {
            string label = hediff.Label;
            pawn.health.RemoveHediff(hediff);
            if (PawnUtility.ShouldSendNotificationAbout(pawn))
            {
                Messages.Message("MessagePermanentWoundHealed".Translate(
                        "Luciferium", pawn.LabelShort, label, pawn.Named("PAWN")),
                    pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        private static void TryCureOneAddiction(Pawn pawn)
        {
            var h = pawn.health.hediffSet.hediffs.FirstOrDefault(x =>
                x?.def != null && x.def.defName != "LuciferiumAddiction" &&
                (x is Hediff_Addiction || x.def.defName.EndsWith("Tolerance")));
            if (h != null) pawn.health.RemoveHediff(h);
        }

        private static bool FoodOk(Pawn pawn, LOSettings s)
        {
            var food = pawn.needs?.food;
            if (food == null) return true;
            return food.CurLevelPercentage * 100f >= s.regrowFoodFloorPercent;
        }

        private void TryRegrow(Pawn pawn, LOSettings s)
        {
            // Don't start regrowing a (potentially large) part on a pawn who is downed or badly wounded — adding
            // the regrow injury while near death could tip the lethal-damage threshold. Wait until they're stable.
            if (pawn.Downed) return;
            if (pawn.health?.summaryHealth != null && pawn.health.summaryHealth.SummaryHealthPercent < 0.5f) return;

            BodyPartRecord part = LOApi.FindBiggestMissingPart(pawn);
            if (part == null) return;
            HediffDef regrowDef = LOApi.RegrowingDef;
            if (regrowDef == null) return;

            // Loop guard: the same part being found missing again right after we restored it means something else
            // (a race/body mod) keeps removing it. Restoring a part is the most expensive thing we do, so don't
            // ping-pong with that mod forever.
            int now = Find.TickManager?.TicksGame ?? 0;
            bool quickRepeat = part.Index == lastRegrowPartIndex && now - lastRegrowTick < RegrowRepeatWindowTicks;
            lastRegrowTick = now;
            if (quickRepeat)
            {
                if (++regrowRepeats >= RegrowRepeatsToBlock)
                {
                    Log.Warning($"[LuciferiumOverhaul] {pawn.LabelShort}'s {part.Label} (race {pawn.def?.defName}) went missing again " +
                                    $"{regrowRepeats} times right after regrowing; another mod keeps removing it. Limb regrowth switched off for this pawn.");
                    regrowBlocked = true;
                    return;
                }
            }
            else
            {
                lastRegrowPartIndex = part.Index;
                regrowRepeats = 0;
            }
            pawn.health.RestorePart(part);
            pawn.health.AddHediff(HediffMaker.MakeHediff(regrowDef, pawn, part));
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref ticksToHeal, "loTicksToHeal", -1);
            Scribe_Values.Look(ref regrowBlocked, "loRegrowBlocked", false);
        }
    }
}
