# PZ Map Wizard

A setup wizard for making Project Zomboid Build 42 maps.

It takes you from "I have Project Zomboid installed" to "WorldEd is open on a
blank Build 42 map that is already wired into a mod the game loads", without
hand-editing folders or tool settings.

It works alongside the community
[PZ Mapping Tools](https://github.com/Unjammer/PZ_Mapping_Tools) (WorldEd,
TileZed and BuildingEd). It does not replace them.

## Status

Early development. Windows first.

## The wizard window

`PzMapWizard.exe` walks through these steps on one screen:

1. **Project Zomboid** - found through Steam; change it only if you have more than one copy.
2. **Mapping tools** - pick the PZ Mapping Tools folder and a tiles folder, then
   click *Set up the tools*. It copies the game's tile pictures (a few minutes the
   first time) and points WorldEd, TileZed and BuildingEd at them.
3. **New map** - type a name, pick a free spot (or click *Find a free spot*) and a
   size, then click *Create my map*. It shows the next steps, with buttons to open
   the new map in WorldEd or its first cell in TileZed. *Open an existing map in
   WorldEd...* opens any .pzw project.
4. **Convert a Build 41 map** - pick an old map from your subscribed or installed
   mods. [PZ Reverse Mapper](https://github.com/Unjammer/PZReverseMapper) (free,
   by Alree / Unjammer) reads the old map: the wizard shows exactly what to enter
   in Reverse Mapper Studio, or runs Reverse Mapper's command-line version if you
   have it. *Finish conversion* then turns the result into a Build 42 WorldEd
   project and mod (see `pzmw convert` below for what it changes).
5. **Check before publishing** - after Generate Lots, *Check my map* looks for
   missing files, zombie amounts the game ignores, spawn points outside the map,
   cells shared with other maps, and a Workshop preview that's too big.

Downloads: every merge into `main` publishes `PzMapWizard.exe` and `pzmw.exe` to
the [latest release](../../releases/tag/latest).

The folders you pick are remembered in `%APPDATA%\PzMapWizard\settings.json`.

## Command line

```
pzmw detect
```

Finds Steam, reads its library list, and reports every Project Zomboid install
and whether it is Build 42.

```
pzmw configure --tools <PZ Mapping Tools folder> --tiles <Tiles folder> [--game <folder>] [--config <folder>]
```

Writes `settings/PZTools.ini` in the PZ Mapping Tools folder, so PZWorldEd,
TileZed and BuildingEd all start with the right Tiles, config and game folders.
Other settings in the file are kept.

```
pzmw unpack-tiles --tiles <Tiles folder> [--game <folder>] [--force]
```

Rebuilds the tile sheets the mapping tools need straight from the game's own
texture packs (`Tiles2x`, `Overlays2x`, jumbo trees and ramps) into
`<Tiles folder>/2x/<pack name>/`, the layout PZ Mapping Tools' `Tilesets.txt`
expects. On a Build 42 install this writes about 530 sheets (roughly 350 MB)
in under a minute. It is skipped when the folder was already built from the
same game files, so it only needs to run again after a game update.

```
pzmw new-map --id MyTown --title "My Town" --at 100,100 [--size 2,2]
```

Creates a PZWorldEd project for a new Build 42 map (in
`Documents/PZ Map Projects/<id>` unless `--project` is given) and the mod
folder the game loads it from (in `Zomboid/Workshop/<id>`), already wired
together: Generate Lots writes straight into the mod's map folder. `--at` is
the world cell of the map's top-left corner (cells are 256 squares wide; the
vanilla map covers roughly cells 0-77 across and 0-62 down). It stops if those
cells are already used by the vanilla map or another map mod on this computer.
A `NEXT-STEPS.txt` file in the project explains what to do next.

The mod uses the Build 42 layout: `42/mod.info`, and the map under
`common/media/maps/<id>/` with `map.info`, `spawnpoints.lua` (absolute
positions, since the game still treats `worldX`/`worldY` as old 300-square
cells), `objects.lua` and placeholder pictures.

```
pzmw old-maps
pzmw convert --map <old map folder> --project <folder> --tiles <Tiles folder> [--reverse-mapper <folder>] [--tools <folder>]
```

`old-maps` lists the Build 41 maps in your subscribed and installed mods.
`convert` turns one into a Build 42 map. First run PZ Reverse Mapper on the old
map folder with the output grid set to *Native TMX 256 x 256* and its output in
`--project` (or give `--reverse-mapper`, a folder with `PZReverseMapper.Cli.exe`,
and the wizard runs it). Then the wizard:

- compares every 8 x 8 chunk with the game's own Build 42 map and keeps only the
  chunks the old map really changed (plus any changed chunk touching one), using
  PZ Mapping Tools' Partial Chunks (`<cell>.tmx.pzchunks`). Old maps replaced
  whole 300-square cells, so this stops their copy of the Build 41 town from
  being pasted over the Build 42 one. Grass of any shade, wild trees and bushes
  don't count as changes, because Build 42 repainted the countryside;
- takes out tile sets Build 42 no longer has, and writes blank pictures into the
  Tiles folder (`2x/pzmw-blank`) for the ones the game still uses but draws
  itself (old trees, ground cover, `jumbo_tree_01`), so WorldEd can export them;
- marks the project as native-256 and points Generate Lots at a new mod in
  `Zomboid/Workshop/<id>`, with `lots=Muldraugh, KY` so the game's map shows
  around it;
- rescales zombie amounts from Build 41's 0-255 to Build 42's (divided by 10)
  and turns spawn points into absolute positions.

Maps that bring their own tile pictures can't be converted yet. A converted map
is still its author's work: keep it to yourself unless they agree to it being shared.

PZ Reverse Mapper's licence allows personal use only, so the wizard never ships
or copies it.

A typical first-time setup:

```
pzmw unpack-tiles --tiles "C:\PZMapping\Tiles"
pzmw configure --tools "C:\PZMapping\PZTools" --tiles "C:\PZMapping\Tiles"
pzmw new-map --id MyTown --title "My Town" --at 100,100
```

## Building

Needs the .NET 8 SDK.

```
dotnet build
dotnet test
dotnet run --project src/PzMapWizard.Cli -- detect
dotnet run --project src/PzMapWizard.App
```

Screenshots of the window in a few states, for design reviews (no screen needed):

```
dotnet run --project tools/Screenshots -- screenshots
```

Single-file Windows builds:

```
dotnet publish src/PzMapWizard.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
```

## License

GPL-3.0. See [LICENSE](LICENSE).
