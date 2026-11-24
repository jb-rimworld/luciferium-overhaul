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

## 1.x (until 24.11.2026)
- One settings list for every Luciferium number, presets Vanilla / Better / Crazy / Cheat, limb regrowth, age reversal,
  performance watchdog and the "alien races use vanilla healing" switch.
