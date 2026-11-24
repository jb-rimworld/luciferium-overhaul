# Changelog

## 2.0.0 (RimWorld 1.7; 1.6 keeps 1.x)
- New settings window (JB Framework): sidebar, search, presets with a "Custom" marker, number fields, per-row and per-page reset.
- Settings are per save. The mod settings outside a game are the template for new colonies.
- Your old settings are taken over automatically (a backup of the old file is kept).
- Areas you can switch off as a whole: mood and body, healing, limb regrowth, mechanite genes, precepts, alien races.
  Switching an area off stops new effects; a limb already regrowing finishes unless you also switch on "Switched-off areas also stop working".
- Heal interval in hours instead of ticks, percentages instead of fractions.
- Healing is fair: scars, brain damage and chronic diseases are compared by how bad they are, not by raw numbers.
- Chronic illness such as dementia no longer gets worse while luciferium heals.
- Regrowing limbs cost food, pause while the pawn is hungry or off luciferium, and the tooltip shows progress, days left and why it pauses.
- Surgically removed parts, eyes taken in a blinding ritual and ritual scars stay as they are.
- Biotech: five mechanite genes and the Luciferian xenotype (never on NPCs unless you allow it).
- One pill is never a permanent buff: without an addiction holding it (impervious or dependency gene, or stable mechanites),
  the high fades as long after the last dose as one dose lasts. Stable mechanites keep a pawn alive, not high.
- Gene costs follow vanilla: impervious cpx 2 / met -5 like vanilla's impervious genes, regeneration cpx 4 / arc 1 like scarless, stable met -2.
- Ideology: the issue Luciferium with the precepts abhorrent, tolerated and communion.
- Alien races: a searchable list to set each race to full healing, vanilla healing or off.
- Performance page: heal event timings, slow events and a report you can copy.
- Optional: the vanilla scarless gene can use this heal engine (off by default).
- A notice when Better Luciferium, Luci Heals More or Luciferium Mood Boost is still active.
- Fix: the Anomaly ghoul patch now applies on 1.7 (ghouls lose the mechanites and regrowing limbs).
- Needs Harmony and JB Framework on 1.7.

Fixed after the review (24.11.2026):
- The mechanite genes now turn up in genepacks (rarely), so a running colony can get them into the gene assembler. Before, with
  the default settings they existed only in the xenotype editor at colony start. NPCs born Luciferian stay off by default; both
  have their own switch.
- Races with their own body (alien race mods) heal fully again by default, as in 1.x. Vanilla healing is one click away in the
  race list. (The 2.0 test builds had silently switched them to vanilla healing.)
- "Prepare for removal" on the Limb regrowth, Mechanite genes and Precepts pages: finishes regrowing limbs and takes the genes,
  the Luciferian xenotype, genepack genes and the precepts out of the save, so the save loads without the mod and without red errors.
- Gene texts tell the truth: with gradual healing a host or regeneration event heals a share of a wound (the text says how much),
  not a whole wound; regeneration heals as often as the drug, its body buffs stay at the host's level; with the vanilla cadence
  the text shows the average interval instead of a new random one each time.
- The regeneration gene does nothing without the mechanite host gene (extracting the host gene kept regeneration for free).
- A regrowing limb can no longer be finished at once by a biosculpter healing cycle or a healer mech serum, and races on
  vanilla healing no longer finish it with their random cure; ritual scars are respected there too.
- A pawn turned into a ghoul while a limb regrows loses that limb again instead of keeping it whole (legs follow the ghoul's own rule).
- Switching the genes area off (with "switched-off areas also stop working") and on again no longer deletes the genetic
  dependency for good: it comes back where its clock stands, without dropping the pawn into a coma.
- Opening the Healing page no longer changes "Healed per event" from 0.67 % to 1 % (the slider rounded it) and no longer turns
  the preset into "Custom".
- The welcome card and the About page show the welcome text in the game language and no longer point at buttons that are not there.
- New settings page "Luciferium mods": every related mod this mod knows, what it does together with this one, and whether it is active.
- The race list says that it applies to all saves. "Respect the pawn's ideoligion" is greyed out without Ideology.
- Corrected texts: Crazy preset limbs in about 8 days (not 10), the mood area's off text, the old "every non-human race" switch.

## 1.x (until 24.11.2026)
- One settings list for every Luciferium number, presets Vanilla / Better / Crazy / Cheat, limb regrowth, age reversal,
  performance watchdog and the "alien races use vanilla healing" switch.
