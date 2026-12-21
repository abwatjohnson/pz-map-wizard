# Command line (`pzmw`)

`pzmw.exe` does the same jobs as the wizard window, for people who prefer typing
commands or want to script them. Download it from the
[latest release](https://github.com/abwatjohnson/pz-map-wizard/releases/latest), next to `PzMapWizard.exe`. Run
`pzmw` with no arguments to see every command.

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
pzmw new-map --id MyTown --title "My Town" --at 100,100 [--size 2,2] [--starter-town]
             [--real-place "38.2028, -85.7620"]
```

Creates a PZWorldEd project for a new Build 42 map (in
`Documents/PZ Map Projects/<id>` unless `--project` is given) and the mod
folder the game loads it from (in `Zomboid/Workshop/<id>`), already wired
together: Generate Lots writes straight into the mod's map folder. `--at` is
the world cell of the map's top-left corner (cells are 256 squares wide; the
vanilla map covers roughly cells 0-77 across and 0-62 down). It stops if those
cells are already used by the vanilla map or another map mod on this computer.
`--starter-town` adds a road with three furnished houses, a corner shop and a
garage to the first cell, each as a BuildingEd file in the project's `buildings`
folder. A `NEXT-STEPS.txt` file in the project explains what to do next.

`--real-place` starts the map from a real place instead of grass. The position
(`lat, lon`, or a Google Maps or OpenStreetMap link) becomes the middle of the
map, at one metre per square, up to 8 x 8 cells. The wizard downloads roads,
water, woods, parks and building outlines from OpenStreetMap and writes them
as `<id>.bmp` and `<id>_veg.bmp` in the colours of WorldEd's `Rules.txt`. The
project is set up so that **File > BMP To TMX > All Cells...** in WorldEd turns
them into cell maps (with smooth edges, trees and grass) and assigns them to the
cells. Building outlines become light paved plots to put BuildingEd buildings
on, and are listed in `<id>_footprints.json` (with the building type and floors
when OpenStreetMap says) for pzagent's `pzworld.py populate`, which generates,
furnishes and places a building on each. The zombie map follows the real town (more zombies where there are more
buildings) and players start on the road nearest the middle. Map data ©
OpenStreetMap contributors; the credit is added to the mod's description.
`--osm-file <file.json>` reads a saved Overpass API answer (JSON, `out geom`)
instead of downloading, for offline use or to rebuild the same place again.

```
pzmw house --out <file.tbx> [--project <file.pzw> --cell <x,y> --at <x,y>]
```

Writes one small furnished house (two bedrooms, bathroom, living room, kitchen,
roof) as a BuildingEd file. With `--project`, it is also placed in that WorldEd
project: `--cell` is the cell inside the project (0,0 is the top-left) and
`--at` the square in that cell for the house's top-left corner.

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
