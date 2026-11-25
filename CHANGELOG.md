# Changelog

## 2.0.0 (2026-11-25)
- Built and tested on RimWorld 1.7. The 1.6 build is best effort and untested: 1.6 now gets the same version 2.0 (compiled against the 1.6 reference assemblies, never run in a 1.6 game).
- Needs Harmony and JB Framework (on 1.6 too). When JB Framework is missing, the game offers to install it and restarts once; until then this mod stays switched off.
- New settings window: sidebar, search, presets Vanilla, Better Luciferium (default), Crazy and Cheat with a "Custom" marker, typed numbers, reset per row and per page.
- Settings are per save. The mod settings outside a game are the template for new colonies. Your old settings are taken over automatically (a backup of the old file is kept).
- Areas you can switch off as a whole: mood and body, healing, limb regrowth, mechanite genes, precepts, alien races. Switching an area off stops new effects; what already exists finishes, unless "Switched-off areas also stop working" is on.
- Heal interval in hours instead of ticks, percentages instead of fractions. Looking at the settings never changes a value.
- Fair healing: scars, brain damage and chronic diseases are compared by how bad they are, worst first.
- Chronic illness such as dementia no longer gets worse while luciferium heals.
- Regrowing limbs cost food, pause while the pawn is hungry or off luciferium, and the tooltip shows progress, days left and why it pauses.
- Surgically removed parts, eyes taken in a blinding ritual and ritual scars stay as they are.
- A regrowing limb can no longer be finished at once by a biosculpter healing cycle or a healer mech serum.
- Biotech: five mechanite genes (dependency, impervious, host, regeneration, stable) and the Luciferian xenotype, with own icons and gene texts that show the live numbers.
- The genes turn up in genepacks now and then, so a running colony can put them in with the gene assembler. NPCs are never born Luciferian unless you switch that on.
- One pill is never a permanent buff: without an addiction holding it (impervious or dependency gene, or stable mechanites) the high fades as long after the last dose as one dose lasts. Stable mechanites keep a pawn alive, not high.
- The regeneration gene needs the mechanite host gene and regrows limbs; gene costs follow vanilla's own genes.
- Ideology: the issue Luciferium with the precepts abhorrent, tolerated and communion. They appear only in ideoligions you pick them for, unless you allow them in generated ones.
- Alien races: races with their own body heal fully, as in 1.x; a searchable race list on the Alien races page sets each race to full healing, vanilla healing or off.
- Optional: the vanilla scarless gene can use this heal engine (off by default).
- Anomaly: ghouls lose the mechanites and regrowing limbs (the 1.x patch did not apply on 1.7).
- Settings page "Luciferium mods": every related mod this mod knows and whether it is active. A notice when Better Luciferium, Luci Heals More or Luciferium Mood Boost is still active.
- Performance page: heal event timings, slow events and a report you can copy.
- "Prepare for removal" on the Limb regrowth, Mechanite genes and Precepts pages: a save prepared this way loads without the mod and without red errors.

## 1.x
- One settings list for every Luciferium number, presets Vanilla / Better / Crazy / Cheat, limb regrowth, age reversal, performance watchdog and the "alien races use vanilla healing" switch.
