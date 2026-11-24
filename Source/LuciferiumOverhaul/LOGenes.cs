using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // Biotech gene family (M6). All defs live in Common/Biotech (loaded only with Biotech). The C# types exist always
    // and simply find no defs without Biotech.
    public static class LOGenes
    {
        public const float RegenSeverity = 2f;
        public const float HostSeverity = 1f;

        private static bool looked;
        public static GeneDef Dependency, Impervious, Host, Regen, Stable, TotalHealing;
        public static XenotypeDef Luciferian;
        private static HediffDef hostHediff, scarlessHediff;
        private static NeedDef luciNeed;
        private static ChemicalDef luciChem;

        public static void Resolve()
        {
            if (looked) return;
            looked = true;
            Dependency = DefDatabase<GeneDef>.GetNamedSilentFail("LO_LuciferiumDependency");
            Impervious = DefDatabase<GeneDef>.GetNamedSilentFail("LO_LuciferiumImpervious");
            Host = DefDatabase<GeneDef>.GetNamedSilentFail("LO_MechaniteHost");
            Regen = DefDatabase<GeneDef>.GetNamedSilentFail("LO_MechaniteRegeneration");
            Stable = DefDatabase<GeneDef>.GetNamedSilentFail("LO_StableMechanites");
            TotalHealing = DefDatabase<GeneDef>.GetNamedSilentFail("TotalHealing");
            Luciferian = DefDatabase<XenotypeDef>.GetNamedSilentFail("LO_Luciferian");
        }

        public static HediffDef HostHediff => hostHediff ?? (hostHediff = DefDatabase<HediffDef>.GetNamedSilentFail("LO_HostMechanites"));
        public static HediffDef ScarlessHediff => scarlessHediff ?? (scarlessHediff = DefDatabase<HediffDef>.GetNamedSilentFail("LO_ScarlessMechanites"));
        public static NeedDef LuciNeed => luciNeed ?? (luciNeed = DefDatabase<NeedDef>.GetNamedSilentFail("Chemical_Luciferium"));
        public static ChemicalDef LuciChemical => luciChem ?? (luciChem = DefDatabase<ChemicalDef>.GetNamedSilentFail("Luciferium"));

        private static bool HasActive(Pawn p, GeneDef g) => g != null && p?.genes != null && p.genes.HasActiveGene(g);

        // Stable mechanites keep the pawn alive without doses; they do not keep the high (see HediffComp_LOWearOff).
        public static bool StableActive(Pawn p) { Resolve(); return HasActive(p, Stable); }

        // Cheap checks used by the engine: the mechanite hediff carries the state (severity 1 = host, 2 = regeneration).
        public static bool HostActive(Pawn p)
        {
            var h = HostHediff == null ? null : p?.health?.hediffSet?.GetFirstHediffOfDef(HostHediff);
            return h != null;
        }

        public static bool RegenActive(Pawn p)
        {
            if (!LOAreas.Works(LOArea.Genes)) return false;
            var h = HostHediff == null ? null : p?.health?.hediffSet?.GetFirstHediffOfDef(HostHediff);
            return h != null && h.Severity >= (HostSeverity + RegenSeverity) / 2f;
        }

        // Keeps the mechanite hediff in line with the pawn's active genes. Called by the genes and by the hediff itself.
        public static void Sync(Pawn p)
        {
            if (p?.health?.hediffSet == null || HostHediff == null || p.Dead) return;
            Resolve();
            bool regen = HasActive(p, Regen);
            bool want = LOAreas.Works(LOArea.Genes) && (regen || HasActive(p, Host));
            var h = p.health.hediffSet.GetFirstHediffOfDef(HostHediff);
            if (want)
            {
                float sev = regen ? RegenSeverity : HostSeverity;
                if (h == null)
                {
                    h = HediffMaker.MakeHediff(HostHediff, p);
                    h.Severity = sev;
                    p.health.AddHediff(h);
                }
                else if (Mathf.Abs(h.Severity - sev) > 0.01f) h.Severity = sev;
            }
            else if (h != null)
            {
                p.health.RemoveHediff(h);
            }
        }

        // Keeps the hidden scarless-parity hediff on pawns with an active vanilla scarless gene (M8).
        public static void SyncScarless(Pawn p)
        {
            if (p?.health?.hediffSet == null || ScarlessHediff == null || p.Dead) return;
            Resolve();
            bool want = LOAreas.IsOn(LOArea.ScarlessParity) && HasActive(p, TotalHealing);
            var h = p.health.hediffSet.GetFirstHediffOfDef(ScarlessHediff);
            if (want && h == null) p.health.AddHediff(HediffMaker.MakeHediff(ScarlessHediff, p));
            else if (!want && h != null) p.health.RemoveHediff(h);
        }

        public static bool ScarlessWanted(Pawn p) => LOAreas.IsOn(LOArea.ScarlessParity) && HasActive(p, TotalHealing);

        // Every 2000 ticks (LOMod.OnTick): keeps the hidden scarless-parity hediff on pawns with the vanilla scarless gene.
        public static void ScarlessSweep()
        {
            if (!ModsConfig.BiotechActive) return;
            Resolve();
            if (TotalHealing == null || ScarlessHediff == null) return;
            bool on = LOAreas.IsOn(LOArea.ScarlessParity);
            var pawns = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive;
            for (int i = 0; i < pawns.Count; i++)
            {
                var p = pawns[i];
                if (p?.genes == null) continue;
                // Only touch pawns that have the gene, or that still carry our hediff after the area was switched off.
                if (on ? p.genes.HasActiveGene(TotalHealing) : p.health.hediffSet.HasHediff(ScarlessHediff))
                    SyncScarless(p);
            }
        }

        // ------------------------------------------------------------------ def mutation (from LODefApplier)
        private static readonly FieldInfo CachedDescField = typeof(GeneDef).GetField("cachedDescription", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly Dictionary<GeneDef, List<string>> BaseEffects = new Dictionary<GeneDef, List<string>>();

        public static void ApplyDefs(LOCfg s)
        {
            Resolve();
            if (Host == null) return; // no Biotech
            var ours = new[] { Dependency, Impervious, Host, Regen, Stable };
            // Cheat-free by default (G13d): our genes reach NPCs, traders and genepacks only with the area on AND the setting on.
            var ed = JBFramework.KitDefEdits.For(LOMod.K);
            bool npc = LOAreas.IsOn(LOArea.Genes) && s.genesOnNPCs;
            foreach (var g in ours)
            {
                if (g == null) continue;
                ed.Set(g, "canGenerateInGeneSet", npc, LODefApplier.GroupGenes);
                ed.Set(g, "selectionWeight", npc ? 0.15f : 0f, LODefApplier.GroupGenes);
            }
            if (Luciferian != null) ed.Set(Luciferian, "factionlessGenerationWeight", npc ? 0.2f : 0f, LODefApplier.GroupGenes);

            // Host mechanite hediff: buffs are the drug's live numbers (vanilla while the mood area is off) scaled by the host power.
            if (HostHediff?.stages != null)
            {
                float f = Mathf.Clamp01(s.hostGenePowerPercent / 100f);
                foreach (var st in HostHediff.stages)
                {
                    st.painFactor = Mathf.Lerp(1f, LODefApplier.LivePainFactor, f);
                    if (st.capMods == null) st.capMods = new List<PawnCapacityModifier>();
                    foreach (var (capName, _) in LODefApplier.CapMap)
                        LODefApplier.SetCapMod(st.capMods, capName, LODefApplier.LiveCap(capName) * f);
                }
            }

            // Gene texts from the live numbers (players found other mods' gene texts confusing).
            float healDays = LOHealEngine.IntervalFor(LOHealSource.HostGene, s) / 60000f;
            float fullDays = s.MeanHealIntervalTicks / 60000f;
            float limbDays = s.regrowPercentPerDay > 0f ? 0.85f / s.regrowPercentPerDay : float.PositiveInfinity;
            SetEffects(Host,
                "LO_GeneFxHostBuffs".Translate((s.hostGenePowerPercent / 100f).ToStringPercent().Named("PCT")),
                s.hostGeneHeals ? (string)"LO_GeneFxHeals".Translate(PeriodString(healDays).Named("TIME")) : null);
            SetEffects(Regen,
                "LO_GeneFxRegenHeals".Translate(PeriodString(fullDays).Named("TIME")),
                s.regenGeneRegrowsLimbs ? (string)"LO_GeneFxRegrow".Translate((float.IsInfinity(limbDays) ? "-" : limbDays.ToString("0")).Named("DAYS")) : null);
            // Every gene that lets a pawn hold the high without an addiction says when the high fades (exploit guard, see wear-off).
            string wearLine = WearOffLine(s);
            SetEffects(Stable,
                "LO_GeneFxStable".Translate((s.stableNeedFloorPercent / 100f).ToStringPercent().Named("PCT")), wearLine);
            SetEffects(Impervious, wearLine);
            SetEffects(Dependency, wearLine);

            // Another mod already generates Luciferium genes (e.g. by switching vanilla gene generation on): say so once.
            var other = OtherLuciferiumGene();
            if (other != null)
                LOMod.K.Log.Once("otherLuciGene", JBFramework.KitLogLevel.Info, "Genes", "Another Luciferium gene is loaded (" + other.defName + ", " + (other.modContentPack?.Name ?? "?") +
                                 "). It shares the exclusion tag Addiction_Luciferium with ours, so a xenotype can carry only one of them.");
        }

        public static string WearOffLine(LOCfg s)
        {
            float wo = s.EffectiveWearOffDays;
            return s.wearOffEnabled && !float.IsInfinity(wo)
                ? (string)"LO_GeneFxWearOff".Translate(wo.ToString("0.#").Named("DAYS"))
                : (string)"LO_GeneFxNoWearOff".Translate();
        }

        public static GeneDef OtherLuciferiumGene()
        {
            foreach (var g in DefDatabase<GeneDef>.AllDefsListForReading)
                if (g.chemical != null && g.chemical == LuciChemical && g != Dependency && g != Impervious) return g;
            return null;
        }

        private static string PeriodString(float days)
        {
            if (days < 1f) return "LO_Hours".Translate((days * 24f).ToString("0.#"));
            return "LO_Days".Translate(days.ToString("0.#"));
        }

        private static void SetEffects(GeneDef g, params string[] lines)
        {
            if (g == null) return;
            if (!BaseEffects.TryGetValue(g, out var baseList))
            {
                baseList = g.customEffectDescriptions != null ? new List<string>(g.customEffectDescriptions) : new List<string>();
                BaseEffects[g] = baseList;
            }
            var list = new List<string>(baseList);
            foreach (var l in lines) if (!l.NullOrEmpty()) list.Add(l);
            JBFramework.KitDefEdits.For(LOMod.K).Set(g, "customEffectDescriptions", list, LODefApplier.GroupGenes);
            try { CachedDescField?.SetValue(g, null); } catch { /* cosmetic only */ }
        }
    }

    // ---------------------------------------------------------------------- gene classes

    // Base for our genes: inert while the Genes area is switched off.
    public class Gene_LOGated : Gene
    {
        public override bool Active => base.Active && LOAreas.Works(LOArea.Genes);
    }

    // Vanilla genetic dependency mechanics (need, deficiency, coma, death; pawns take pills on their own), gated.
    public class Gene_LODependency : Gene_ChemicalDependency
    {
        public override bool Active => base.Active && LOAreas.Works(LOArea.Genes);
    }

    // Mechanite host and mechanite regeneration: both keep the LO_HostMechanites hediff on the pawn.
    public class Gene_LOHost : Gene_LOGated
    {
        public override void PostAdd()
        {
            base.PostAdd();
            if (ModLister.CheckBiotech("Mechanite genes")) LOGenes.Sync(pawn);
        }

        public override void PostRemove()
        {
            base.PostRemove();
            LOGenes.Sync(pawn);
        }

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (pawn.IsHashIntervalTick(250, delta)) LOGenes.Sync(pawn);
        }
    }

    // Stable mechanites: the Luciferium need never falls into withdrawal; a genetic Luciferium dependency stops short of the coma.
    public class Gene_LOStable : Gene_LOGated
    {
        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (!pawn.IsHashIntervalTick(250, delta)) return;
            var s = LOMod.Cfg;
            if (s == null) return;
            float floor = Mathf.Clamp(s.stableNeedFloorPercent, 2f, 9f) / 100f;
            if (LOGenes.LuciNeed != null && pawn.needs?.TryGetNeed(LOGenes.LuciNeed) is Need_Chemical need && need.CurLevel < floor)
                need.CurLevel = floor;

            var hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is Hediff_ChemicalDependency dep && dep.chemical == LOGenes.LuciChemical)
                {
                    float coma = dep.def.stages != null && dep.def.stages.Count > 3 ? dep.def.stages[3].minSeverity : 6f;
                    if (dep.Severity > coma - 0.05f) dep.Severity = coma - 0.05f;
                }
            }
        }
    }

    // ---------------------------------------------------------------------- hediffs

    // The mechanite hediff of the host / regeneration genes. Removes itself when no such gene is active any more.
    public class Hediff_LOMechanites : HediffWithComps
    {
        [Unsaved] private bool wantRemove;

        public override bool ShouldRemove => wantRemove || base.ShouldRemove;

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (!pawn.IsHashIntervalTick(250, delta)) return;
            LOGenes.Resolve();
            bool anyGene = pawn.genes != null && LOAreas.Works(LOArea.Genes) &&
                           ((LOGenes.Host != null && pawn.genes.HasActiveGene(LOGenes.Host)) ||
                            (LOGenes.Regen != null && pawn.genes.HasActiveGene(LOGenes.Regen)));
            wantRemove = !anyGene;
            if (anyGene) LOGenes.Sync(pawn); // keeps the host/regeneration stage right
        }
    }

    // Hidden parity hediff for the vanilla scarless gene (runs the heal engine at the scarless interval).
    public class Hediff_LOScarless : HediffWithComps
    {
        [Unsaved] private bool wantRemove;

        public override bool ShouldRemove => wantRemove || base.ShouldRemove;

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (pawn.IsHashIntervalTick(500, delta)) wantRemove = !LOGenes.ScarlessWanted(pawn);
        }
    }

    // ---------------------------------------------------------------------- wear-off (on LuciferiumHigh)

    public class HediffCompProperties_LOWearOff : HediffCompProperties
    {
        public HediffCompProperties_LOWearOff() { compClass = typeof(HediffComp_LOWearOff); }
    }

    // A pawn that is not addicted (impervious gene, dependency gene, another mod's immunity) would keep the high
    // forever after one pill; so would an addicted carrier of stable mechanites (the need never reaches withdrawal).
    // With this comp the high fades N days after the last dose instead. Only a plain addiction anchors it (vanilla rules:
    // the high stays, and withdrawal is the price). Native host mechanites do not anchor it: one pill on an impervious host
    // would otherwise be a permanent full-strength buff.
    public class HediffComp_LOWearOff : HediffComp
    {
        public int ticksSinceDose;
        private int checkCounter;
        private bool wornOff;

        public override bool CompShouldRemove => wornOff;
        private static HediffDef addiction;

        public void Notify_Dosed() { ticksSinceDose = 0; wornOff = false; }

        public override void CompPostMerged(Hediff other)
        {
            base.CompPostMerged(other);
            Notify_Dosed();
        }

        private bool Applies(LOCfg s)
        {
            if (!LOAreas.IsOn(LOArea.WearOff)) return false;
            if (float.IsInfinity(s.EffectiveWearOffDays)) return false;
            if (addiction == null) addiction = DefDatabase<HediffDef>.GetNamedSilentFail("LuciferiumAddiction");
            var hs = Pawn.health.hediffSet;
            bool addicted = addiction != null && hs.HasHediff(addiction);
            if (addicted && !LOGenes.StableActive(Pawn)) return false; // vanilla rules: the addiction anchors the high
            return true;
        }

        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            ticksSinceDose += delta;
            checkCounter += delta;
            if (checkCounter < 250) return;
            checkCounter = 0;
            var s = LOMod.Cfg;
            if (s == null || !Applies(s)) return;
            if (wornOff || ticksSinceDose < s.EffectiveWearOffDays * 60000f) return;
            wornOff = true; // removed by the health tracker through CompShouldRemove (never mid-iteration)
            if (PawnUtility.ShouldSendNotificationAbout(Pawn))
                Messages.Message("LO_MsgWoreOff".Translate(Pawn.Named("PAWN")), Pawn, MessageTypeDefOf.NeutralEvent);
        }

        public override string CompTipStringExtra
        {
            get
            {
                var s = LOMod.Cfg;
                if (s == null || !Applies(s)) return null;
                float left = s.EffectiveWearOffDays - ticksSinceDose / 60000f;
                return "LO_TipWearOff".Translate(Mathf.Max(0f, left).ToString("0.#").Named("DAYS"));
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref ticksSinceDose, "loTicksSinceDose", 0);
        }
    }
}
