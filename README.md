# Luciferium Overhaul

A RimWorld mod that puts every number of Luciferium into one settings window: mood, pain and body buffs, how long a dose lasts,
withdrawal, healing of scars and chronic illness, limb regrowth and age reversal, with the presets Vanilla, Better Luciferium (default),
Crazy and Cheat. With Biotech it adds five mechanite genes and the Luciferian xenotype, with Ideology the issue Luciferium with three
precepts. It replaces Better Luciferium, Luci Heals More and Luciferium Mood Boost.

Built and tested on RimWorld 1.7. The 1.6 build is best effort and untested (1.6 keeps the previous version 1.x).

- Steam Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3819558420
- Source: https://github.com/jb-rimworld/luciferium-overhaul
- Needs on 1.7: Harmony and JB Framework (`juliusberger.jbframework`).
- Licence: MIT (see `LICENSE`).

## Layout
- `Common/` content for 1.7+ (Defs, Patches, Languages, Textures); `Common/Biotech` and `Common/Ideology` load only with that DLC
  (`LoadFolders.xml`), so their German DefInjected never errors without the DLC.
- `1.7/Assemblies/LuciferiumOverhaul.dll` built from `Source/LuciferiumOverhaul` (no Harmony patches of its own).
- `1.6/Root` + `1.6/` frozen 1.x state of 24.11.2026 (checksums in `Source/Frozen16.sha256`). Do not edit.

## Build and test
```
export PATH="$HOME/.dotnet:$PATH"
../JBFramework/tools/jbmod LuciferiumOverhaul build              # 1.7 into 1.7/Assemblies (1.6 frozen, not rebuilt)
../JBFramework/tools/jbmod LuciferiumOverhaul test all            # every suite in the real game (offscreen, muted)
../JBFramework/tools/jbmod LuciferiumOverhaul saveload lo_sl --build lo.saveprep --load lo.savecheck
../JBFramework/tools/jbmod LuciferiumOverhaul removal lo_sl       # load that save without the mod
../JBFramework/tools/jbmod LuciferiumOverhaul release --dry
```
Suites live in `Source/LuciferiumOverhaul/Tests` and are compiled only in test builds (`JB_TESTS`). Explicit ones: `lo.genes.life`,
`lo.play5`, `lo.saveprep`, `lo.savecheck`, `lo.saveprep.removal`.

## Removing the mod from a running save
Mod settings → Luciferium Overhaul: press "Prepare for removal" on the pages Limb regrowth, Mechanite genes and Precepts, save, then remove
the mod. Settings live in the JB Framework's save component as plain values; the mod has no game or map component of its own.
