#if JB_TESTS
// In-game suites for the two features the owner asked for by name: the Biotech gene family (lo.genes.*) and the Ideology precepts
// (lo.precepts.*), played as a player meets them. Compiled only in test builds (-p:JBTests=true).
//   jbmod LuciferiumOverhaul test lo.genes.defs,lo.genes.npc,lo.genes.ghoul,lo.genes.ui,lo.precepts.editor,lo.precepts.thoughts,lo.precepts.ui
//   jbmod LuciferiumOverhaul test lo.genes.life       (15 in-game days, explicit only)
//   jbmod LuciferiumOverhaul test lo.play5            (5 in-game days with one real luciferium user, explicit only)
// Without the DLC a suite checks that nothing of the DLC part exists and stops (no-DLC runs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using JBFramework.Testing;
using RimWorld;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul.Tests
{
    // Screenshots of the vanilla UI our defs appear in. JB_UI_SHOTS is the folder jbmod creates (empty = no screenshots).
    // FW-REQUEST: KitUiTest.Shot is internal to JBFramework.Testing, so a mod cannot reuse it (FW_requests/LuciferiumOverhaul.md #6).
    internal static class LOShots
    {
        public static string Dir
        {
            get
            {
                var v = Environment.GetEnvironmentVariable("JB_UI_SHOTS");
                if (string.IsNullOrEmpty(v) || v == "0") return null;
                return v == "1" ? GenFilePaths.ScreenshotFolderPath : v;
            }
        }

        public static void Shot(TestContext t, string name)
        {
            var d = Dir;
            if (d == null) return;
            try
            {
                Directory.CreateDirectory(d);
                ScreenCapture.CaptureScreenshot(Path.Combine(d, "lo_" + name + "_" + LanguageDatabase.activeLanguage.folderName + ".png"));
                t.Note("screenshot lo_" + name);
            }
            catch (Exception e) { t.Note("screenshot failed: " + e.Message); }
        }
    }

    // A window that shows one item the way the vanilla editors show it: its icon and label, and next to it the real vanilla tooltip
    // (ActiveTip, the same drawing code as a hover tooltip), so the tooltip text can be looked at in a screenshot.
    internal sealed class LOTipWindow : Window
    {
        private readonly Texture2D icon;
        private readonly string label, tip;
        private readonly Color iconColor;

        public LOTipWindow(Texture2D icon, Color iconColor, string label, string tip)
        {
            this.icon = icon; this.iconColor = iconColor; this.label = label; this.tip = tip;
            doCloseX = false; forcePause = false; absorbInputAroundWindow = false; preventCameraMotion = false;
        }

        public override Vector2 InitialSize => new Vector2(420f, 140f);

        protected override void SetInitialSizeAndPosition() => windowRect = new Rect(40f, 320f, InitialSize.x, InitialSize.y);   // below the message log

        public override void DoWindowContents(Rect inRect)
        {
            var r = new Rect(inRect.x, inRect.y, 90f, 90f);
            Widgets.DrawBoxSolid(r, new Color(0.2f, 0.2f, 0.2f));
            if (icon != null) { GUI.color = iconColor; GUI.DrawTexture(r.ContractedBy(6f), icon); GUI.color = Color.white; }
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(r.xMax + 12f, inRect.y, inRect.width - r.width - 12f, 60f), label);
            Text.Font = GameFont.Small;
            new ActiveTip(new TipSignal(tip, 4711)).DrawTooltip(new Vector2(windowRect.xMax + 16f, 40f));
        }
    }

    // A window that draws the vanilla ideoligion details (the same code as the Ideoligion tab and the editor) for one ideoligion.
    internal sealed class LOIdeoWindow : Window
    {
        private readonly Ideo ideo;
        private Vector2 scroll;
        private float viewHeight;
        public float ScrollY;

        public LOIdeoWindow(Ideo ideo) { this.ideo = ideo; doCloseX = false; forcePause = false; absorbInputAroundWindow = false; }

        public override Vector2 InitialSize => new Vector2(980f, Mathf.Min(1000f, UI.screenHeight - 40f));

        public override void DoWindowContents(Rect inRect)
        {
            scroll.y = ScrollY;
            IdeoUIUtility.DoIdeoDetails(inRect, ideo, ref scroll, ref viewHeight, editMode: false);
        }
    }

    internal abstract class LOGeneSuite : LOSuite
    {
        protected static readonly string[] OurGenes = { "LO_LuciferiumDependency", "LO_LuciferiumImpervious", "LO_MechaniteHost", "LO_MechaniteRegeneration", "LO_StableMechanites" };

        protected Pawn NewPawnWith(params GeneDef[] genes)
        {
            var p = NewPawn();
            foreach (var g in genes) p.genes.AddGene(g, xenogene: true);
            return p;
        }

        // A real pill, through the real ingestion path (CompDrug: need, addiction; outcome doers: the high; our comp: wear-off clock,
        // history event).
        protected static void TakePill(Pawn p)
        {
            var pill = ThingMaker.MakeThing(LODefApplier.LuciDrug);
            pill.Ingested(p, 0f);
            if (!pill.Destroyed) pill.Destroy();
        }

        protected static Hediff High(Pawn p) => p.health.hediffSet.GetFirstHediffOfDef(LODefApplier.LuciHigh);
        protected static bool Addicted(Pawn p) => p.health.hediffSet.HasHediff(LODefApplier.LuciAddiction);
        protected static Hediff_ChemicalDependency Dependency(Pawn p) =>
            p.health.hediffSet.hediffs.OfType<Hediff_ChemicalDependency>().FirstOrDefault(h => h.chemical == LOGenes.LuciChemical);

        // Long suites: name faction and settlement, else vanilla opens its naming dialog every 1000 ticks after day 4.3
        // (the harness closes it, and it comes back).
        protected static void NameColony(Map map)
        {
            if (!Faction.OfPlayer.HasName) Faction.OfPlayer.Name = "LO test colony";
            if (map?.Parent is RimWorld.Planet.Settlement st && !st.namedByPlayer) { st.Name = "LO test"; st.namedByPlayer = true; }
        }

        protected static string Biostats(GeneDef g) => "cpx " + g.biostatCpx + " met " + g.biostatMet + " arc " + g.biostatArc;

        // The save of lo.saveprep is played on (saveload phase 2, removal day): a start colony without food starves there and its
        // weakest colonist can die to animals, which once looked like a colonist vanishing because of the mod. Fed and stocked.
        protected static void FeedColony(TestContext t)
        {
            foreach (var p in t.Map.mapPawns.FreeColonistsSpawned)
                if (p.needs?.food != null) p.needs.food.CurLevel = p.needs.food.MaxLevel;
            for (int i = 0; i < 3; i++)
            {
                var meals = ThingMaker.MakeThing(ThingDefOf.MealSurvivalPack);
                meals.stackCount = Mathf.Min(meals.def.stackLimit, 10);
                GenPlace.TryPlaceThing(meals, t.FreeCellNearCenter(), t.Map, ThingPlaceMode.Near);
            }
        }
    }

    // lo.genes.defs: the gene family as the xenotype editor reads it: category, costs, exclusions, prerequisite, texts with the live
    // numbers (and their German), the Luciferian xenotype. Without Biotech: none of it exists.
    internal sealed class GeneDefsSuite : LOGeneSuite
    {
        public override string Name => "lo.genes.defs";
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            LOGenes.Resolve();
            if (!ModsConfig.BiotechActive)
            {
                t.Check(OurGenes.All(n => DefDatabase<GeneDef>.GetNamedSilentFail(n) == null) && DefDatabase<XenotypeDef>.GetNamedSilentFail("LO_Luciferian") == null,
                    "without Biotech: no gene, no xenotype of ours is loaded");
                t.Check(DefDatabase<HediffDef>.GetNamedSilentFail("LO_HostMechanites") != null, "the host hediff (core def) still loads, unused");
                yield break;
            }
            Save();
            try
            {
                Better();
                foreach (var w in Frames(3)) yield return w;
                var cat = DefDatabase<GeneCategoryDef>.GetNamedSilentFail("LO_Mechanites");
                t.Check(cat != null && OurGenes.All(n => DefDatabase<GeneDef>.GetNamed(n).displayCategory == cat), "all five genes in their own category \"" + (string)(cat?.LabelCap ?? "") + "\"");
                var genes = OurGenes.Select(n => DefDatabase<GeneDef>.GetNamed(n)).ToList();
                foreach (var g in genes) t.Note(g.defName + ": " + Biostats(g));
                // Fair costs, measured against vanilla: chemical dependency template (cpx 1, met +4), impervious template (cpx 2, met -5),
                // scarless (cpx 4, arc 1). Bad genes give metabolism, good genes cost it.
                t.Check(LOGenes.Dependency.biostatCpx == 1 && LOGenes.Dependency.biostatMet == 4, "dependency costs what vanilla's dependency genes cost (cpx 1, met +4)");
                t.Check(LOGenes.Impervious.biostatCpx == 2 && LOGenes.Impervious.biostatMet == -5, "impervious costs what vanilla's impervious genes cost (cpx 2, met -5)");
                var scarless = DefDatabase<GeneDef>.GetNamedSilentFail("TotalHealing");
                t.Check(scarless != null && LOGenes.Regen.biostatArc >= scarless.biostatArc && LOGenes.Regen.biostatCpx >= scarless.biostatCpx && LOGenes.Regen.biostatMet < 0,
                    "regeneration costs at least what scarless costs, plus metabolism (" + Biostats(LOGenes.Regen) + " vs scarless " + (scarless == null ? "-" : Biostats(scarless)) + ")");
                t.Check(genes.Where(g => g != LOGenes.Dependency).All(g => g.biostatMet < 0), "every good gene costs metabolism");
                t.Check(LOGenes.Regen.prerequisite == LOGenes.Host, "regeneration requires the host gene");
                t.Check(LOGenes.Dependency.ConflictsWith(LOGenes.Impervious), "dependency and impervious exclude each other");
                var vanillaLuci = DefDatabase<GeneDef>.AllDefs.Where(g => g.chemical == LOGenes.LuciChemical && !OurGenes.Contains(g.defName)).ToList();
                t.Note("other luciferium genes loaded: " + (vanillaLuci.Count == 0 ? "none (vanilla generates none: generateAddictionGenes false)" : string.Join(", ", vanillaLuci.Select(g => g.defName))));
                var xen = LOGenes.Luciferian;
                t.Check(xen != null && xen.genes.Count == 4 && xen.genes.Contains(LOGenes.Dependency) && xen.genes.Contains(LOGenes.Host) && xen.genes.Contains(LOGenes.Regen) && xen.genes.Contains(LOGenes.Stable),
                    "xenotype Luciferian: dependency, host, regeneration, stable");
                int cpx = xen.genes.Sum(g => g.biostatCpx), met = xen.genes.Sum(g => g.biostatMet), arc = xen.genes.Sum(g => g.biostatArc);
                t.Note("Luciferian totals: complexity " + cpx + ", metabolism " + met + ", archites " + arc);
                t.Check(met >= -5 && met <= 5, "Luciferian metabolism stays within vanilla's -5..+5 band (" + met + ")");

                // texts: the effect lines carry the live numbers and follow the settings
                // DescriptionFull colours the numbers (<color>); compare the plain text
                string host = LOGenes.Host.DescriptionFull.StripTags(), stable = LOGenes.Stable.DescriptionFull.StripTags(), imp = LOGenes.Impervious.DescriptionFull.StripTags(), dep = LOGenes.Dependency.DescriptionFull.StripTags();
                t.Check(host.Contains((0.35f).ToStringPercent()), "host gene text: 35 % of the luciferium buffs (registered default)");
                t.Check(stable.Contains((0.08f).ToStringPercent()), "stable text: need floor 8 %");
                string wear = ((string)"LO_GeneFxWearOff".Translate(S.EffectiveWearOffDays.ToString("0.#").Named("DAYS"))).StripTags();
                t.Check(stable.Contains(wear) && imp.Contains(wear) && dep.Contains(wear), "stable, impervious and dependency all say when the high fades: \"" + wear + "\"");
                t.Check(dep.Contains("5") && dep.Contains("30") && dep.Contains("60"), "dependency text: 5 / 30 / 60 days (deficiency, coma, death)");
                Set("hostGenePowerPercent", 0.5f); Set("wearOffDays", 6f);
                foreach (var w in Frames(3)) yield return w;
                host = LOGenes.Host.DescriptionFull.StripTags(); imp = LOGenes.Impervious.DescriptionFull.StripTags();
                t.Check(host.Contains((0.5f).ToStringPercent()) && imp.Contains(((string)"LO_GeneFxWearOff".Translate("6".Named("DAYS"))).StripTags()),
                    "change host strength to 50 % and wear-off to 6 days: the texts follow at once");
                string healLine = LOGenes.HealLine("LO_GeneFxHeals", LOHealEngine.MeanIntervalFor(LOHealSource.HostGene, S) / 60000f, S).StripTags();
                t.Check(LOGenes.Host.DescriptionFull.StripTags().Contains(healLine), "host heals on: the healing line is there (" + healLine + ")");
                Set("hostGeneHeals", false);
                foreach (var w in Frames(3)) yield return w;
                t.Check(!LOGenes.Host.DescriptionFull.StripTags().Contains(healLine), "host heals off: the healing line is gone");
                foreach (var g in genes) t.Note(g.defName + " text: " + g.DescriptionFull.StripTags().Replace("\n", " / "));
            }
            finally { Restore(); }
        }
    }

    // lo.genes.npc: by default genepacks may carry the genes (rarely) and NPCs never do; each has its own switch.
    internal sealed class GeneNpcSuite : LOGeneSuite
    {
        public override string Name => "lo.genes.npc";
        public override int MaxTicks => 6000;

        public override IEnumerable<int> Run(TestContext t)
        {
            if (!ModsConfig.BiotechActive) { t.Note("Biotech not active: nothing to generate"); yield break; }
            Save();
            try
            {
                Better();
                foreach (var w in Frames(3)) yield return w;
                LOGenes.Resolve();
                var ours = OurGenes.Select(n => DefDatabase<GeneDef>.GetNamed(n)).ToHashSet();
                // Genepacks are the way into a running colony (gene assembler): open by default, rare. NPC xenotype: closed.
                t.Check(ours.All(g => g.selectionWeight > 0f && g.canGenerateInGeneSet) && LOGenes.Luciferian.factionlessGenerationWeight == 0f,
                    "default: genepacks may carry the genes (weight " + LOGenes.Host.selectionWeight + "), the Luciferian xenotype never generates");
                int sets = 0, setHits = 0;
                for (int i = 0; i < 4000 && setHits == 0; i++)
                {
                    var gs = GeneUtility.GenerateGeneSet();
                    sets++;
                    if (gs.GenesListForReading.Any(ours.Contains)) setHits++;
                }
                t.Check(setHits > 0, "default: a genepack with one of our genes turns up (after " + sets + " genepacks)");
                var kinds = DefDatabase<PawnKindDef>.AllDefs.Where(k => k.RaceProps?.Humanlike == true && k.defaultFactionDef != null && Find.FactionManager.FirstFactionOfDef(k.defaultFactionDef) != null).ToList();
                int pawns = 0, pawnHits = 0, xenos = 0, nonBaseliner = 0;
                for (int i = 0; i < 160 && kinds.Count > 0; i++)
                {
                    var k = kinds[i % kinds.Count];
                    Pawn p = null;
                    try
                    {
                        p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(k, Find.FactionManager.FirstFactionOfDef(k.defaultFactionDef), forceGenerateNewPawn: true, canGeneratePawnRelations: false));
                    }
                    catch (Exception e) { t.Note("could not generate " + k.defName + ": " + e.Message); continue; }
                    pawns++;
                    if (p.genes != null)
                    {
                        if (p.genes.GenesListForReading.Any(g => ours.Contains(g.def))) pawnHits++;
                        if (p.genes.Xenotype == LOGenes.Luciferian) xenos++;
                        if (p.genes.Xenotype != XenotypeDefOf.Baseliner) nonBaseliner++;
                    }
                    try { p.Destroy(); } catch { }
                }
                t.Check(pawns >= 100 && pawnHits == 0 && xenos == 0, pawns + " NPCs of " + kinds.Count + " pawn kinds (" + nonBaseliner + " with another xenotype): none carries our genes or is a Luciferian");
                Set("genesInGenepacks", false);
                foreach (var w in Frames(3)) yield return w;
                t.Check(ours.All(g => g.selectionWeight == 0f && !g.canGenerateInGeneSet), "genepacks switched off: closed");
                setHits = 0;
                for (int i = 0; i < 400; i++) if (GeneUtility.GenerateGeneSet().GenesListForReading.Any(ours.Contains)) setHits++;
                t.Check(setHits == 0, "genepacks switched off: 400 genepacks without our genes");
                Set("genesInGenepacks", true);
                Set("genesOnNPCs", true);
                foreach (var w in Frames(3)) yield return w;
                t.Check(LOGenes.Luciferian.factionlessGenerationWeight > 0f && ours.All(g => g.canGenerateInGeneSet),
                    "NPC setting on: the xenotype may generate (" + LOGenes.Luciferian.factionlessGenerationWeight + ")");
                Set("genesOnNPCs", false);
                foreach (var w in Frames(3)) yield return w;
                t.Check(LOGenes.Luciferian.factionlessGenerationWeight == 0f, "NPC setting off again: closed");
                K.Current.SetSection(LOMod.SecGenes, false);
                Set("genesOnNPCs", true);
                foreach (var w in Frames(3)) yield return w;
                t.Check(ours.All(g => g.selectionWeight == 0f && !g.canGenerateInGeneSet) && LOGenes.Luciferian.factionlessGenerationWeight == 0f,
                    "genes area off: genepacks and NPCs closed even with the settings on");
            }
            finally { Restore(); }
        }
    }

    // lo.genes.ghoul: a mechanite carrier turned into a ghoul loses the mechanites like vanilla luciferium, and the genes stop.
    internal sealed class GeneGhoulSuite : LOGeneSuite
    {
        public override string Name => "lo.genes.ghoul";
        public override int MaxTicks => 3000;

        public override IEnumerable<int> Run(TestContext t)
        {
            if (!ModsConfig.BiotechActive || !ModsConfig.AnomalyActive) { t.Note("needs Biotech and Anomaly: skipped"); yield break; }
            Save();
            try
            {
                Better();
                foreach (var w in Frames(3)) yield return w;
                LOGenes.Resolve();
                var p = NewPawnWith(LOGenes.Host, LOGenes.Regen, LOGenes.Stable);
                Missing(p, Part(p, "Arm"), HediffDefOf.Cut);
                var comp = HealComp(GiveHigh(p));
                for (int i = 0; i < 5 && !p.health.hediffSet.HasHediff(LOApi.RegrowingDef); i++) Proc(p, comp);
                t.Check(p.health.hediffSet.HasHediff(LOGenes.HostHediff) && p.health.hediffSet.HasHediff(LOApi.RegrowingDef), "before: host mechanites and a regrowing arm");
                MutantUtility.SetPawnAsMutantInstantly(p, MutantDefOf.Ghoul);
                yield return 300;
                t.Check(p.IsGhoul, "the pawn is a ghoul");
                t.Check(!p.health.hediffSet.HasHediff(LOGenes.HostHediff), "ghoul: host mechanites removed");
                t.Check(!p.health.hediffSet.HasHediff(LOApi.RegrowingDef), "ghoul: the regrowing arm hediff is gone");
                t.Check(!p.genes.GetGene(LOGenes.Host).Active && !p.genes.GetGene(LOGenes.Regen).Active && !p.genes.GetGene(LOGenes.Stable).Active, "ghoul: host, regeneration and stable genes are disabled");
                LOGenes.Sync(p);
                t.Check(!p.health.hediffSet.HasHediff(LOGenes.HostHediff), "a later sync does not bring the mechanites back");
            }
            finally { Restore(); }
        }
    }

    // lo.genes.ui: the xenotype editor with the Luciferian genes selected, and each gene's tooltip as the editor shows it.
    internal sealed class GeneUiSuite : LOGeneSuite
    {
        public override string Name => "lo.genes.ui";
        public override int MaxTicks => 20000;

        public override IEnumerable<int> Run(TestContext t)
        {
            if (!ModsConfig.BiotechActive) { t.Note("Biotech not active: no editor"); yield break; }
            Save();
            Dialog_CreateXenotype dlg = null;
            try
            {
                Better();
                foreach (var w in Frames(3)) yield return w;
                LOGenes.Resolve();
                dlg = new Dialog_CreateXenotype(0, null) { forcePause = false };
                var tp = typeof(Dialog_CreateXenotype);
                var sel = (List<GeneDef>)tp.GetField("selectedGenes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dlg);
                var collapsed = (Dictionary<GeneCategoryDef, bool>)tp.GetField("collapsedCategories", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dlg);
                var cat = LOGenes.Host.displayCategory;
                foreach (var c in collapsed.Keys.ToList()) collapsed[c] = c != cat;
                sel.AddRange(LOGenes.Luciferian.genes);
                // as "Load premade" does for a xenotype with archite genes: vanilla hides archite genes unless restrictions are ignored
                var ign = typeof(GeneCreationDialogBase).GetField("ignoreRestrictions", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                ign?.SetValue(dlg, true);
                t.Check(ign != null, "the editor marks the Luciferian as a xenotype that needs archite genes (ignore restrictions), as vanilla does for premade ones");
                tp.GetField("xenotypeName", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy)?.SetValue(dlg, LOGenes.Luciferian.LabelCap.ToString());
                typeof(GeneCreationDialogBase).GetMethod("OnGenesChanged", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dlg, null);
                Find.WindowStack.Add(dlg);
                foreach (var w in Frames(8)) yield return w;
                t.Check(Find.WindowStack.IsOpen(dlg), "the xenotype editor opens with the Luciferian genes selected (only our category expanded)");
                LOShots.Shot(t, "xenotype_editor");
                foreach (var w in Frames(4)) yield return w;
                dlg.Close(false);
                foreach (var w in Frames(2)) yield return w;

                // each gene's tooltip text, drawn with the vanilla tooltip next to its icon
                foreach (var g in OurGenes.Select(n => DefDatabase<GeneDef>.GetNamed(n)).Cast<Def>().Concat(new[] { LOGenes.Luciferian }))
                {
                    string tip, label; Texture2D icon; Color col = Color.white;
                    if (g is GeneDef gd) { label = gd.LabelCap; tip = gd.LabelCap.Colorize(ColoredText.TipSectionTitleColor) + "\n\n" + gd.DescriptionFull; icon = gd.Icon; col = gd.IconColor; }
                    else { var x = (XenotypeDef)g; label = x.LabelCap; tip = x.LabelCap.Colorize(ColoredText.TipSectionTitleColor) + "\n\n" + x.description; icon = x.Icon; }
                    t.Check(icon != null && icon != BaseContent.BadTex, g.defName + ": own icon loaded");
                    t.Check(!tip.NullOrEmpty() && !tip.Contains("LO_") && !tip.Contains("{"), g.defName + ": tooltip text resolved (no raw keys)");
                    var win = new LOTipWindow(icon, col, label, tip);
                    Find.WindowStack.Add(win);
                    foreach (var w in Frames(6)) yield return w;
                    LOShots.Shot(t, "tip_" + g.defName);
                    foreach (var w in Frames(3)) yield return w;
                    win.Close(false);
                    foreach (var w in Frames(2)) yield return w;
                }
            }
            finally { if (dlg != null && Find.WindowStack.IsOpen(dlg)) dlg.Close(false); Restore(); }
        }
    }

    // lo.genes.life (15 in-game days, explicit): six colonists on the map, played the way a player meets the genes.
    //   L1 Luciferian with pills and a drug policy that allows luciferium for addiction: doses itself, never deficient, high never gone.
    //   L2 Luciferian without supply: one pill on day 0; deficiency after about 5 days, the high fades with the automatic wear-off,
    //      host mechanites stay, stable mechanites stop the dependency short of the coma.
    //   I1 impervious: one pill, no addiction, the high fades (no "one pill = buffs forever").
    //   I2 impervious + host: the same; native mechanites do not anchor the drug's high.
    //   S1 stable mechanites, addicted by one pill, no supply: never withdrawal, alive, the high fades.
    //   C1 control, addicted by one pill, no supply: withdrawal comes (berserk switched off for the run).
    internal sealed class GeneLifeSuite : LOGeneSuite
    {
        public override string Name => "lo.genes.life";
        public override int MaxTicks => 15 * 60000 + 40000;
        public override bool ExplicitOnly => true;

        private DrugPolicy allow, forbid;
        private readonly List<Pawn> spawned = new List<Pawn>();

        private Pawn Spawn(TestContext t, string name, DrugPolicy pol, params GeneDef[] genes)
        {
            var p = NewPawnWith(genes);
            p.Name = new NameSingle(name);
            GenSpawn.Spawn(p, t.FreeCellNearCenter(), t.Map);
            p.drugs.CurrentPolicy = pol;
            spawned.Add(p);
            return p;
        }

        public override IEnumerable<int> Run(TestContext t)
        {
            if (!ModsConfig.BiotechActive) { t.Note("Biotech not active: skipped"); yield break; }
            Save();
            try
            {
                Better();
                Set("withdrawalBerserkMtbDays", 0f);   // the control pawn would otherwise attack the others
                NameColony(t.Map);
                foreach (var w in Frames(3)) yield return w;
                LOGenes.Resolve();
                float wearDays = S.EffectiveWearOffDays;
                t.Note("Better preset: a dose lasts " + S.DaysPerDose.ToString("0.0") + " days, automatic wear-off " + wearDays.ToString("0.0") + " days, stable need floor " + S.stableNeedFloorPercent + " %");
                var db = Current.Game.drugPolicyDatabase;
                allow = db.MakeNewDrugPolicy(); allow.label = "LO test allow";
                forbid = db.MakeNewDrugPolicy(); forbid.label = "LO test forbid";
                foreach (var pol in new[] { allow, forbid })
                    for (int i = 0; i < pol.Count; i++) { pol[i].allowedForAddiction = false; pol[i].allowedForJoy = false; pol[i].allowScheduled = false; pol[i].takeToInventory = 0; }
                allow[LODefApplier.LuciDrug].allowedForAddiction = true;

                var L1 = Spawn(t, "LO L1", allow); L1.genes.SetXenotype(LOGenes.Luciferian);
                var L2 = Spawn(t, "LO L2", forbid); L2.genes.SetXenotype(LOGenes.Luciferian);
                var I1 = Spawn(t, "LO I1", forbid, LOGenes.Impervious);
                var I2 = Spawn(t, "LO I2", forbid, LOGenes.Impervious, LOGenes.Host);
                var S1 = Spawn(t, "LO S1", forbid, LOGenes.Stable);
                var C1 = Spawn(t, "LO C1", forbid);
                var pill = ThingMaker.MakeThing(LODefApplier.LuciDrug); pill.stackCount = 4;
                L1.inventory.innerContainer.TryAdd(pill);
                yield return 300;
                t.Check(L1.genes.Xenotype == LOGenes.Luciferian && L1.genes.HasActiveGene(LOGenes.Regen), "L1 is a Luciferian (" + string.Join(", ", L1.genes.GenesListForReading.Select(g => g.def.defName)) + ")");
                var hostH = L1.health.hediffSet.GetFirstHediffOfDef(LOGenes.HostHediff);
                t.Check(hostH != null && Near(hostH.Severity, LOGenes.RegenSeverity), "L1 carries native mechanites at regeneration strength");
                t.Check(Dependency(L1) != null && !Addicted(L1), "L1 has the genetic dependency, no addiction");
                foreach (var p in new[] { L1, L2, I1, I2, S1, C1 }) TakePill(p);
                yield return 60;
                t.Check(new[] { L1, L2, I1, I2, S1, C1 }.All(p => High(p) != null), "day 0: all six took one pill and are on luciferium");
                t.Check(!Addicted(L1) && !Addicted(L2) && !Addicted(I1) && !Addicted(I2) && Addicted(S1) && Addicted(C1), "addicted: only S1 and C1 (the dependency and impervious genes prevent it)");

                int start = Find.TickManager.TicksGame;
                float l1MaxDep = 0f; bool l1HighGap = false; int l1Pills0 = L1.inventory.innerContainer.TotalStackCountOfDef(LODefApplier.LuciDrug);
                float i1Gone = -1, i2Gone = -1, s1Gone = -1, l2Gone = -1, l2Deficient = -1, c1Withdrawal = -1;
                bool s1EverWithdrawal = false; float s1MinNeed = 1f; bool comaForced = false, l2EverComa = false; int mentalFixes = 0;
                var coma = Dependency(L2)?.def.stages[3].minSeverity ?? 6f;
                for (int q = 1; q <= 60; q++)   // every quarter day for 15 days
                {
                    yield return 15000;
                    float day = (Find.TickManager.TicksGame - start) / 60000f;
                    foreach (var p in spawned.Concat(t.Map.mapPawns.FreeColonistsSpawned).Distinct().ToList())
                    {
                        if (p.Dead || !p.Spawned) continue;
                        if (p.needs?.food != null) p.needs.food.CurLevel = p.needs.food.MaxLevel;   // the quicktest map has no kitchen
                        if (p.InMentalState) { p.MentalState.RecoverFromState(); mentalFixes++; }
                    }
                    var d1 = Dependency(L1);
                    if (d1 != null) l1MaxDep = Mathf.Max(l1MaxDep, d1.Severity);
                    if (High(L1) == null) l1HighGap = true;
                    if (i1Gone < 0 && High(I1) == null) i1Gone = day;
                    if (i2Gone < 0 && High(I2) == null) i2Gone = day;
                    if (s1Gone < 0 && High(S1) == null) s1Gone = day;
                    if (l2Gone < 0 && High(L2) == null) l2Gone = day;
                    var d2 = Dependency(L2);
                    if (l2Deficient < 0 && d2 != null && d2.Severity >= 1f) l2Deficient = day;
                    if (d2 != null && d2.Severity >= coma) l2EverComa = true;
                    var add = S1.health.hediffSet.GetFirstHediffOfDef(LODefApplier.LuciAddiction) as Hediff_Addiction;
                    if (add != null && add.CurStageIndex == 1) s1EverWithdrawal = true;
                    if (S1.needs.TryGetNeed(LODefApplier.LuciNeed) is Need_Chemical n1) s1MinNeed = Mathf.Min(s1MinNeed, n1.CurLevel);
                    var cadd = C1.Dead ? null : C1.health.hediffSet.GetFirstHediffOfDef(LODefApplier.LuciAddiction) as Hediff_Addiction;
                    if (c1Withdrawal < 0 && cadd != null && cadd.CurStageIndex == 1) c1Withdrawal = day;
                    if (q == 48 && d2 != null) { d2.Severity = coma - 0.01f; comaForced = true; t.Note("day 12: L2's dependency pushed to " + d2.Severity.ToString("0.00") + " (coma at " + coma + ")"); }
                    if (q % 8 == 0) t.Note("day " + day.ToString("0.0") + ": L1 dependency " + (d1?.Severity ?? -1).ToString("0.00") + ", pills left " + L1.inventory.innerContainer.TotalStackCountOfDef(LODefApplier.LuciDrug) +
                                         ", L2 dependency " + (d2?.Severity ?? -1).ToString("0.00") + ", S1 need " + s1MinNeed.ToString("0.000") + ", C1 " + (C1.Dead ? "dead" : "stage " + (cadd?.CurStageIndex ?? -1)));
                }
                int used = l1Pills0 - L1.inventory.innerContainer.TotalStackCountOfDef(LODefApplier.LuciDrug);
                t.Note("L1 dosed itself " + used + " time(s); mental states ended by the suite: " + mentalFixes);
                t.Check(used >= 2, "L1 (supplied, policy allows luciferium for addiction) took pills on its own: " + used + " in 15 days");
                t.Check(l1MaxDep < 1f, "L1 never reached deficiency while supplied (max dependency severity " + l1MaxDep.ToString("0.00") + " < 1)");
                t.Check(!l1HighGap, "L1's high never lapsed while it kept dosing");
                t.Check(L1.health.hediffSet.HasHediff(LOGenes.HostHediff), "L1 still carries native mechanites");
                float lo = wearDays - 0.3f, hi = wearDays + 0.3f;
                t.Check(i1Gone >= lo && i1Gone <= hi, "I1 (impervious): the high faded after " + i1Gone.ToString("0.00") + " days (wear-off " + wearDays.ToString("0.0") + ")");
                t.Check(i2Gone >= lo && i2Gone <= hi && I2.health.hediffSet.HasHediff(LOGenes.HostHediff), "I2 (impervious + host): the high faded after " + i2Gone.ToString("0.00") + " days, the native host mechanites stay");
                t.Check(s1Gone >= lo && s1Gone <= hi, "S1 (stable, addicted): the high faded after " + s1Gone.ToString("0.00") + " days without a new dose");
                t.Check(!s1EverWithdrawal && !S1.Dead && s1MinNeed >= S.stableNeedFloorPercent / 100f - 0.005f, "S1: never in withdrawal, alive, need never below the floor (min " + s1MinNeed.ToString("0.000") + ")");
                t.Check(c1Withdrawal > 0f, "C1 (control, no stable gene): withdrawal from day " + c1Withdrawal.ToString("0.0") + (C1.Dead ? " (died, as vanilla luciferium kills)" : ""));
                t.Check(l2Gone >= lo && l2Gone <= hi && L2.health.hediffSet.HasHediff(LOGenes.HostHediff), "L2 (Luciferian, no supply): the high faded after " + l2Gone.ToString("0.00") + " days; native mechanites stay");
                t.Check(l2Deficient >= 4.5f && l2Deficient <= 5.8f, "L2: deficiency from day " + l2Deficient.ToString("0.00") + " (vanilla: after 5 days)");
                t.Check(comaForced && !l2EverComa && !L2.Dead && (Dependency(L2)?.Severity ?? 0f) < coma, "L2: dependency pushed to the edge of the coma stays short of it (stable mechanites), alive");
                foreach (var p in new[] { L1, L2, I1, I2, S1 }) t.Check(!p.Dead, p.Name.ToStringShort + " alive after 15 days");
            }
            finally
            {
                foreach (var p in spawned)
                {
                    try { if (p.Dead) { p.Corpse?.Destroy(); } else if (!p.Destroyed) p.Destroy(); } catch { }
                }
                spawned.Clear();
                var db = Current.Game.drugPolicyDatabase;
                if (allow != null) db.TryDelete(allow);
                if (forbid != null) db.TryDelete(forbid);
                Restore();
            }
        }
    }

    // lo.play5 (5 in-game days, explicit): one colonist of the start map becomes a real luciferium user (one pill, three more in the
    // pocket, a drug policy that allows luciferium for addiction) and the colony just plays on. Red errors are counted by the runner.
    internal sealed class Play5Suite : LOGeneSuite
    {
        public override string Name => "lo.play5";
        public override int MaxTicks => 5 * 60000 + 20000;
        public override bool ExplicitOnly => true;

        public override IEnumerable<int> Run(TestContext t)
        {
            NameColony(t.Map);
            var c = t.Map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p => p.ageTracker.AgeBiologicalYears >= 18);
            t.Check(c != null, "a colonist of the start map: " + c?.Name.ToStringShort);
            if (c == null) yield break;
            var pol = Current.Game.drugPolicyDatabase.MakeNewDrugPolicy(); pol.label = "LO play";
            var old = c.drugs.CurrentPolicy;
            for (int i = 0; i < pol.Count && i < old.Count; i++) pol[i].CopyFrom(old[i]);
            pol[LODefApplier.LuciDrug].allowedForAddiction = true;
            c.drugs.CurrentPolicy = pol;
            TakePill(c);
            var stack = ThingMaker.MakeThing(LODefApplier.LuciDrug); stack.stackCount = 3;
            c.inventory.innerContainer.TryAdd(stack);
            Scar(c, Part(c, "Torso"), 3f);
            t.Check(High(c) != null && Addicted(c), "day 0: on luciferium and addicted, an old scar to heal");
            long heals = 0, procs0 = LODiagnostics.ProcCount; bool withdrawal = false;
            for (int q = 1; q <= 20; q++)
            {
                yield return 15000;
                if (c.Dead) break;
                if (c.needs?.food != null && c.needs.food.CurLevelPercentage < 0.3f) c.needs.food.CurLevel = c.needs.food.MaxLevel;
                if (c.needs.TryGetNeed(LODefApplier.LuciNeed) is Need_Chemical n && n.CurCategory == DrugDesireCategory.Withdrawal) withdrawal = true;
            }
            heals = LODiagnostics.ProcCount - procs0;
            t.Check(!c.Dead && High(c) != null, "after 5 days: alive and still on luciferium");
            t.Check(!withdrawal, "never in withdrawal");
            t.Check(heals > 0, "the heal engine ran " + heals + " heal events on the map");
            t.Note("scar left: " + c.health.hediffSet.hediffs.OfType<Hediff_Injury>().Count(h => h.IsPermanent()));
        }
    }

    // ------------------------------------------------------------------------------------------------ Ideology

    internal abstract class LOPreceptSuite : LOGeneSuite
    {
        protected static PreceptDef P(string n) => DefDatabase<PreceptDef>.GetNamed(n);
        protected static PreceptDef Abhorrent => P("LO_Luciferium_Abhorrent");
        protected static PreceptDef Tolerated => P("LO_Luciferium_Tolerated");
        protected static PreceptDef Communion => P("LO_Luciferium_Communion");
        protected readonly List<Ideo> madeIdeos = new List<Ideo>();

        // A fresh ideoligion of the player faction's kind with the given memes, without any precept of our issue or of drug use,
        // registered with the ideo manager (removed again in CleanIdeos).
        protected Ideo MakeIdeo(params string[] memes)
        {
            var parms = new IdeoGenerationParms(Faction.OfPlayer.def, forcedMemes: memes.Select(m => DefDatabase<MemeDef>.GetNamed(m)).ToList());
            var ideo = IdeoGenerator.GenerateIdeo(parms);
            var drugIssue = DefDatabase<IssueDef>.GetNamedSilentFail("DrugUse");
            foreach (var pr in ideo.PreceptsListForReading.Where(x => x.def.issue == Abhorrent.issue || x.def.issue == drugIssue).ToList()) ideo.RemovePrecept(pr, replacing: true);
            Find.IdeoManager.Add(ideo);
            madeIdeos.Add(ideo);
            return ideo;
        }

        protected static void Adopt(Ideo ideo, PreceptDef def)
        {
            foreach (var pr in ideo.PreceptsListForReading.Where(x => x.def.issue == def.issue).ToList()) ideo.RemovePrecept(pr, replacing: true);
            ideo.AddPrecept(PreceptMaker.MakePrecept(def), init: true);
        }

        protected void CleanIdeos()
        {
            // the player faction lists every ideoligion its pawns ever held: recalculate first (test pawns are gone by now),
            // and only remove an ideoligion no faction holds (else vanilla logs "faction contains ideo which was removed")
            try { Faction.OfPlayer.ideos.RecalculateIdeosBasedOnPlayerPawns(); } catch { }
            foreach (var i in madeIdeos)
            {
                if (Find.FactionManager.AllFactions.Any(f => f.ideos != null && f.ideos.Has(i))) continue;
                try { Find.IdeoManager.Remove(i); } catch { }
            }
            madeIdeos.Clear();
        }

        protected static List<Thought> Mood(Pawn p)
        {
            p.needs.mood.thoughts.situational.Notify_SituationalThoughtsDirty();
            var l = new List<Thought>();
            p.needs.mood.thoughts.GetAllMoodThoughts(l);
            return l;
        }

        protected static float MoodOf(Pawn p, string thought) => Mood(p).Where(x => x.def.defName == thought).Sum(x => x.MoodOffset());

        protected static float OpinionFrom(Pawn p, Pawn other, string thought)
        {
            p.needs.mood.thoughts.situational.Notify_SituationalThoughtsDirty();
            var l = new List<ISocialThought>();
            p.needs.mood.thoughts.GetSocialThoughts(other, l);
            return l.Where(x => ((Thought)x).def.defName == thought).Sum(x => x.OpinionOffset());
        }
    }

    // lo.precepts.editor: the ideoligion editor offers the stances with the right memes and exclusions; generated ideoligions do not
    // carry them by default; the tooltips list the exact numbers.
    internal sealed class PreceptEditorSuite : LOPreceptSuite
    {
        public override string Name => "lo.precepts.editor";
        public override int MaxTicks => 6000;

        public override IEnumerable<int> Run(TestContext t)
        {
            if (!ModsConfig.IdeologyActive)
            {
                t.Check(DefDatabase<PreceptDef>.GetNamedSilentFail("LO_Luciferium_Communion") == null && DefDatabase<IssueDef>.GetNamedSilentFail("LO_Luciferium") == null,
                    "without Ideology: no issue, no precept of ours");
                t.Check(DefDatabase<HistoryEventDef>.GetNamedSilentFail("LO_IngestedLuciferium") != null, "the history event (core def) loads, unused");
                yield break;
            }
            Save();
            try
            {
                Better();
                foreach (var w in Frames(3)) yield return w;
                var issue = Abhorrent.issue;
                t.Check(issue.defName == "LO_Luciferium" && issue.Icon != null && issue.Icon != BaseContent.BadTex, "issue \"" + issue.LabelCap + "\" with its own icon");
                t.Check(Abhorrent.associatedMemes.Any(m => m.defName == "FleshPurity") && Communion.associatedMemes.Any(m => m.defName == "Transhumanist"),
                    "associated memes: abhorrent ← flesh purity, communion ← transhumanist");
                var trans = MakeIdeo("Transhumanist");
                var flesh = MakeIdeo("FleshPurity");
                var plain = MakeIdeo();
                AcceptanceReport r;
                r = trans.CanAddPreceptAllFactions(Abhorrent);
                t.Check(!r.Accepted && !r.Reason.NullOrEmpty(), "transhumanist ideoligion: abhorrent refused (\"" + r.Reason + "\")");
                t.Check(trans.CanAddPreceptAllFactions(Communion).Accepted && trans.CanAddPreceptAllFactions(Tolerated).Accepted, "transhumanist: communion and tolerated offered");
                r = flesh.CanAddPreceptAllFactions(Communion);
                t.Check(!r.Accepted && !r.Reason.NullOrEmpty(), "flesh purity ideoligion: communion refused (\"" + r.Reason + "\")");
                t.Check(flesh.CanAddPreceptAllFactions(Abhorrent).Accepted, "flesh purity: abhorrent offered");
                t.Check(plain.CanAddPreceptAllFactions(Abhorrent).Accepted && plain.CanAddPreceptAllFactions(Communion).Accepted && plain.CanAddPreceptAllFactions(Tolerated).Accepted,
                    "an ideoligion with neither meme (" + string.Join(", ", plain.memes.Select(m => m.defName)) + "): all three offered");
                var prohibited = DefDatabase<PreceptDef>.GetNamedSilentFail("DrugUse_Prohibited");
                if (prohibited != null)
                {
                    plain.AddPrecept(PreceptMaker.MakePrecept(prohibited), init: true);
                    t.Check(!plain.CanAddPreceptAllFactions(Communion).Accepted, "with \"drug use: prohibited\": communion is not offered");
                    t.Check(plain.CanAddPreceptAllFactions(Abhorrent).Accepted, "with \"drug use: prohibited\": abhorrent is (both may stand together)");
                    foreach (var pr in plain.PreceptsListForReading.Where(x => x.def == prohibited).ToList()) plain.RemovePrecept(pr, replacing: true);
                    Adopt(plain, Communion);
                    t.Check(!plain.CanAddPreceptAllFactions(prohibited).Accepted, "with communion: \"drug use: prohibited\" is not offered");
                }
                // generated ideoligions: none of ours by default, the setting opens them
                t.Check(new[] { Abhorrent, Tolerated, Communion }.All(d => d.defaultSelectionWeight == 0f && d.selectionWeight == 0f), "default: selection weights 0 (NPC and random ideoligions never carry them)");
                int gen = 0, hits = 0;
                for (int i = 0; i < 40; i++)
                {
                    var ig = IdeoGenerator.GenerateIdeo(new IdeoGenerationParms(Find.FactionManager.AllFactions.Where(f => f.def.humanlikeFaction && !f.IsPlayer).RandomElement().def));
                    gen++;
                    if (ig.PreceptsListForReading.Any(p => p.def.issue == issue)) hits++;
                }
                t.Check(hits == 0, gen + " generated ideoligions: none carries a luciferium stance");
                Set("preceptsOnNPCs", true);
                foreach (var w in Frames(3)) yield return w;
                t.Check(Communion.defaultSelectionWeight > 0f && Tolerated.defaultSelectionWeight > 0f, "setting on: they can be generated (tolerated " + Tolerated.defaultSelectionWeight + ", communion " + Communion.defaultSelectionWeight + ")");
                hits = 0;
                for (int i = 0; i < 40 && hits == 0; i++)
                {
                    var ig = IdeoGenerator.GenerateIdeo(new IdeoGenerationParms(Find.FactionManager.AllFactions.Where(f => f.def.humanlikeFaction && !f.IsPlayer).RandomElement().def));
                    if (ig.PreceptsListForReading.Any(p => p.def.issue == issue)) hits++;
                }
                t.Check(hits > 0, "setting on: generated ideoligions do take a stance");
                Set("preceptsOnNPCs", false);
                foreach (var w in Frames(3)) yield return w;

                // tooltips (Precept.GetTip: what the editor shows on hover): exact numbers from the defs, scaled by the strength settings
                var tipIdeo = MakeIdeo();
                Adopt(tipIdeo, Abhorrent);
                var tipA = tipIdeo.GetPrecept(Abhorrent).GetTip();
                Adopt(tipIdeo, Communion);
                var tipC = tipIdeo.GetPrecept(Communion).GetTip();
                t.Note("abhorrent tooltip: " + tipA.StripTags().Replace("\n", " / "));
                t.Note("communion tooltip: " + tipC.StripTags().Replace("\n", " / "));
                t.Check(tipA.Contains("-10") && tipA.Contains("-6") && tipA.Contains("-8") && tipC.Contains("+6") && tipC.Contains("+4") && tipC.Contains("-3"),
                    "tooltips list every effect with its number (abhorrent -10 / -6 / -8 / -10, communion +6 / +4 / -3 / +6)");
                Set("ideoMoodPercent", 2f);
                foreach (var w in Frames(3)) yield return w;
                Adopt(tipIdeo, Abhorrent);
                t.Check(tipIdeo.GetPrecept(Abhorrent).GetTip().Contains("-20"), "mood strength 200 %: the tooltip says -20");
            }
            finally { CleanIdeos(); Restore(); }
        }
    }

    // lo.precepts.thoughts: believers taking, seeing and lacking luciferium, per stance, with the numbers of the defs.
    internal sealed class PreceptThoughtsSuite : LOPreceptSuite
    {
        public override string Name => "lo.precepts.thoughts";
        public override int MaxTicks => 12000;
        private readonly List<Pawn> spawned = new List<Pawn>();

        private Pawn SpawnBeliever(TestContext t, Ideo ideo)
        {
            var p = NewPawn();
            p.ideo.SetIdeo(ideo);
            GenSpawn.Spawn(p, t.FreeCellNearCenter(), t.Map);
            spawned.Add(p);
            return p;
        }

        public override IEnumerable<int> Run(TestContext t)
        {
            if (!ModsConfig.IdeologyActive) { t.Note("Ideology not active: skipped"); yield break; }
            Save();
            try
            {
                Better();
                foreach (var w in Frames(3)) yield return w;

                // ---- abhorrent
                var ideo = MakeIdeo();
                Adopt(ideo, Abhorrent);
                var a = SpawnBeliever(t, ideo); var b = SpawnBeliever(t, ideo);
                yield return 10;
                t.Check(MoodOf(a, "LO_Ideo_OnLuciferium_Abhorrent") == 0f, "abhorrent, before: no thought");
                TakePill(a);
                yield return 120;
                var took = a.needs.mood.thoughts.memories.Memories.FirstOrDefault(m => m.def.defName == "LO_Ideo_TookLuciferium_Abhorrent");
                t.Check(took != null && Near(took.MoodOffset(), -10f) && Near(took.DurationTicks, 6 * 60000), "abhorrent: the taker gets \"took luciferium\" -10 for 6 days (" + took?.MoodOffset() + ")");
                t.Check(Near(MoodOf(a, "LO_Ideo_OnLuciferium_Abhorrent"), -6f), "abhorrent: \"mechanites in my blood\" -6 while on it");
                var seen = b.needs.mood.thoughts.memories.Memories.OfType<Thought_MemorySocial>().FirstOrDefault(m => m.def.defName == "LO_Ideo_TookLuciferium_Know_Abhorrent" && m.otherPawn == a);
                t.Check(seen != null && Near(seen.OpinionOffset(), -8f) && Near(seen.DurationTicks, 10 * 60000), "abhorrent: a believer who saw it thinks -8 of the taker for 10 days");
                t.Check(Near(OpinionFrom(b, a, "LO_Ideo_OnLuciferium_Abhorrent_Social"), -10f), "abhorrent: -10 opinion of a luciferium user");
                t.Check(MoodOf(b, "LO_Ideo_OnLuciferium_Abhorrent") == 0f && OpinionFrom(a, b, "LO_Ideo_OnLuciferium_Abhorrent_Social") == 0f, "abhorrent: nothing for or about the one who did not take it");
                // (total opinion is not compared: base opinion between two random pawns varies with traits and looks)
                Set("ideoMoodPercent", 2f); Set("ideoOpinionPercent", 0.5f);
                foreach (var w in Frames(3)) yield return w;
                t.Check(Near(MoodOf(a, "LO_Ideo_OnLuciferium_Abhorrent"), -12f) && Near(OpinionFrom(b, a, "LO_Ideo_OnLuciferium_Abhorrent_Social"), -5f), "mood 200 % / opinion 50 %: -12 and -5, live");
                Set("ideoMoodPercent", 1f); Set("ideoOpinionPercent", 1f);
                foreach (var w in Frames(3)) yield return w;

                // ---- tolerated
                var tol = MakeIdeo();
                Adopt(tol, Tolerated);
                var c = SpawnBeliever(t, tol); var d = SpawnBeliever(t, tol);
                TakePill(c);
                yield return 120;
                t.Check(!Mood(c).Any(x => x.def.defName.StartsWith(LOIdeology.ThoughtPrefix)) && !d.needs.mood.thoughts.memories.Memories.Any(x => x.def.defName.StartsWith(LOIdeology.ThoughtPrefix)),
                    "tolerated: no thought for the taker nor the witness");

                // ---- communion (taker, believer without mechanites, host-gene carrier)
                var com = MakeIdeo();
                Adopt(com, Communion);
                var e = SpawnBeliever(t, com); var f = SpawnBeliever(t, com);
                yield return 10;
                t.Check(Near(MoodOf(f, "LO_Ideo_NotOnLuciferium_Communion"), -3f), "communion: an adult believer without mechanites -3 (\"outside the communion\")");
                TakePill(e);
                yield return 120;
                var renewed = e.needs.mood.thoughts.memories.Memories.FirstOrDefault(m => m.def.defName == "LO_Ideo_TookLuciferium_Communion");
                t.Check(renewed != null && Near(renewed.MoodOffset(), 6f) && Near(renewed.DurationTicks, 3 * 60000), "communion: \"renewed the communion\" +6 for 3 days");
                t.Check(Near(MoodOf(e, "LO_Ideo_OnLuciferium_Communion"), 4f) && MoodOf(e, "LO_Ideo_NotOnLuciferium_Communion") == 0f, "communion: \"in communion\" +4 while on it, the -3 is gone");
                t.Check(Near(OpinionFrom(f, e, "LO_Ideo_OnLuciferium_Communion_Social"), 6f) && OpinionFrom(e, f, "LO_Ideo_OnLuciferium_Communion_Social") == 0f, "communion: +6 opinion of a fellow communicant, none of the outsider");
                t.Check(!f.needs.mood.thoughts.memories.Memories.Any(m => m.def.defName.StartsWith(LOIdeology.ThoughtPrefix)), "communion: watching a dose gives no memory (no witness thought in this stance)");
                if (ModsConfig.BiotechActive)
                {
                    LOGenes.Resolve();
                    f.genes.AddGene(LOGenes.Host, xenogene: true);
                    yield return 300;
                    t.Check(Near(MoodOf(f, "LO_Ideo_OnLuciferium_Communion"), 4f) && MoodOf(f, "LO_Ideo_NotOnLuciferium_Communion") == 0f, "communion: a mechanite-host carrier counts as in communion without pills");
                }
                Set("ideoCommunionNonUserPenalty", false);
                foreach (var w in Frames(3)) yield return w;
                var g = SpawnBeliever(t, com);
                yield return 10;
                t.Check(MoodOf(g, "LO_Ideo_NotOnLuciferium_Communion") == 0f, "penalty setting off: no -3 for the outsider");
                Set("ideoCommunionNonUserPenalty", true);
                foreach (var w in Frames(3)) yield return w;

                // ---- area off: no new memories; adopted precepts keep their situational thoughts unless "off stops all"
                K.Current.SetSection(LOMod.SecIdeology, false);
                foreach (var w in Frames(3)) yield return w;
                TakePill(g);
                yield return 120;
                t.Check(!g.needs.mood.thoughts.memories.Memories.Any(m => m.def.defName == "LO_Ideo_TookLuciferium_Communion"), "precepts area off: a new dose records no memory");
                t.Check(Near(MoodOf(e, "LO_Ideo_OnLuciferium_Communion"), 4f), "precepts area off: the adopted stance keeps its situational thought (G13a)");
                Set("offStopsAll", true);
                foreach (var w in Frames(3)) yield return w;
                t.Check(MoodOf(e, "LO_Ideo_OnLuciferium_Communion") == 0f, "\"switched-off areas also stop working\": the thought is gone");
            }
            finally
            {
                foreach (var p in spawned) { try { if (!p.Destroyed) p.Destroy(); } catch { } }
                spawned.Clear();
                CleanIdeos();
                Restore();
            }
        }
    }

    // lo.precepts.ui: the ideoligion as the Ideoligion tab draws it with each stance, and each stance's real tooltip.
    internal sealed class PreceptUiSuite : LOPreceptSuite
    {
        public override string Name => "lo.precepts.ui";
        public override int MaxTicks => 20000;

        public override IEnumerable<int> Run(TestContext t)
        {
            if (!ModsConfig.IdeologyActive) { t.Note("Ideology not active: no editor"); yield break; }
            Save();
            LOIdeoWindow win = null;
            try
            {
                Better();
                foreach (var w in Frames(3)) yield return w;
                var ideo = MakeIdeo("Transhumanist");
                Adopt(ideo, Communion);
                win = new LOIdeoWindow(ideo);
                Find.WindowStack.Add(win);
                foreach (var y in new[] { 0f, 350f, 700f })
                {
                    win.ScrollY = y;
                    foreach (var w in Frames(6)) yield return w;
                    LOShots.Shot(t, "ideo_communion_scroll" + (int)y);
                    foreach (var w in Frames(3)) yield return w;
                }
                t.Check(Find.WindowStack.IsOpen(win), "the ideoligion details draw with the communion precept without an exception");
                win.Close(false); win = null;
                foreach (var w in Frames(2)) yield return w;
                foreach (var def in new[] { Abhorrent, Tolerated, Communion })
                {
                    Adopt(ideo, def);
                    var pr = ideo.GetPrecept(def);
                    string tip = pr.TipLabel.Colorize(ColoredText.TipSectionTitleColor) + "\n\n" + pr.GetTip();
                    t.Check(!tip.Contains("LO_") && !tip.Contains("{"), def.defName + ": tooltip resolved");
                    var tw = new LOTipWindow(def.issue.Icon, Color.white, def.issue.LabelCap + ": " + def.LabelCap, tip);
                    Find.WindowStack.Add(tw);
                    foreach (var w in Frames(6)) yield return w;
                    LOShots.Shot(t, "tip_" + def.defName);
                    foreach (var w in Frames(3)) yield return w;
                    tw.Close(false);
                    foreach (var w in Frames(2)) yield return w;
                }
            }
            finally { if (win != null) win.Close(false); CleanIdeos(); Restore(); }
        }
    }
    // lo.saveprep (explicit, phase 1 of a save round trip / removal test): leaves the colony with everything this mod writes into a
    // save: a Luciferian colonist, an impervious colonist with a running wear-off clock, a regrowing arm, the communion precept on the
    // player's ideoligion. Nothing is restored; the suite saves the game itself ("lo_content").
    internal sealed class SavePrepSuite : LOPreceptSuite
    {
        public override string Name => "lo.saveprep";
        public override int MaxTicks => 60000;
        public override bool ExplicitOnly => true;

        public override IEnumerable<int> Run(TestContext t)
        {
            NameColony(t.Map);
            // three new adult colonists (the start map may have fewer adults); settings stay as the game started
            var cols = new List<Pawn>();
            for (int i = 0; i < 3; i++)
            {
                var np = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true, canGeneratePawnRelations: false,
                    fixedBiologicalAge: 35f, fixedChronologicalAge: 35f));
                np.health.RemoveAllHediffs();
                GenSpawn.Spawn(np, t.FreeCellNearCenter(), t.Map);
                cols.Add(np);
            }
            Pawn a = cols[0], b = cols[1], c = cols[2];
            FeedColony(t);
            if (ModsConfig.BiotechActive)
            {
                LOGenes.Resolve();
                a.genes.SetXenotype(LOGenes.Luciferian);
                b.genes.AddGene(LOGenes.Impervious, xenogene: true);
                TakePill(b);
                t.Note("Luciferian: " + a.Name.ToStringShort + ", impervious: " + b.Name.ToStringShort);
            }
            TakePill(c);
            var arm = Part(c, "Arm");
            Missing(c, arm, HediffDefOf.Cut);
            var comp = HealComp(High(c));
            for (int i = 0; i < 5 && !c.health.hediffSet.HasHediff(LOApi.RegrowingDef); i++) Proc(c, comp);
            t.Check(c.health.hediffSet.HasHediff(LOApi.RegrowingDef), c.Name.ToStringShort + ": an arm is regrowing");
            if (ModsConfig.IdeologyActive)
            {
                var ideo = Faction.OfPlayer.ideos.PrimaryIdeo;
                Adopt(ideo, Communion);
                t.Check(ideo.HasPrecept(Communion), "the player's ideoligion takes the communion stance");
            }
            yield return 30000;   // half a day: clocks run, the arm grows a little
            var grow = c.health.hediffSet.GetFirstHediffOfDef(LOApi.RegrowingDef);
            t.Note("before save: regrowing " + (grow?.Severity ?? -1).ToString("0.000") + ", impervious clock " +
                   (ModsConfig.BiotechActive ? High(b)?.TryGetComp<HediffComp_LOWearOff>()?.ticksSinceDose.ToString() : "-"));
            // kit.saveload (alphabetically first) already saved a plain colony; this save is newer, so the second phase and
            // "jbmod removal <label>" load this one
            GameDataSaveLoader.SaveGame("lo_content");
            yield return 60;
            t.Check(true, "saved as lo_content");
        }
    }

    // lo.savecheck (explicit, phase 2): after loading the lo.saveprep save with the mod, everything is still there and still works.
    internal sealed class SaveCheckSuite : LOPreceptSuite
    {
        public override string Name => "lo.savecheck";
        public override int MaxTicks => 20000;
        public override bool ExplicitOnly => true;
        public override bool KeepsLoadedGame => true;

        public override IEnumerable<int> Run(TestContext t)
        {
            yield return 1;
            var pawns = t.Map.mapPawns.FreeColonistsSpawned.ToList();
            var c = pawns.FirstOrDefault(p => p.health.hediffSet.HasHediff(LOApi.RegrowingDef));
            t.Check(c != null && High(c) != null, "the regrowing arm and its luciferium high came back with the save");
            float sev0 = c?.health.hediffSet.GetFirstHediffOfDef(LOApi.RegrowingDef)?.Severity ?? -1f;
            if (ModsConfig.BiotechActive)
            {
                LOGenes.Resolve();
                var a = pawns.FirstOrDefault(p => p.genes?.Xenotype == LOGenes.Luciferian);
                t.Check(a != null && a.genes.HasActiveGene(LOGenes.Regen) && a.genes.HasActiveGene(LOGenes.Stable) && Dependency(a) != null, "the Luciferian kept xenotype, genes and dependency");
                var h = a?.health.hediffSet.GetFirstHediffOfDef(LOGenes.HostHediff);
                t.Check(h != null && Near(h.Severity, LOGenes.RegenSeverity), "its native mechanites at regeneration strength");
                var b = pawns.FirstOrDefault(p => p.genes != null && p.genes.HasActiveGene(LOGenes.Impervious));
                var wo = b == null ? null : High(b)?.TryGetComp<HediffComp_LOWearOff>();
                t.Check(wo != null && wo.ticksSinceDose >= 29000, "the impervious colonist's wear-off clock kept running (" + wo?.ticksSinceDose + " ticks since the dose)");
            }
            if (ModsConfig.IdeologyActive)
                t.Check(Faction.OfPlayer.ideos.PrimaryIdeo.HasPrecept(Communion), "the communion stance is still adopted");
            if (c?.needs?.food != null) c.needs.food.CurLevel = c.needs.food.MaxLevel;   // a loaded game is not neutralised (KeepsLoadedGame)
            yield return 15000;
            var rg = c?.health.hediffSet.GetFirstHediffOfDef(LOApi.RegrowingDef) as Hediff_LORegrowing;
            float sev1 = rg?.Severity ?? -1f;
            t.Note("regrowing after load: paused " + rg?.paused + ", food " + c?.needs?.food?.CurLevelPercentage.ToStringPercent());
            // strict: the hediff must still be there and have shrunk (15000 ticks are 1-2 steps; a whole arm takes about 28 days)
                t.Check(sev0 > 0f && sev1 >= 0f && sev1 < sev0, "after load the arm keeps growing (missing HP " + sev0.ToString("0.000") + " → " + sev1.ToString("0.000") + ")");
        }
    }
}
#endif
