# Changelog

## 2.3.0 (2026-12-06)
- Limb regrowth is now really one limb at a time, as the settings page always said. Before, a pawn who had lost two limbs started the second one at the next heal event and both grew in parallel, each paying food. Now the next limb starts when the one that is growing is whole.
- New setting "Regrow several limbs at once" (Limb regrowth; off by default, on only in the Cheat preset). On: every missing limb regrows at the same time, each with its own food cost.
- Existing saves keep working: nothing is stored per pawn, and the setting reads off until you switch it on.

## 2.2.0 (2026-12-02)
- New setting "Inferior prosthetics come off and the limb regrows" (Limb regrowth; on in Better, Crazy and Cheat, off in Vanilla). Artificial parts that are worse than the natural one come off while the pawn rests in bed, drop as items you can use again, and the limb regrows. Before, a pawn with a peg leg kept it forever. Thanks to Bill Nye, The Medic Guy, for the question.
- What counts as worse: efficiency below a natural part, no other bonus of any kind, an item to drop, and a limb or sense organ (never a vital organ). That is the peg leg, wooden hand and foot, simple prosthetic leg and arm and the cochlear implant. Bionics, archotech, power claw, other Royalty, Biotech, Anomaly and Odyssey parts and parts of other mods with a bonus or anything unusual stay.
- Only for your colonists and slaves, only in bed, not drafted or downed, with a regrowth source, fed, nothing else regrowing, no surgery queued or running on that limb; one part per heal event; transhumanists and ideoligions that approve of body modification keep theirs (with "Respect the pawn's ideoligion"). A pawn that would be downed without the part keeps it.
- The Limb regrowth page lists the part types of your loaded mods that would come off.
- Profiles and saves from 2.1 get the preset default of the preset they match, so a Vanilla colony stays vanilla.

## 2.1.0 (2026-11-29)
- Needs JB Framework 1.2 or later (Steam updates it with this mod). It supplies the shared rules for what passive healing may cure.
- New Healing settings group "Diseases and parasites": a second heal lane next to the one for scars and chronic conditions. Every heal event also goes after flu, malaria, plague, wound infections, heart attacks, blood loss and similar emergencies, all of them in the same event instead of one by one (on in Better, Crazy and Cheat). Healing is quick but not guaranteed per event, unless "Cure a condition at once" is on.
- Gut worms, muscle parasites and their modded cousins are cured too (on in Better, Crazy and Cheat). Vanilla only ends them with repeated tending.
- Further switches: conditions that otherwise need surgery (fractures, strokes, paralysis, brain damage; off in Better, on in Crazy and Cheat), conditions from other mods that fit no known shape (on except in Vanilla), and overdose, food poisoning and drug side effects (only in Cheat).
- Never cured by any of this: anesthesia, drug highs, addictions and tolerances, implants and bionics, pregnancy, psylinks and neural heat, hunger and weather (malnutrition, heatstroke, hypothermia), life support and regrowing limbs. A message and the tooltip name what else was cured.
- New section "Psychic powers" (needs Royalty): while on luciferium, or with the mechanite host gene at its strength, psycasters get a psychic sensitivity bonus (negative values protect against droners), more neural heat room, faster cooling, less heat per psycast, a meditation psyfocus bonus, slower psyfocus loss, passive psyfocus per day and cheaper psycasts. Works with Vanilla Psycasts Expanded.
- Optional free psylink level (0 to 6) for a colonist who takes the pill, once, off by default. Crazy sets level 1, Cheat level 6; the gift is permanent and never taken over from an old profile.
- Better is gentle (heat limit and cooling 125 %, heat per cast 85 %, psyfocus loss 75 %, meditation +0.15); Crazy and Cheat go much further, Vanilla changes nothing.
- Profiles and saves made with 2.0 are migrated once: the new numbers follow the preset the old numbers match best, so a Vanilla colony stays vanilla and does not start curing the flu.
- Pausing or switching off the psychic section gives psychic stats, neural heat and psyfocus back to vanilla.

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
