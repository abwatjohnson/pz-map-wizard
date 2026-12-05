# PZ Map Wizard

A setup wizard for making Project Zomboid Build 42 maps.

It takes you from "I have Project Zomboid installed" to "WorldEd is open on a
blank Build 42 map that is already wired into a mod the game loads", without
hand-editing folders or tool settings.

It works alongside the community
[PZ Mapping Tools](https://github.com/Unjammer/PZ_Mapping_Tools) (WorldEd,
TileZed and BuildingEd). It does not replace them.

## Status

Early development. Windows first. Today it is a command line tool; the
step-by-step window comes next.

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

A typical first-time setup:

```
pzmw unpack-tiles --tiles "C:\PZMapping\Tiles"
pzmw configure --tools "C:\PZMapping\PZTools" --tiles "C:\PZMapping\Tiles"
```

## Building

Needs the .NET 8 SDK.

```
dotnet build
dotnet test
dotnet run --project src/PzMapWizard.Cli -- detect
```

## License

GPL-3.0. See [LICENSE](LICENSE).
