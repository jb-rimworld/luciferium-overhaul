using Verse;

namespace LuciferiumOverhaul
{
    public class HediffCompProperties_LOHeal : HediffCompProperties_HealPermanentWounds
    {
        // Drug = LuciferiumHigh; HostGene = the mechanite gene hediff (becomes RegenerationGene while that gene is active);
        // ScarlessGene = the hidden parity hediff for the vanilla scarless gene.
        public LOHealSource source = LOHealSource.Drug;

        public HediffCompProperties_LOHeal()
        {
            compClass = typeof(HediffComp_LOHeal);
        }
    }

    // Thin wrapper around LOHealEngine. Subclasses the vanilla HediffComp_HealPermanentWounds ON PURPOSE: Hospital
    // Beds Gen 2 (and anything else) detects "this pawn is already being healed" via an `is HediffComp_HealPermanentWounds`
    // check, so cooperation / no-double-heal works with zero cross-references.
    public class HediffComp_LOHeal : HediffComp_HealPermanentWounds
    {
        public LOHealState state = new LOHealState();

        public HediffCompProperties_LOHeal LOProps => (HediffCompProperties_LOHeal)props;

        public LOHealSource Source
        {
            get
            {
                var src = LOProps?.source ?? LOHealSource.Drug;
                if (src == LOHealSource.HostGene && LOGenes.RegenActive(Pawn)) return LOHealSource.RegenerationGene;
                return src;
            }
        }

        public override void CompPostMake()
        {
            base.CompPostMake();
            state.ticksToHeal = -1;
        }

        // Fully replaces vanilla's 15-30 day cure. We deliberately do NOT call base.
        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            LOHealEngine.TickInterval(Pawn, Source, state, delta, parent.LabelCap);
        }

        public override string CompTipStringExtra => LOHealEngine.Describe(Pawn, Source, state);

        public override string CompDebugString() => "LO source " + Source + ", ticksToHeal " + state.ticksToHeal + ", regrowBlocked " + state.regrowBlocked;

        public override void CompExposeData()
        {
            base.CompExposeData();
            state.Expose("lo"); // keys loTicksToHeal / loRegrowBlocked are the ones the 1.x comp wrote
        }
    }
}
