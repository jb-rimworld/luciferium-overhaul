using Verse;

namespace LuciferiumOverhaul
{
    // Per-game hook. Today: re-applies the settings to the defs when a game starts or loads, and keeps the hidden
    // scarless-parity hediff on pawns with the vanilla scarless gene (M8). The kit's per-save profile (next wave)
    // will live here too. Holds no data of its own yet.
    public class LOGameComponent : GameComponent
    {
        private const int SweepInterval = 2000;

        public LOGameComponent(Game game) { }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            LODefApplier.ApplyAll();
        }

        public override void GameComponentTick()
        {
            var tm = Find.TickManager;
            if (tm == null || tm.TicksGame % SweepInterval != 0) return;
            if (!ModsConfig.BiotechActive) return;
            try
            {
                LOGenes.Resolve();
                if (LOGenes.TotalHealing == null || LOGenes.ScarlessHediff == null) return;
                bool on = LOAreas.IsOn(LOArea.ScarlessParity);
                var pawns = RimWorld.PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive;
                for (int i = 0; i < pawns.Count; i++)
                {
                    var p = pawns[i];
                    if (p?.genes == null) continue;
                    // Only touch pawns that have the gene, or that still carry our hediff after the area was switched off.
                    if (on ? p.genes.HasActiveGene(LOGenes.TotalHealing) : p.health.hediffSet.HasHediff(LOGenes.ScarlessHediff))
                        LOGenes.SyncScarless(p);
                }
            }
            catch (System.Exception e)
            {
                Log.WarningOnce("[LuciferiumOverhaul] Scarless sweep failed: " + e.Message, 0x10CA03);
            }
        }
    }
}
