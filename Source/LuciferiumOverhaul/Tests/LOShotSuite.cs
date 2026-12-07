#if JB_TESTS
// lo.shots: Workshop gallery shots and a clip (explicit only). JB_UI_SHOTS=1 jbmod LuciferiumOverhaul test lo.shots <label>;
// pictures land in /private/tmp/claude-501/hh_tests/jb_shots_<label>/. Test code only, never shipped.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using JBFramework;
using JBFramework.Testing;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace LuciferiumOverhaul.Tests
{
    // draws the vanilla tooltip (the very same ActiveTip a hover uses) at a place next to a pawn, so a tooltip can be in a shot
    internal sealed class PawnTipWindow : Window
    {
        private readonly Pawn pawn; private readonly string tip; private readonly Vector2 offset;
        public PawnTipWindow(Pawn pawn, string tip, Vector2 offset)
        {
            this.pawn = pawn; this.tip = tip; this.offset = offset;
            doCloseX = false; forcePause = false; absorbInputAroundWindow = false; preventCameraMotion = false; drawShadow = false; doWindowBackground = false; layer = WindowLayer.Super;
        }
        public override Vector2 InitialSize => new Vector2(10f, 10f);
        protected override void SetInitialSizeAndPosition() => windowRect = new Rect(0f, 0f, 10f, 10f);
        public override void DoWindowContents(Rect inRect) { }
        public override void PostOpen() { base.PostOpen(); }
        public override void WindowOnGUI()
        {
            Vector2 at = pawn.DrawPos.MapToUIPosition() + offset;
            new ActiveTip(new TipSignal(tip, 4712)).DrawTooltip(at);
        }
    }

    internal sealed class ShotSuite : LOSuite
    {
        public override string Name => "lo.shots";
        public override bool ExplicitOnly => true;
        public override bool DrivenByFrames => true;
        public override int MaxFrames => 30000;

        private static IEnumerable<int> Settle(Func<bool> done, int max)
        {
            for (int i = 0; i < max && !done(); i++) { Cam.Apply(); yield return 1; }
        }

        public override IEnumerable<int> Run(TestContext t)
        {
            Save();
            var map = t.Map;
            var made = new List<Thing>();
            var pawnsMade = new List<Pawn>();
            Prefs.DevMode = false; Sh.NoTips = true; Sh.NoAlerts = true;
            try { typeof(KitMod).Assembly.GetType("JBFramework.KitFirstStartCard")?.GetField("Suppressed", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.SetValue(null, true); } catch { }
            foreach (int y in Sh.Wait(5)) yield return y;
            Sh.Noon(map); Sh.Pause();
            try
            {
                Better();
                foreach (int y in Sh.Wait(3)) yield return y;
                // the 2.3.0 pace: one limb at a time, but fast enough to see in a shot; no nutrition drain, no pause while hungry
                Set("regrowShedInferior", true);
                Set("respectIdeology", false);

                // ---- 1. the welcome card with the presets
                using (t.ScreenHeight(720))
                {
                    var card = t.OpenWelcomeCard();
                    foreach (int y in Sh.Take(t, "welcome", 10)) yield return y;
                    card?.Close(false);
                }
                foreach (int y in Sh.Wait(3)) yield return y;

                // ---- 2. the ward: a small room, three beds
                var floor = DefDatabase<TerrainDef>.GetNamedSilentFail("SterileTile") ?? TerrainDefOf.WoodPlankFloor;
                var wall = DefDatabase<ThingDef>.GetNamedSilentFail("BlocksMarble") ?? DefDatabase<ThingDef>.GetNamedSilentFail("BlocksSandstone") ?? ThingDefOf.WoodLog;
                t.Check(Sh.Room(map, 8, 4, floor, wall, out CellRect room, made), "a room for the ward");
                var beds = new List<Building_Bed>();
                for (int i = 0; i < 3; i++)
                    beds.Add((Building_Bed)Sh.Put(map, ThingDefOf.Bed, new IntVec3(room.minX + 1 + i * 3, 0, room.minZ + 1), Rot4.North, ThingDefOf.Steel, made));
                if (DefDatabase<ThingDef>.GetNamedSilentFail("TorchLamp") is ThingDef torch) { Sh.Put(map, torch, new IntVec3(room.minX, 0, room.maxZ), Rot4.North, null, made); Sh.Put(map, torch, new IntVec3(room.maxX, 0, room.maxZ), Rot4.North, null, made); }
                Sh.RemoveBlood(map, room.ExpandedBy(8));

                Pawn Mk(Building_Bed bed)
                {
                    var p = NewPawn(true);
                    foreach (var tr in p.story.traits.allTraits.Where(x => x.def.defName == "Transhumanist").ToList()) p.story.traits.RemoveTrait(tr);
                    p.needs.food.CurLevelPercentage = 0.9f;
                    GenSpawn.Spawn(p, bed.GetSleepingSlotPos(0), map);
                    // a scratch they do not care for keeps them in bed (patients) and the bed visible with them in it
                    var torso = Parts(p, "Torso").First();
                    var sc = HediffMaker.MakeHediff(DefDatabase<HediffDef>.GetNamed("Scratch"), p, torso); sc.Severity = 1f; p.health.AddHediff(sc, torso);
                    p.playerSettings.medCare = MedicalCareCategory.NoCare;
                    p.needs.rest.CurLevelPercentage = 0.9f;
                    p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.LayDown, bed), JobCondition.InterruptForced);
                    pawnsMade.Add(p);
                    return p;
                }
                Pawn a = Mk(beds[0]), b = Mk(beds[1]), c = Mk(beds[2]);
                Sh.Speed(TimeSpeed.Fast);
                foreach (int y in Settle(() => a.InBed() && b.InBed() && c.InBed(), 600)) yield return y;
                t.Check(a.InBed() && b.InBed() && c.InBed(), "three patients lie in their beds");
                Cam.Set(room.CenterCell, 4.4f, 0f, 0.1f);

                // A: a missing leg and a missing hand; the leg is regrowing, the hand waits its turn (2.3.0, one limb at a time)
                var leg = Parts(a, "Leg").First(); var hand = Parts(a, "Hand").First();
                Missing(a, leg, HediffDefOf.Cut); Missing(a, hand, HediffDefOf.Cut);
                var hiA = GiveHigh(a);
                Proc(a, HealComp(hiA));
                var rg = a.health.hediffSet.hediffs.OfType<Hediff_LORegrowing>().FirstOrDefault();
                t.Check(rg != null, "the leg is regrowing");
                t.Check(a.health.hediffSet.PartIsMissing(hand), "the hand waits (one at a time)");
                if (rg != null) rg.Severity = rg.Part.def.GetMaxHealth(a) * 0.55f;   // a bit under half grown
                // B: a peg leg that is about to come off
                var legB = Parts(b, "Leg").First();
                Install(b, "PegLeg", legB);
                var hiB = GiveHigh(b);
                // C: someone with a whole body on the drug, for the high's tooltip
                var hiC = GiveHigh(c);
                Set("regrowPercentPerDay", 0.12f);
                foreach (int y in Sh.Wait(4)) yield return y;
                Sh.RemoveBlood(map, room.ExpandedBy(8));
                Sh.Pause();
                foreach (int y in Sh.Wait(10)) yield return y;
                foreach (int y in Sh.Take(t, "ward")) yield return y;

                // ---- 3. the tooltip of the regrowing limb, drawn next to the pawn
                string tipReg = rg != null ? rg.GetTooltip(a, false) : "";
                t.Note("regrow tip: " + tipReg.Replace('\n', '|'));
                using (t.ScreenHeight(600))
                {
                    Cam.Set(beds[0].Position, 4.4f, 1.8f, 0.5f);
                    var tw = new PawnTipWindow(a, tipReg, new Vector2(40f, -40f));
                    Find.WindowStack.Add(tw);
                    foreach (int y in Sh.Take(t, "regrow_tip", 6)) yield return y;
                    tw.Close(false);
                }
                foreach (int y in Sh.Wait(2)) yield return y;
                // the same for the second hediff of the pawn: the high with the next heal event
                string tipHigh = hiA.GetTooltip(a, false);
                t.Note("high tip: " + tipHigh.Replace('\n', '|'));
                using (t.ScreenHeight(720))
                {
                    var tw2 = new PawnTipWindow(a, tipHigh, new Vector2(40f, -300f));
                    Find.WindowStack.Add(tw2);
                    foreach (int y in Sh.Take(t, "high_tip", 6)) yield return y;
                    tw2.Close(false);
                }
                Cam.Set(room.CenterCell, 4.4f, 0f, 0.1f);
                foreach (int y in Sh.Wait(2)) yield return y;

                // ---- 4. the Health tab of that pawn: the regrowing leg and the waiting hand in the list
                using (t.ScreenHeight(720))
                {
                    Find.Selector.ClearSelection(); Find.Selector.Select(a, false, false);
                    foreach (int y in Sh.Wait(4)) yield return y;
                    try { InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Health)); } catch (Exception e) { t.Note("tab: " + e.Message); }
                    foreach (int y in Sh.Take(t, "health_tab", 8)) yield return y;
                    Find.Selector.ClearSelection();
                    try { Find.MainTabsRoot.EscapeCurrentTab(false); } catch { }
                }
                foreach (int y in Sh.Wait(3)) yield return y;

                // ---- 5. a prosthetic comes off (2.2.0): the health tab of the patient before and after, and a clip of the event
                Cam.Set(beds[1].Position, 4.4f, 0f, 0.4f);
                bool shed = false;
                using (t.ScreenHeight(720))
                {
                    Find.Selector.ClearSelection(); Find.Selector.Select(b, false, false);
                    foreach (int y in Sh.Wait(4)) yield return y;
                    try { InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Health)); } catch (Exception e) { t.Note("tab: " + e.Message); }
                    foreach (int y in Sh.Take(t, "peg_health_before", 8)) yield return y;
                    Sh.KeepMessages = true;
                    Sh.Speed(TimeSpeed.Normal);
                    foreach (int y in Sh.Clip(t, "clip", 54, 3, i =>
                    {
                        if (i == 14 && !shed) { shed = true; Proc(b, HealComp(hiB)); }
                        Cam.Apply();
                    })) yield return y;
                    Sh.Pause();
                    foreach (int y in Sh.Wait(6)) yield return y;
                    foreach (int y in Sh.Take(t, "peg_health", 8)) yield return y;
                    Find.Selector.ClearSelection();
                    try { Find.MainTabsRoot.EscapeCurrentTab(false); } catch { }
                }
                t.Check(shed && !b.health.hediffSet.hediffs.Any(h => h is Hediff_AddedPart), "the peg leg is off");
                try { var last = Find.Archive.ArchivablesListForReading.OfType<Message>().LastOrDefault(); t.Note("last message: " + (last?.text ?? "none")); } catch { }
                foreach (int y in Sh.Wait(6)) yield return y;
                foreach (int y in Sh.Take(t, "peg_after", 4)) yield return y;

                // ---- 6. the settings window: overview and Limb regrowth
                Sh.KeepMessages = false;
                Cam.Off();
                Restore(); Better();   // the settings pages show the real defaults, not the values this suite set for the scene
                foreach (int y in Sh.Wait(3)) yield return y;
                using (t.ScreenHeight(720))
                    foreach (var page in new[] { "overview", "section:" + LOMod.SecRegrowth })
                    {
                        K.OpenSettings(page);
                        var win = Find.WindowStack.Windows.OfType<Dialog_ModSettings>().LastOrDefault();
                        t.KeepOpen(win);
                        foreach (int y in Sh.Take(t, "settings_" + page.Replace(':', '_'), 8)) yield return y;
                        win?.Close(false);
                        foreach (int y in Sh.Wait(2)) yield return y;
                    }
                // ---- 7. the xenotype editor with the Luciferian genes
                if (ModsConfig.BiotechActive)
                {
                    LOGenes.Resolve();
                    using (t.ScreenHeight(720))
                    {
                        var dlg = new Dialog_CreateXenotype(0, null) { forcePause = false };
                        var tp = typeof(Dialog_CreateXenotype);
                        var sel = (List<GeneDef>)tp.GetField("selectedGenes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dlg);
                        var collapsed = (Dictionary<GeneCategoryDef, bool>)tp.GetField("collapsedCategories", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dlg);
                        var cat = LOGenes.Host.displayCategory;
                        foreach (var c2 in collapsed.Keys.ToList()) collapsed[c2] = c2 != cat;
                        sel.AddRange(LOGenes.Luciferian.genes);
                        typeof(GeneCreationDialogBase).GetField("ignoreRestrictions", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.SetValue(dlg, true);
                        tp.GetField("xenotypeName", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy)?.SetValue(dlg, LOGenes.Luciferian.LabelCap.ToString());
                        typeof(GeneCreationDialogBase).GetMethod("OnGenesChanged", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dlg, null);
                        Find.WindowStack.Add(dlg);
                        foreach (int y in Sh.Take(t, "genes", 10)) yield return y;
                        dlg.Close(false);
                    }
                    foreach (int y in Sh.Wait(3)) yield return y;
                }
                Cam.Off();
            }
            finally
            {
                Cam.Off(); Sh.KeepMessages = false;
                foreach (var th in made) { try { if (!th.Destroyed) th.Destroy(); } catch { } }
                Restore();
            }
            t.Check(true, "shots done");
        }

        private static List<BodyPartRecord> Parts(Pawn p, string def) => p.RaceProps.body.AllParts.Where(x => x.def.defName == def).ToList();
        private static Hediff Install(Pawn p, string hediff, BodyPartRecord part)
        {
            var def = DefDatabase<HediffDef>.GetNamedSilentFail(hediff);
            if (def == null) return null;
            p.health.AddHediff(HediffMaker.MakeHediff(def, p, part), part);
            return p.health.hediffSet.hediffs.FirstOrDefault(x => x.def == def && x.Part == part);
        }
    }
}
#endif
