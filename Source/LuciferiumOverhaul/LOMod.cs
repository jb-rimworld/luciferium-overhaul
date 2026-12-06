using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using JBFramework;
using UnityEngine;
using Verse;

namespace LuciferiumOverhaul
{
    // How heal events are announced. Stored as the number (0..2, the old healMessageMode values): never renumber.
    public enum LOHealMessages { Never = 0, OneHourApart = 1, Always = 2 }

    // The mod class. Its type name names the settings file (Mod_<folder>_LOMod.xml): never rename it.
    // Settings live in the JB Framework registry (per save, the settings file is the template for new games).
    public sealed class LOMod : KitModBase
    {
        public const string PackageId = "juliusberger00.luciferiumoverhaul";
        internal const string PitchEn = "Luciferium Overhaul decides what the drug does in this colony: mood, healing, limb regrowth, withdrawal. " +
                                        "Four starts: Vanilla, Better Luciferium (the gentle default), Crazy and Cheat. Everything can be changed later in Mod settings.";

        // Section ids (storage keys: never rename).
        public const string SecMood = "mood", SecHealing = "healing", SecRegrowth = "regrowth", SecGenes = "genes",
                            SecIdeology = "ideology", SecRaces = "races", SecPsychic = "psychic";

        private static KitMod kit;
        // The context from anywhere (patches, comps, genes). Null only before RimWorld created this class.
        public static KitMod K => kit ?? (kit = Framework.Of<LOMod>());

        // Live values with the names of the old settings fields (read from the current profile).
        public static LOCfg Cfg => LOCfg.I;

        // Non-numeric data of the settings file (race overrides, compat warning bookkeeping).
        public static LOSettings Extra => K?.Settings as LOSettings;

        // Every registered setting key, for the def fingerprint and the tests.
        internal static readonly List<string> Keys = new List<string>();
        internal static readonly Dictionary<string, float> Defaults = new Dictionary<string, float>();

        public LOMod(ModContentPack content) : base(content, new KitInfo
        {
            Name = "Luciferium Overhaul",
            ShortId = "LO",
            KeyPrefix = "LO",
            Version = "2.3.0",
            PerSave = true,
            WorkshopId = "3819558420",
            Url = "https://github.com/jb-rimworld/luciferium-overhaul",
            LicenseLine = "MIT",
            // English fallback; the framework draws the translation of LO.FirstStartPitch on the welcome card and the About page (the same
            // text on both, so it must not point at the card's buttons).
            FirstStartPitch = PitchEn,
            Theme = new KitTheme
            {
                Accent = new Color(0.86f, 0.27f, 0.30f),
                MarkTex = "UI/LO/Issues/Luciferium",
                Icons =
                {
                    ["section:genes"] = "UI/LO/Genes/MechaniteHost",
                    ["section:regrowth"] = "UI/LO/Genes/MechaniteRegeneration",
                    ["section:ideology"] = "UI/LO/Issues/Luciferium",
                },
            },
        }) { }

        // ------------------------------------------------------------------------------------------------ registration
        protected override void Register(KitRegistry r)
        {
            kit = r.Kit;
            Keys.Clear(); Defaults.Clear();

            // Sections = the areas a player switches as a whole. Off: no new effects; what already exists keeps working
            // unless "Switched-off areas also stop working" is on (PLAN G13a).
            r.Section(SecMood, "Mood and body",
                "Luciferium's mood bonus, pain and body buffs. Off: no mood bonus, and pain and body buffs are vanilla again; dose, withdrawal and healing follow their own pages.");
            r.Section(SecHealing, "Healing",
                "Scars, old wounds, chronic and toxic conditions healed by the mechanites, plus the optional age reversal. Off: luciferium heals nothing.")
                .LegacyEnabled("healingEnabled")
                .WithDiagnosis(LODiagnostics.SectionLines);
            r.Section(SecRegrowth, "Limb regrowth",
                "Lost limbs and organs grow back, one at a time, paid for with food. Off: nothing new starts regrowing; a limb already regrowing finishes.")
                .LegacyEnabled("regrowLimbs")
                .WithRemoval(LORemoval.Regrowth);
            r.Section(SecGenes, "Mechanite genes",
                "Five mechanite genes and the Luciferian xenotype. Off: none of them appear on NPCs or in genepacks; pawns who already carry them keep them working.")
                .OnlyWith("ludeon.rimworld.biotech", "Biotech")
                .LegacyEnabled("genesEnabled")
                .WithRemoval(LORemoval.Genes);
            r.Section(SecIdeology, "Precepts",
                "The issue Luciferium with the precepts abhorrent, tolerated and communion. Off: taking luciferium no longer creates precept memories.")
                .OnlyWith("ludeon.rimworld.ideology", "Ideology")
                .LegacyEnabled("ideologyEnabled")
                .WithRemoval(LORemoval.Ideology);
            r.Section(SecPsychic, "Psychic powers",
                "Luciferium mechanites sharpen psycasters: more neural heat room, faster cooling, cheaper psyfocus, optionally a free psylink. Off: everything psychic is vanilla again. A psylink that was granted stays, it is a plain vanilla hediff.")
                .OnlyWith("ludeon.rimworld.royalty", "Royalty");
            r.Section(SecRaces, "Alien races",
                "Healing mode per race (full, vanilla healing, off) for race mods. Off: every race heals like a human.");

            const string gMood = "Mood", gBody = "Body while high", gDose = "Dose and withdrawal", gWear = "Wear-off",
                gWhat = "What is healed", gHow = "How it heals", gWhen = "When it heals", gAge = "Age reversal",
                gRegrow = "Regrowth", gGenes = "Genes", gScar = "Scarless gene", gIdeo = "Precepts", gRace = "Races",
                gHeat = "Neural heat", gFocus = "Psyfocus", gLink = "Psylink",
                gGeneral = "General", gIdeoSafe = "Ideology-safe healing", gPerf = "Performance", gDebug = "Testing",
                gCure = "Diseases and parasites";

            // ---- mood and body
            Bool(r, SecMood, "moodEnabled", true, "Mood bonus while high",
                "Vanilla luciferium gives no mood; on adds a mood thought while the pawn is high (off or 0 hides the thought).").InGroup(gMood);
            Int(r, SecMood, "moodOffset", 15, -100, 100, "Mood offset",
                "How much mood the high gives, from -100 to +100.").InGroup(gMood);
            Pct(r, SecMood, "painFactor", 0.7f, 0f, 1f, "Pain while high",
                "All pain is multiplied by this while high (lower is less pain; vanilla 80 %).").InGroup(gBody);
            Pct(r, SecMood, "capConsciousness", 0.20f, 0f, 2f, "Consciousness bonus", "Added to consciousness while high (vanilla +10 %).").InGroup(gBody);
            Pct(r, SecMood, "capMoving", 0.10f, 0f, 2f, "Moving bonus", "Added to moving while high (vanilla +5 %).").InGroup(gBody);
            Pct(r, SecMood, "capSight", 0.20f, 0f, 2f, "Sight bonus", "Added to sight while high (vanilla +15 %).").InGroup(gBody);
            Pct(r, SecMood, "capHearing", 0.10f, 0f, 2f, "Hearing bonus", "Added to hearing while high (vanilla +0 %).").InGroup(gBody);
            Pct(r, SecMood, "capBloodFiltration", 0.80f, 0f, 3f, "Blood filtration bonus", "Added to blood filtration while high (vanilla +70 %).").InGroup(gBody);
            Pct(r, SecMood, "capBloodPumping", 0.25f, 0f, 2f, "Blood pumping bonus", "Added to blood pumping while high (vanilla +15 %).").InGroup(gBody);
            Pct(r, SecMood, "capMetabolism", 0.30f, 0f, 2f, "Metabolism bonus", "Added to metabolism while high (vanilla +20 %).").InGroup(gBody);
            Pct(r, SecMood, "capBreathing", 0.20f, 0f, 2f, "Breathing bonus", "Added to breathing while high (vanilla +10 %).").InGroup(gBody);

            // ---- dose and withdrawal (the drug itself: always on)
            Pct(r, KitMod.Core, "needFallPerDay", 0.10f, 0f, 0.3f, "Need used up per day",
                "How much of the luciferium need falls per day; lower makes a dose last longer, 0 means a pawn never needs another (vanilla 15 %).").InGroup(gDose);
            Pct(r, KitMod.Core, "doseNeedOffset", 0.9f, 0.1f, 1f, "Need refilled per dose",
                "How much one pill refills the need (vanilla 90 %).").InGroup(gDose);
            Bool(r, KitMod.Core, "withdrawalKills", true, "Withdrawal is lethal",
                "On: a pawn in withdrawal can die, as in vanilla; off: the mechanites never kill (berserk and pain follow their own values).").InGroup(gDose);
            Flt(r, KitMod.Core, "withdrawalDeathMtbDays", 10f, 1f, 120f, "Mean days to death in withdrawal",
                "Average days until a pawn in lethal withdrawal dies (vanilla 10).").InGroup(gDose);
            Flt(r, KitMod.Core, "withdrawalBerserkMtbDays", 0.4f, 0f, 10f, "Berserk in withdrawal (mean days)",
                "Average days between berserk breaks during withdrawal; 0 means never (vanilla 0.4, applies whether or not withdrawal is lethal).").InGroup(gDose);
            Pct(r, KitMod.Core, "withdrawalPainOffset", 0.4f, 0f, 1f, "Withdrawal pain",
                "Extra pain during withdrawal (vanilla 40 %, applies whether or not withdrawal is lethal).").InGroup(gDose);
            Bool(r, KitMod.Core, "wearOffEnabled", true, "Luciferium wears off when no addiction holds it",
                "Pawns who are not addicted (impervious or dependency gene, other mods' immunity) and carriers of stable mechanites lose the high some days after the last dose instead of keeping it forever after one pill.").InGroup(gWear);
            Flt(r, KitMod.Core, "wearOffDays", 0f, 0f, 60f, "Wear-off after (days)",
                "Days after the last dose until the high fades on such pawns; 0 means automatic, as long as one dose lasts.").InGroup(gWear)
                .Legacy("wearOffDays", v => v <= 0f ? 0f : Mathf.Clamp(v, 0.5f, 60f));

            // ---- healing
            Bool(r, SecHealing, "healPermanent", true, "Permanent injuries and scars", "Old wounds, scars and permanent brain damage are healed.").InGroup(gWhat);
            Bool(r, SecHealing, "healChronic", true, "Chronic diseases", "Bad back, cataracts, carcinoma, dementia and the like are healed.").InGroup(gWhat);
            Bool(r, SecHealing, "healToxic", true, "Toxic damage", "Cirrhosis and chemical damage from drugs are healed.").InGroup(gWhat);
            Bool(r, SecHealing, "healTraumaSavant", false, "Trauma savant", "Trauma savant is healed too (off by default: some players keep it on purpose).").InGroup(gWhat);
            // second heal lane (2.1): short-lived conditions all at once per heal event, scars and chronic ones keep their own lane
            NewBool(r, SecHealing, "cureDiseases", true, "Diseases and emergencies",
                "Every heal event also cures flu, malaria, plague, wound infections, heart attacks, blood loss and the like, all at once. Scars and chronic conditions keep their own pace. Anesthesia, drug highs and addictions are never touched, and neither are hunger and weather (malnutrition, heatstroke, hypothermia): the mechanites have standards, not a catering service.").InGroup(gCure);
            NewBool(r, SecHealing, "cureParasites", true, "Parasites",
                "Gut worms, muscle parasites and their modded cousins are cured. Vanilla only ends them after three good tends; the mechanites do not wait for a doctor.").InGroup(gCure);
            NewBool(r, SecHealing, "cureChronic", false, "Conditions that need surgery",
                "Fractures, strokes, paralysis, brain damage and other conditions that otherwise need an operation (More Injuries has plenty) are cured too, all at once. Plain chronic diseases follow the rules above, one per event.").InGroup(gCure);
            NewBool(r, SecHealing, "cureModded", true, "Conditions from other mods",
                "Bad conditions that other mods add, and that fit no known shape, are cured too. They are guessed from what they do, so switch this off if a mod's condition is meant to stay.").InGroup(gCure);
            NewBool(r, SecHealing, "cureSubstances", false, "Overdose and food poisoning",
                "Overdoses, food poisoning, hangovers and drug side effects are cured too. Addictions and tolerances are only touched by the other-addictions setting.").InGroup(gCure);
            Bool(r, SecHealing, "cureAddictions", false, "Other drug addictions and tolerances",
                "Each heal event also removes one addiction or tolerance of another drug, found through the game's list of chemicals.").InGroup(gWhat);
            Bool(r, SecHealing, "instantCure", false, "Cure a condition at once",
                "On: each heal event removes one condition completely; off: it is healed down bit by bit.").InGroup(gHow);
            Bool(r, SecHealing, "preferSevereFirst", true, "Worst condition first",
                "On: injuries and diseases are compared by how close they are to their worst (brain and eyes first); off: a random one.").InGroup(gHow);
            Bool(r, SecHealing, "freezeChronicProgress", true, "Chronic conditions do not get worse",
                "While a heal source is active, chronic conditions such as dementia cannot progress; they can still be healed.").InGroup(gHow);
            Pct(r, SecHealing, "healMeanPercent", HealMeanDefault, 0.001f, 1f, "Healed per event",
                "Average share of the body part's health one gradual heal event restores.").InGroup(gHow);
            Bool(r, SecHealing, "useRandomVanillaInterval", false, "Vanilla cadence",
                "On: one heal event every 15 to 30 days, like stock luciferium; off: the interval below.").InGroup(gWhen);
            LogF(r, SecHealing, "healIntervalHours", 4f, 0.1f, 72f, "Hours between heal events",
                "Time between two heal events of the drug (4 hours = 6 per day).").InGroup(gWhen)
                .Legacy("healIntervalTicks", v => v / 2500f).HardLimits(0.024f, 720f);
            En(r, SecHealing, "healMessages", LOHealMessages.OneHourApart, "Heal messages",
                "When a message tells you what was cured: never, only when heal events are at least an hour apart, or always.").InGroup(gWhen)
                .Legacy("healMessageMode");
            Bool(r, SecHealing, "reduceAge", false, "Reverse aging",
                "Older pawns get biologically younger over time, towards the optimal age.").InGroup(gAge);
            Bool(r, SecHealing, "increaseAge", false, "Advance aging",
                "Younger pawns age at double speed until they reach the optimal age.").InGroup(gAge);
            Int(r, SecHealing, "optimalAge", 21, 13, 100, "Optimal biological age", "The age both directions aim for.").InGroup(gAge);
            Pct(r, SecHealing, "ageGapPercentPerDay", 0.01f, 0.001f, 0.2f, "Age reversal speed",
                "Share of the gap to the optimal age closed per day (1 %: a 60-year-old aiming for 21 loses about 0.4 years on the first day).").InGroup(gAge)
                .Legacy("ageGapPercentPerDay", v => v / 100f);
            Bool(r, SecHealing, "showAgingMessages", false, "Message when the age changes",
                "One message whenever a pawn's biological age changes by a year.").InGroup(gAge);

            // ---- regrowth
            Pct(r, SecRegrowth, "regrowPercentPerDay", 0.03f, 0.01f, 5f, "Regrowth speed",
                "Share of a limb that grows back per day (3 %: a whole limb in about 28 days).").InGroup(gRegrow);
            Pct(r, SecRegrowth, "regrowFoodFloorPercent", 0.2f, 0f, 1f, "Pause while food is below",
                "Regrowth starts and continues only while the pawn's food need is above this.").InGroup(gRegrow)
                .Legacy("regrowFoodFloorPercent", v => v / 100f);
            Flt(r, SecRegrowth, "regrowNutritionPerPercent", 0.02f, 0f, 0.2f, "Food per 1 % regrown",
                "Nutrition used up for every 1 % of a part that grows back; 0 means regrowth is free.").InGroup(gRegrow);
            Bool(r, SecRegrowth, "regrowNeedsSource", true, "Pause without mechanites",
                "A regrowing part pauses while the pawn has neither luciferium nor the regeneration gene; off: it finishes anyway.").InGroup(gRegrow);
            Bool(r, SecRegrowth, "regrowSkipSurgical", true, "Keep surgically removed parts removed",
                "Organs harvested or limbs amputated on purpose (and eyes taken in a blinding ritual) never grow back.").InGroup(gRegrow);
            NewBool(r, SecRegrowth, "regrowShedInferior", true, "Inferior prosthetics come off and the limb regrows",
                "Artificial parts that are worse than the natural part (lower efficiency, no other bonus: peg legs, wooden hands and feet, simple prosthetic arms and legs, cochlear implants) come off while the pawn rests in bed and drop as items you can use again; the limb then regrows. Bionics, archotech parts and anything with a bonus stay, and so do the prosthetics of transhumanists and of pawns whose ideoligion approves of body modification.").InGroup(gRegrow);
            NewBool(r, SecRegrowth, "regrowSeveral", false, "Regrow several limbs at once",
                "Off (default): one limb grows back at a time, the next one starts when it is whole. On: every missing limb regrows at the same time, each paying its own food. The Cheat preset switches it on.").InGroup(gRegrow);
            Bool(r, KitMod.Core, "respectIdeology", true, "Respect the pawn's ideoligion",
                "No eye regrowth for pawns whose ideoligion approves of blindness, and ritual scarifications are never healed.").InGroup(gIdeoSafe)
                .OnlyWith(KitDetect.IdeologyId);

            // ---- genes
            Bool(r, SecGenes, "genesInGenepacks", true, "Genes can turn up in genepacks",
                "On: genepacks from traders, quests and ancient sites can carry the mechanite genes (rarely), and you put them into colonists with the gene assembler. Off: they exist only in the xenotype editor when a colony starts.").InGroup(gGenes);
            Bool(r, SecGenes, "genesOnNPCs", false, "Luciferian xenotype on NPCs",
                "On: some wanderers, traders and raiders are born Luciferian. Off: no NPC carries the xenotype or the genes.").InGroup(gGenes);
            Pct(r, SecGenes, "hostGenePowerPercent", 0.35f, 0f, 1f, "Mechanite host strength",
                "Buffs and healing frequency of the mechanite host gene compared to the drug.").InGroup(gGenes)
                .Legacy("hostGenePowerPercent", v => v / 100f);
            Bool(r, SecGenes, "hostGeneHeals", true, "Mechanite host heals", "Off: the host gene only gives buffs, it heals nothing.").InGroup(gGenes);
            Bool(r, SecGenes, "regenGeneRegrowsLimbs", true, "Mechanite regeneration regrows limbs",
                "The regeneration gene regrows lost parts with the speed and rules of the Limb regrowth page.").InGroup(gGenes)
                .RequiresOn(SecRegrowth, "Needs the Limb regrowth area.");
            Pct(r, SecGenes, "stableNeedFloorPercent", 0.08f, 0.02f, 0.09f, "Stable mechanites: need floor",
                "The luciferium need of a stable-mechanites carrier never falls below this: no withdrawal, but the craving stays.").InGroup(gGenes)
                .Legacy("stableNeedFloorPercent", v => v / 100f);
            Bool(r, SecGenes, "scarlessUseEngine", false, "Vanilla scarless gene uses this heal engine",
                "Like Luci Heals More: carriers of the vanilla scarless gene also heal on the schedule below with this mod's rules (off by default).").InGroup(gScar);
            LogF(r, SecGenes, "scarlessHealIntervalDays", 1f, 0.05f, 30f, "Scarless: days between heal events",
                "Time between two heal events of the scarless gene (1 day = once a day).").InGroup(gScar)
                .Legacy("scarlessHealIntervalTicks", v => v / 60000f).HardLimits(0.0417f, 30f);

            // ---- ideology
            Pct(r, SecIdeology, "ideoMoodPercent", 1f, 0f, 3f, "Precept mood strength",
                "Scales every mood effect of the luciferium precepts.").InGroup(gIdeo).Legacy("ideoMoodPercent", v => v / 100f);
            Pct(r, SecIdeology, "ideoOpinionPercent", 1f, 0f, 3f, "Precept opinion strength",
                "Scales every opinion effect of the luciferium precepts.").InGroup(gIdeo).Legacy("ideoOpinionPercent", v => v / 100f);
            Bool(r, SecIdeology, "ideoCommunionNonUserPenalty", true, "Communion: believers without mechanites are unhappy",
                "Off: the communion precept only rewards, it never punishes.").InGroup(gIdeo);
            Bool(r, SecIdeology, "preceptsOnNPCs", false, "Precepts in generated ideoligions",
                "Off: the luciferium precepts appear only when you pick them in the ideoligion editor, so removing the mod later leaves saves clean; on: new NPC and random ideoligions may carry them.").InGroup(gIdeo);

            // ---- psychic powers (Royalty). Defaults = Better. Everything applies to pawns with the drug's high; the mechanite host gene gives
            // the same, scaled by its strength (the psylink grant is drug-only: a gene must never hand out a permanent level).
            PsyPct(r, "psySensitivityOffset", 0f, -1f, 3f, "Psychic sensitivity bonus",
                "Added to psychic sensitivity while on luciferium. Sensitivity also scales the neural heat limit and psycast durations, but it raises the effect of psychic droners and suppression too; a negative value protects against them.").InGroup(gHeat);
            PsyPct(r, "psyHeatLimitFactor", 1.25f, 0.5f, 5f, "Neural heat limit",
                "Multiplies the neural heat a psycaster can hold while on luciferium (stacks with Vanilla Psycasts Expanded's own bonuses).").InGroup(gHeat);
            PsyPct(r, "psyHeatRecoveryFactor", 1.25f, 0.5f, 10f, "Neural heat cooling",
                "Multiplies how fast neural heat drains while on luciferium.").InGroup(gHeat);
            PsyPct(r, "psyHeatGainFactor", 0.85f, 0f, 1.5f, "Neural heat from psycasts",
                "Multiplies the heat every psycast adds while on luciferium; 0 means psycasts never heat the brain.").InGroup(gHeat);
            Note("psyMeditationOffset", 0.15f, r.Float(SecPsychic, Key("psyMeditationOffset"), 0.15f, 0f, 5f, "Meditation psyfocus bonus",
                "Extra psyfocus per day of meditation while on luciferium (vanilla meditation gives 0.5 per day on its own).")).InGroup(gFocus);
            PsyPct(r, "psyfocusFallFactor", 0.75f, 0f, 1f, "Psyfocus loss",
                "Multiplies how fast psyfocus drains while on luciferium; 0 means it never drains.").InGroup(gFocus);
            PsyPct(r, "psyfocusRegenPerDay", 0f, 0f, 2f, "Passive psyfocus per day",
                "Psyfocus that refills by itself each day while on luciferium and not meditating (100 % = a whole bar per day).").InGroup(gFocus);
            PsyPct(r, "psyfocusCostFactor", 1f, 0f, 1f, "Psyfocus cost of psycasts",
                "Multiplies the psyfocus a psycast takes while on luciferium. Cheaper to pay, but the cast button still wants the listed amount to start.").InGroup(gFocus);
            Note("psylinkGrantLevel", 0f, r.Int(SecPsychic, Key("psylinkGrantLevel"), 0, 0, 6, "Free psylink level",
                "A colonist or slave who swallows luciferium gets at least this psylink level once (0 = off). A one-way gift: the psylink stays when you lower this, switch the area off or remove the mod, and royal title rules are bypassed. Crazy sets level 1, Cheat level 6.")).InGroup(gLink);

            // ---- races
            En(r, SecRaces, "alienHumanlikeMode", LORaceMode.Full, "Default for races with their own body",
                "Healing of humanlike races whose body is not the human one: full (as in 1.x), vanilla healing (one cure every 15 to 30 days) or off. Single races can be set in the race list.").InGroup(gRace);
            Bool(r, SecRaces, "alienRacesVanillaHealing", false, "Every non-human race uses vanilla healing",
                "The old switch: on sends every race except the vanilla human to vanilla healing; only races set by hand in the race list keep their own mode.").InGroup(gRace).AsNerd();

            // ---- general
            Bool(r, KitMod.Core, "offStopsAll", false, "Switched-off areas also stop working",
                "Off: switching an area off stops new effects but lets what already exists finish (a regrowing limb, carried genes); on: everything of that area stops at once.").InGroup(gGeneral);
            Bool(r, KitMod.Core, "compatWarnings", true, "Warn about replaced mods",
                "One notice at the main menu while Better Luciferium, Luci Heals More or Luciferium Mood Boost is active.").InGroup(gGeneral);
            Bool(r, KitMod.Core, "slowProcWatchdog", true, "Performance watchdog",
                "Times every heal event; if one keeps getting slow on a pawn, limb regrowth stops for that pawn and the log names pawn and race.").InGroup(gPerf);
            Flt(r, KitMod.Core, "watchdogThresholdMs", 20f, 5f, 200f, "Watchdog threshold (ms)",
                "A heal event slower than this many milliseconds counts as slow.").InGroup(gPerf).AsNerd();
            Bool(r, KitMod.Core, "debugFastHealing", false, "Fast healing for testing",
                "A heal event every 15 in-game minutes, for testing only.").InGroup(gDebug).AsNerd();

            // ---- presets (set exactly the fields of the old presets, plus the three switches)
            r.Preset("vanilla", "Vanilla", "Stock behaviour: no mood, one full cure every 15 to 30 days, no limb regrowth, standard buffs and lethal withdrawal.",
                p => LOPresets.Apply(p, LOPresets.Vanilla));
            r.Preset("better", "Better Luciferium", "Light mood boost, stronger buffs, doses last longer, gradual healing every 4 hours (worst first), chronic illness stops getting worse, slow limb regrowth, slightly more neural heat room.",
                p => LOPresets.Apply(p, LOPresets.Better));
            r.Preset("crazy", "Crazy Luciferium", "Strong but not game-breaking: big buffs, healing every hour, limbs back in about 8 days, cures other addictions, milder withdrawal, psycasters cool down and refill fast, and the first pill gives every colonist a permanent psylink (level 1).",
                p => LOPresets.Apply(p, LOPresets.Crazy));
            r.Preset("cheat", "Cheat Luciferium", "God mode: never needs a dose, withdrawal does not kill, wounds cured in seconds, limbs back in hours, maxed buffs, no neural heat, psyfocus never empties, psylink level 6.",
                p => LOPresets.Apply(p, LOPresets.Cheat));

            // ---- compatibility (G13c: integrations are on by themselves when the other mod is there)
            r.Compat("Biotech", "ludeon.rimworld.biotech", "Adds the five mechanite genes and the Luciferian xenotype.");
            r.Compat("Ideology", "ludeon.rimworld.ideology", "Adds the Luciferium precepts; regrowth respects blinding rituals and scarification.");
            r.Compat("Anomaly", "ludeon.rimworld.anomaly", "Ghouls lose the mechanite hediffs and regrowing limbs, like vanilla luciferium.");
            r.Compat("Hospital Beds Gen 2", "juliusberger.hospitalbedsgen2", "The beds see that luciferium or the mechanite genes already heal the pawn and do not cure the same scar twice.");
            r.Compat("Vanilla Psycasts Expanded", "VanillaExpanded.VPsycastsE", "Heat limit, cooling and psyfocus changes multiply on top of its own psycaster stats; psylink grants level its psycaster hediff.");
            r.Compat("Humanoid Alien Races", "erdelf.HumanoidAlienRaces", "Races with their own body get the default of the Alien races page; each race can be set in the race list.")
                .HealthyWhen(() => LORaceModes.ConfigurableRaces().Any(d => d.race?.body != null && d.race.body != RimWorld.BodyDefOf.Human));
            r.Incompatible("Better Luciferium", "KingsMan.BetterLuciferium", "Replaced: the Better preset uses the same numbers. Disable it.");
            r.Incompatible("Luci Heals More", "svcbot.LHM", "Replaced: its heal comp is removed at startup and its regrowing limbs are respected. Disable it.");
            r.Incompatible("Luciferium Mood Boost", "P90ForRetail.NanoMachines", "Replaced: its mood thought stacks with ours. Disable it, or set the mood offset here to 0.");
            KitKnown.Declare(r.Kit, KitTags.AlienRaces, KitTags.ChangesMedical, KitTags.Genes);

            // ---- custom pages
            // the race list is global (raceModeOverrides live in the settings file) and part of the Alien races page
            r.Page("races", "Race list", LOPages.DrawRaces).InSection(SecRaces).EmbedInSection(LOPages.RaceListHeight).AsGlobal();
            // read-only list of the prosthetic types of the loaded mods that would come off, below the regrowth settings
            r.Page("shed", "Parts that would come off", LOPages.DrawShedList).InSection(SecRegrowth).EmbedInSection(LOPages.ShedListHeight);
            r.Page("mods", "Luciferium mods", LOPages.DrawKnownMods).WithOrder(65);
            r.Page("perf", "Performance", LOPages.DrawPerf).WithOrder(70);
        }

        // registration helpers: key = "lo." + old field name, Legacy = the old field (unless the caller sets another)
        private static string Key(string field) => "lo." + field;
        private static KitSetting Note(string field, float def, KitSetting s)
        {
            Keys.Add(Key(field)); Defaults[Key(field)] = def;
            return s;
        }
        private static KitSetting Bool(KitRegistry r, string sec, string f, bool d, string label, string desc) => Note(f, d ? 1f : 0f, r.Bool(sec, Key(f), d, label, desc).Legacy(f));
        // a key new in 2.1 or later: no old settings field to migrate
        private static KitSetting NewBool(KitRegistry r, string sec, string f, bool d, string label, string desc) => Note(f, d ? 1f : 0f, r.Bool(sec, Key(f), d, label, desc));
        private static KitSetting Int(KitRegistry r, string sec, string f, int d, int min, int max, string label, string desc) => Note(f, d, r.Int(sec, Key(f), d, min, max, label, desc).Legacy(f));
        private static KitSetting Flt(KitRegistry r, string sec, string f, float d, float min, float max, string label, string desc) => Note(f, d, r.Float(sec, Key(f), d, min, max, label, desc).Legacy(f));
        // Percent rows: the framework never writes a value by drawing it (0.67 % stays 0.67 % until the player drags), and a drag
        // rounds to the framework's default step.
        internal static readonly List<string> PctKeys = new List<string>();
        private static KitSetting Pct(KitRegistry r, string sec, string f, float d, float min, float max, string label, string desc)
        {
            PctKeys.Add(Key(f));
            return Note(f, d, r.Percent(sec, Key(f), d, min, max, label, desc).Legacy(f));
        }
        // 1/150 of the part's health per gradual heal event: the number of 1.x (Better Luciferium), so old settings files match Better.
        internal const float HealMeanDefault = 0.006667f;
        // signed or unsigned fraction row of the psychic section (new in 2.1: no old field to read)
        private static KitSetting PsyPct(KitRegistry r, string f, float d, float min, float max, string label, string desc)
        {
            PctKeys.Add(Key(f));
            return Note(f, d, r.Percent(SecPsychic, Key(f), d, min, max, label, desc));
        }
        private static KitSetting LogF(KitRegistry r, string sec, string f, float d, float min, float max, string label, string desc) => Note(f, d, r.LogFloat(sec, Key(f), d, min, max, label, desc));
        private static KitSetting En<T>(KitRegistry r, string sec, string f, T d, string label, string desc) where T : struct, System.IConvertible =>
            Note(f, System.Convert.ToInt32(d), r.Enum(sec, Key(f), d, label, desc));

        // ------------------------------------------------------------------------------------------------ hooks
        protected override void OnDefsLoaded()
        {
            LOProsthetics.ClearCache();
            K.Run(KitMod.Core, "Migrate.Template", () => LOMigration.RunAll(K.Template));
            LOStartup.Run();
        }

        protected override void OnSettingsChanged(string key)
        {
            // Values are already in the profile; apply once per real change (a preset delivers ~40 keys in one frame).
            if (key == "profile:loaded") LORaceModes.ClearCache();
            LODefApplier.ApplyIfChanged();
        }

        protected override void OnGameLoaded(bool joinedExistingSave)
        {
            // a save of 2.0 carries none of the 2.1 keys, one of 2.1 not the 2.2 key; the save's own profile gets them from the preset it matches
            LOMigration.RunAll(K.Current);
        }

        protected override void OnTick(int ticksGame)
        {
            if (ticksGame % 30 == 0) LODefApplier.CheckPsychicPause();
            if (ticksGame % 2000 == 0) Kit.Run(SecGenes, "ScarlessSweep", LOGenes.ScarlessSweep);
            if (Hediff_LORegrowing.PendingMissing.Count > 0) Kit.Run(SecRegrowth, "PendingMissing", Hediff_LORegrowing.FlushPendingMissing);
        }

        protected override IEnumerable<string> Diagnosis() => LODiagnostics.ReportLines();
    }

    // The four presets: the exact numbers of 1.x (Better = the defaults). Each preset sets every field it names.
    public static class LOPresets
    {
        public sealed class Values : Dictionary<string, float> { public bool regrowth = true; }

        public static readonly Values Vanilla = Make(false,
            "moodEnabled", 0, "moodOffset", 0, "painFactor", 0.8f, "capConsciousness", 0.10f, "capMoving", 0.05f, "capSight", 0.15f, "capHearing", 0f,
            "capBloodFiltration", 0.70f, "capBloodPumping", 0.15f, "capMetabolism", 0.20f, "capBreathing", 0.10f, "needFallPerDay", 0.15f, "doseNeedOffset", 0.9f,
            "withdrawalKills", 1, "withdrawalDeathMtbDays", 10f, "withdrawalBerserkMtbDays", 0.4f, "withdrawalPainOffset", 0.4f,
            "healPermanent", 1, "healChronic", 1, "healToxic", 0, "healTraumaSavant", 0, "cureAddictions", 0, "instantCure", 1, "preferSevereFirst", 0,
            "useRandomVanillaInterval", 1, "healIntervalHours", 528f, "healMeanPercent", LOMod.HealMeanDefault, "freezeChronicProgress", 0,
            "regrowFoodFloorPercent", 0.2f, "regrowPercentPerDay", 0.03f, "reduceAge", 0, "increaseAge", 0, "optimalAge", 21, "debugFastHealing", 0,
            "psySensitivityOffset", 0f, "psyHeatLimitFactor", 1f, "psyHeatRecoveryFactor", 1f, "psyHeatGainFactor", 1f, "psyMeditationOffset", 0f, "psyfocusFallFactor", 1f, "psyfocusRegenPerDay", 0f, "psyfocusCostFactor", 1f, "psylinkGrantLevel", 0,
            "cureDiseases", 0, "cureParasites", 0, "cureChronic", 0, "cureModded", 0, "cureSubstances", 0, "regrowShedInferior", 0, "regrowSeveral", 0);

        public static readonly Values Better = Make(true,
            "moodEnabled", 1, "moodOffset", 15, "painFactor", 0.7f, "capConsciousness", 0.20f, "capMoving", 0.10f, "capSight", 0.20f, "capHearing", 0.10f,
            "capBloodFiltration", 0.80f, "capBloodPumping", 0.25f, "capMetabolism", 0.30f, "capBreathing", 0.20f, "needFallPerDay", 0.10f, "doseNeedOffset", 0.9f,
            "withdrawalKills", 1, "withdrawalDeathMtbDays", 10f, "withdrawalBerserkMtbDays", 0.4f, "withdrawalPainOffset", 0.4f,
            "healPermanent", 1, "healChronic", 1, "healToxic", 1, "healTraumaSavant", 0, "cureAddictions", 0, "instantCure", 0, "preferSevereFirst", 1,
            "useRandomVanillaInterval", 0, "healIntervalHours", 4f, "healMeanPercent", LOMod.HealMeanDefault, "freezeChronicProgress", 1,
            "regrowFoodFloorPercent", 0.2f, "regrowPercentPerDay", 0.03f, "reduceAge", 0, "increaseAge", 0, "optimalAge", 21, "debugFastHealing", 0,
            "psySensitivityOffset", 0f, "psyHeatLimitFactor", 1.25f, "psyHeatRecoveryFactor", 1.25f, "psyHeatGainFactor", 0.85f, "psyMeditationOffset", 0.15f, "psyfocusFallFactor", 0.75f, "psyfocusRegenPerDay", 0f, "psyfocusCostFactor", 1f, "psylinkGrantLevel", 0,
            "cureDiseases", 1, "cureParasites", 1, "cureChronic", 0, "cureModded", 1, "cureSubstances", 0, "regrowShedInferior", 1, "regrowSeveral", 0);

        public static readonly Values Crazy = Make(true,
            "moodEnabled", 1, "moodOffset", 30, "painFactor", 0.5f, "capConsciousness", 0.40f, "capMoving", 0.20f, "capSight", 0.40f, "capHearing", 0.30f,
            "capBloodFiltration", 1.00f, "capBloodPumping", 0.40f, "capMetabolism", 0.50f, "capBreathing", 0.40f, "needFallPerDay", 0.07f, "doseNeedOffset", 0.9f,
            "withdrawalKills", 1, "withdrawalDeathMtbDays", 30f, "withdrawalBerserkMtbDays", 1.0f, "withdrawalPainOffset", 0.2f,
            "healPermanent", 1, "healChronic", 1, "healToxic", 1, "healTraumaSavant", 1, "cureAddictions", 1, "instantCure", 0, "preferSevereFirst", 1,
            "useRandomVanillaInterval", 0, "healIntervalHours", 1f, "healMeanPercent", 0.02f, "freezeChronicProgress", 1,
            "regrowFoodFloorPercent", 0.2f, "regrowPercentPerDay", 0.10f, "reduceAge", 1, "increaseAge", 0, "optimalAge", 25, "debugFastHealing", 0,
            "psySensitivityOffset", 0.25f, "psyHeatLimitFactor", 1.75f, "psyHeatRecoveryFactor", 2f, "psyHeatGainFactor", 0.5f, "psyMeditationOffset", 0.5f, "psyfocusFallFactor", 0.4f, "psyfocusRegenPerDay", 0.1f, "psyfocusCostFactor", 0.7f, "psylinkGrantLevel", 1,
            "cureDiseases", 1, "cureParasites", 1, "cureChronic", 1, "cureModded", 1, "cureSubstances", 0, "regrowShedInferior", 1, "regrowSeveral", 0);

        public static readonly Values Cheat = Make(true,
            "moodEnabled", 1, "moodOffset", 50, "painFactor", 0f, "capConsciousness", 1.00f, "capMoving", 0.50f, "capSight", 1.00f, "capHearing", 1.00f,
            "capBloodFiltration", 2.00f, "capBloodPumping", 1.00f, "capMetabolism", 1.00f, "capBreathing", 1.00f, "needFallPerDay", 0f, "doseNeedOffset", 0.9f,
            "withdrawalKills", 0, "withdrawalDeathMtbDays", 120f, "withdrawalBerserkMtbDays", 0f, "withdrawalPainOffset", 0f,
            "healPermanent", 1, "healChronic", 1, "healToxic", 1, "healTraumaSavant", 1, "cureAddictions", 1, "instantCure", 1, "preferSevereFirst", 1,
            "useRandomVanillaInterval", 0, "healIntervalHours", 0.1f, "healMeanPercent", 1.0f, "freezeChronicProgress", 1,
            "regrowFoodFloorPercent", 0f, "regrowPercentPerDay", 3.0f, "reduceAge", 1, "increaseAge", 1, "optimalAge", 25, "debugFastHealing", 0,
            "psySensitivityOffset", 1f, "psyHeatLimitFactor", 4f, "psyHeatRecoveryFactor", 10f, "psyHeatGainFactor", 0f, "psyMeditationOffset", 2f, "psyfocusFallFactor", 0f, "psyfocusRegenPerDay", 1f, "psyfocusCostFactor", 0f, "psylinkGrantLevel", 6,
            "cureDiseases", 1, "cureParasites", 1, "cureChronic", 1, "cureModded", 1, "cureSubstances", 1, "regrowShedInferior", 1, "regrowSeveral", 1);

        private static Values Make(bool regrowth, params object[] kv)
        {
            var v = new Values { regrowth = regrowth };
            for (int i = 0; i + 1 < kv.Length; i += 2) v["lo." + (string)kv[i]] = System.Convert.ToSingle(kv[i + 1], CultureInfo.InvariantCulture);
            return v;
        }

        public static void Apply(KitProfile p, Values v)
        {
            foreach (var kv in v) p.Set(kv.Key, kv.Value);
            p.SetSection(LOMod.SecMood, true);
            p.SetSection(LOMod.SecHealing, true);
            p.SetSection(LOMod.SecRegrowth, v.regrowth);
            p.SetSection(LOMod.SecPsychic, true);
        }

        // The derived-numbers line of the Performance page (translated).
        public static string SummaryLocalized(LOCfg s)
        {
            float dose = s.DaysPerDose;
            string a = float.IsInfinity(dose) ? "LO_SumDoseForever".Translate().ToString() : "LO_SumDose".Translate(dose.ToString("0.0")).ToString();
            string b = "LO_SumHeal".Translate((s.MeanHealIntervalTicks / 2500f).ToString("0.#")).ToString();
            if (s.regrowPercentPerDay <= 0f) return a + ", " + b;
            return a + ", " + b + ", " + "LO_SumLimb".Translate((0.85f / s.regrowPercentPerDay).ToString("0.#")).ToString();
        }

        // For the report (English on purpose: bug reports).
        public static string Summary(LOCfg s)
        {
            var sb = new StringBuilder();
            float dose = s.DaysPerDose;
            sb.Append("one dose lasts ").Append(float.IsInfinity(dose) ? "forever" : dose.ToString("0.0", CultureInfo.InvariantCulture) + " days");
            sb.Append(", a heal event every ").Append((s.MeanHealIntervalTicks / 2500f).ToString("0.#", CultureInfo.InvariantCulture)).Append(" h");
            if (s.regrowPercentPerDay > 0f) sb.Append(", a limb in about ").Append((0.85f / s.regrowPercentPerDay).ToString("0.#", CultureInfo.InvariantCulture)).Append(" days");
            return sb.ToString();
        }
    }
}
