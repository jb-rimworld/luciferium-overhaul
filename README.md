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
