# Luciferium Overhaul

A RimWorld mod that puts every number of Luciferium into one settings window: mood, pain and body buffs, how long a dose lasts,
withdrawal, healing of scars and chronic illness (since 2.1 also diseases, parasites and emergencies), limb regrowth, age reversal and
(with Royalty) psychic powers: neural heat, psyfocus and an optional free psylink, with the presets Vanilla, Better Luciferium (default),
Crazy and Cheat. With Biotech it adds five mechanite genes and the Luciferian xenotype, with Ideology the issue Luciferium with three
precepts. It replaces Better Luciferium, Luci Heals More and Luciferium Mood Boost.

Built and tested on RimWorld 1.7. The 1.6 build is best effort and untested (same 2.x source, compiled against the 1.6 reference
assemblies, never run in a 1.6 game).

- Steam Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3819558420
- Source: https://github.com/jb-rimworld/luciferium-overhaul
- Needs (1.7 and 1.6): Harmony and JB Framework 1.2 or later (`juliusberger.jbframework`, API level 3: `KitHealth`). When JB Framework is missing, the game offers to install it and restarts once; until then this mod stays switched off.
- Licence: MIT (see `LICENSE`).

## Limb regrowth and artificial parts
Question from Steam: does regrowth rebuild bionic or archotech limbs that were blown off, or does it grow a plain limb? A plain limb.
Vanilla destroys a bionic that is shot off and leaves an ordinary missing part, and that part regrows as flesh. A bionic or archotech limb
that is still attached is never touched.

Since 2.2 the setting "Inferior prosthetics come off and the limb regrows" (Limb regrowth, on in Better, Crazy and Cheat, off in Vanilla)
also takes off artificial parts that are WORSE than the natural one. A part qualifies only if all of this holds, and anything unknown or
unusual counts as "keep":
- plain added part with efficiency below 100 % (a natural part is 100 %), not marked better than natural, not a good weapon, and an item
  to drop (so a denture, which has none, stays); no ability, no stat or capacity bonus in any stage, no other effect; the only comp allowed
  is the prosthetic arm's fist, which is no better than a natural one;
- it sits on a limb or a sense organ, never on a vital organ (a simple prosthetic heart stays: a missing heart kills);
- nothing else on that part would be wiped, and the pawn would neither die nor be downed without it.

In vanilla and DLC that is the peg leg, wooden hand, wooden foot, simple prosthetic leg and arm and the cochlear implant. Bionics, archotech,
power claw and the other Royalty weapons parts, Biotech detoxifiers, Anomaly and Odyssey ghoul parts and mutations all stay. Parts from other
mods are judged by the same numbers; the list of what would come off with your mods loaded is on the Limb regrowth settings page.

It happens only while the pawn lies in a bed (not drafted, not downed), has a regrowth source (luciferium or the regeneration gene), is not
hungry, has no limb regrowing and no other missing part that may regrow first, is no transhumanist, and (with "Respect the pawn's
ideoligion" on) belongs to an ideoligion that does not approve of body modification. One part per heal event. The part drops as an
ordinary item next to the bed and can be installed again; the limb grows back through the normal regrowth.

## Layout
- `Common/` content for 1.6 and 1.7 (Defs, Patches, Languages, Textures); `Common/Biotech` and `Common/Ideology` load only with that DLC
  (`LoadFolders.xml`), so their German DefInjected never errors without the DLC.
- Every content folder loads only with JB Framework active (`IfModActive`, DLC folders `IfModActiveAll` framework + DLC). Without the
  framework only `Guard/` loads: `Guard/<version>/Assemblies/LuciferiumOverhaul.Guard.dll` (built by JB Framework's `build/JBGuard.props`,
  references only the game) and its English/German texts; it opens the framework's "one more mod needed" window. Generated: do not edit,
  rebuild with `jbmod LuciferiumOverhaul build`.
- `1.7/Assemblies/LuciferiumOverhaul.dll` built from `Source/LuciferiumOverhaul` (no Harmony patches of its own).
- `1.6/Assemblies/LuciferiumOverhaul.dll` built from the same source for 1.6 (net472, Krafs.Rimworld.Ref 1.6.4871, no `#if` shims;
  compile-only). The frozen 1.x state of 24.11.2026 (`1.6/Root`, `Source/Frozen16.sha256`) was removed on 25.11.2026; git keeps it.

## Build and test
```
export PATH="$HOME/.dotnet:$PATH"
../JBFramework/tools/jbmod LuciferiumOverhaul build              # 1.7 into 1.7/Assemblies, then 1.6 (compile-only)
../JBFramework/tools/jbmod LuciferiumOverhaul test all            # every suite in the real game (offscreen, muted)
../JBFramework/tools/jbmod LuciferiumOverhaul saveload lo_sl --build lo.saveprep --load lo.savecheck
../JBFramework/tools/jbmod LuciferiumOverhaul removal lo_sl       # load that save without the mod
../JBFramework/tools/jbmod LuciferiumOverhaul noframework          # without the framework: only the guard loads, one window, no red error
../JBFramework/tools/jbmod LuciferiumOverhaul release --dry
```
Suites live in `Source/LuciferiumOverhaul/Tests` and are compiled only in test builds (`JB_TESTS`). Explicit ones: `lo.genes.life`,
`lo.play5`, `lo.saveprep`, `lo.savecheck`, `lo.saveprep.removal`.

## Removing the mod from a running save
Mod settings → Luciferium Overhaul: press "Prepare for removal" on the pages Limb regrowth, Mechanite genes and Precepts, save, then remove
the mod. Settings live in the JB Framework's save component as plain values; the mod has no game or map component of its own.

<!-- github-only:start · shown on GitHub only; the release tools strip this block from the Workshop package -->
## Support

[![Like the mods? Feed the modder.](https://mods.jberger.de/kofi.png)](https://ko-fi.com/jbmods)

The mods are free and stay free. The tip jar is optional: [ko-fi.com/jbmods](https://ko-fi.com/jbmods). Missing a feature or a whole mod? [Commissions are open](https://ko-fi.com/jbmods/commissions), and whatever gets built is released for everyone.
<!-- github-only:end -->
