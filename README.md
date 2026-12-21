# PZ Map Wizard

A free Windows helper for making your own **Project Zomboid Build 42** maps.

It takes you from "I have Project Zomboid installed" to "WorldEd is open on a
blank map that the game already loads", without hand-editing folders or tool
settings. It can also bring an old Build 41 map over to Build 42, and gets your
finished map ready for the Steam Workshop.

The wizard works alongside the community
[PZ Mapping Tools](https://github.com/Unjammer/PZ_Mapping_Tools) (WorldEd,
TileZed and BuildingEd). It doesn't replace them: you still build the map in
those tools, the wizard just does the fiddly setup around them.

![The wizard window](docs/images/guide-window.png)

## Download

1. Go to the [latest release](https://github.com/abwatjohnson/pz-map-wizard/releases/latest).
2. Download **PzMapWizard.exe**.
3. Double-click it. There's nothing to install, and it doesn't need .NET or anything else.

If Windows shows a blue "Windows protected your PC" box, see
[below](#windows-says-it-protected-your-pc).

### What you need

- Windows 10 or 11, 64-bit.
- Project Zomboid **Build 42** from Steam.
- The [PZ Mapping Tools](https://github.com/Unjammer/PZ_Mapping_Tools),
  unzipped anywhere (for example `C:\PZ Mapping\PZ_Mapping_Tools`).
- To convert a Build 41 map only:
  [PZ Reverse Mapper](https://github.com/Unjammer/PZReverseMapper), unzipped anywhere.

## How to use it

The window is one page of steps, top to bottom. Each step gets a green tick when
it's done. You only need steps 1 to 3 to start a new map.

### 1. Project Zomboid

![Step 1](docs/images/guide-1-game.png)

The wizard finds the game through Steam. Only change this if you have more than
one copy installed.

### 2. Mapping tools

![Step 2](docs/images/guide-2-tools.png)

Pick the PZ Mapping Tools folder (the one with `PZWorldEd.exe` in it) and an
empty folder for tile pictures, then click **Set up the tools**. The wizard copies
the game's tile pictures out for the tools to use (a few minutes, and about
350 MB, the first time) and points WorldEd, TileZed and BuildingEd at them.

Run this again after a big game update, so the tools see any new tiles.

### 3. New map

![Step 3](docs/images/guide-3-new-map.png)

Type a name for your map, pick where it sits in the game world (or click
**Find a free spot**) and how big it is, then click **Create my map**.

Tick **Start with a small town** to get a head start: the first cell gets a road
with three furnished houses, a corner shop and a garage. Each building is an
ordinary BuildingEd file in the project's `buildings` folder, so you can change
or delete any of them. Leave it unticked to start with plain grass.

Tick **Start from a real place** to build on a real town instead. A map
appears with your cell grid over it: search for a town or address (or paste a
position or a Google Maps or OpenStreetMap link), then drag the map until the
grid covers what you want. The size boxes change the grid, up to 8 x 8 cells,
at one metre per square. The wizard downloads the roads, water, woods, parks
and building outlines from OpenStreetMap and draws them in the picture format
WorldEd reads. In WorldEd, choose **File > BMP To TMX > All Cells...** once and
WorldEd turns it into cell maps, with smooth edges, trees and grass. Real
buildings show as light paved plots for you to put BuildingEd buildings on. The
zombies follow the town (more where there are more buildings) and players start
on the road nearest the middle. Map data © OpenStreetMap contributors; the wizard
adds that credit to your mod's description.

![Start from a real place](docs/images/guide-3-real-place.png)

Maps are made of cells, 256 by 256 squares each. Your map sits beside the main
map, so it mustn't overlap it or any other map mod you have installed; the wizard
checks that for you.

When it's done, the green box lists what to do next, with buttons to open the
map in WorldEd or paint its first cell in TileZed. To try your map in the game,
run **File > Generate Lots** in WorldEd, then start Project Zomboid and start a
new game. Tick your map's mod in that game's own mod list, then pick the map.

**Open an existing map in WorldEd...** opens any map project you made earlier.

### 4. Convert a Build 41 map (optional)

![Step 4](docs/images/guide-4-convert.png)

Pick an old map from the mods you're subscribed to or have installed, and give
the Build 42 version a name. The free PZ Reverse Mapper reads the old map: the
wizard shows exactly what to type into it, with **Copy** buttons. When Reverse
Mapper says *Export finished*, come back and click **Finish conversion**.

The wizard keeps only the parts the old map actually changed, so the game's own
Build 42 world shows around it instead of an old Build 41 copy. It also updates
zombie amounts and spawn points to Build 42's rules.

A converted map is still its author's work. Keep it to yourself unless they
agree to it being shared.

### 5. Prepare for Workshop

![Step 5](docs/images/guide-5-workshop.png)

When your map is finished and Generate Lots has run, choose it and click
**Check my map**. The wizard looks for missing files, zombie amounts the game
ignores, spawn points outside the map, cells shared with other maps, and
Workshop picture problems. **Prepare for upload** fixes what it can and puts the
map in your `Zomboid\Workshop` folder. You then upload it from the game's own
**Workshop** menu, following the steps the wizard shows.

## Known limits

- **Windows only.** The PZ Mapping Tools are Windows-only too.
- **Build 42 only.** New maps are made for Build 42. Build 41 maps can be
  converted, but the wizard doesn't make maps for Build 41.
- **Maps with their own tile pictures can't be converted yet.** If an old map
  brings custom tile packs, step 4 can't convert it.
- **The wizard doesn't build the map for you.** Apart from the optional starter
  town, the buildings, roads and scenery are made in WorldEd, TileZed and BuildingEd.
- **PZ Reverse Mapper is a separate download.** Its licence allows personal use
  only, so the wizard never includes or copies it.

## Windows says it protected your PC

The first time you run the wizard, Windows may show a blue box saying
*"Windows protected your PC"* or *"unknown publisher"*. This happens because the
wizard isn't signed with a paid code-signing certificate, which costs a few hundred
pounds a year. It doesn't mean anything is wrong with the file.

To run it anyway, click **More info**, then **Run anyway**. Windows remembers
that choice for this copy.

Some antivirus programs are also wary of new, unsigned programs, especially
single-file ones like this. If yours blocks it:

- Check you downloaded it from this project's
  [releases page](https://github.com/abwatjohnson/pz-map-wizard/releases), not a re-upload.
- The full source code is here, and every release is built by GitHub from that
  source (see the *Windows build* workflow), so you can see exactly what's in it,
  or [build it yourself](docs/building.md).
- You can report it to your antivirus as a false positive, and please
  [open an issue](https://github.com/abwatjohnson/pz-map-wizard/issues) so others know.

## Updates

![The new version message](docs/images/guide-update.png)

When the wizard starts, it asks GitHub whether a newer version is out, and if so
shows a message with a **Download** button. That's one anonymous request for the
public release list: nothing about you, your computer or your maps is sent.
**Skip this version** stops it reminding you about that version.

To turn the check off completely, close the wizard, open
`%APPDATA%\PzMapWizard\settings.json` in Notepad and change
`"CheckForUpdates": true` to `"CheckForUpdates": false`.

## Your files and settings

The wizard remembers the folders you picked in
`%APPDATA%\PzMapWizard\settings.json`. Your map projects go in
`Documents\PZ Map Projects` (unless you pick another folder), and the mods the
game loads go in `Zomboid\Workshop`.

To remove the wizard, delete `PzMapWizard.exe` and the
`%APPDATA%\PzMapWizard` folder. Your maps are left alone.

## Help and feedback

Found a bug, or something confusing? Please
[open an issue](https://github.com/abwatjohnson/pz-map-wizard/issues) and say
which step you were on and what the wizard showed.

## More

- [Command line (`pzmw`)](docs/command-line.md): the same jobs as commands, for
  scripting or for people who prefer typing.
- [Building from source and making releases](docs/building.md).

## Credits

- [PZ Mapping Tools](https://github.com/Unjammer/PZ_Mapping_Tools) by Alree / Unjammer,
  based on The Indie Stone's original tools.
- [PZ Reverse Mapper](https://github.com/Unjammer/PZReverseMapper) by Alree / Unjammer.

PZ Map Wizard is a fan project. It isn't made or endorsed by The Indie Stone.
Project Zomboid is a trademark of The Indie Stone.

## Licence

GPL-3.0. See [LICENSE](LICENSE). You can use, share and change the wizard
freely; if you share a changed version, you share its source under the same licence.
