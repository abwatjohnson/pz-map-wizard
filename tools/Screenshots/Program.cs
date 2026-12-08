using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PzMapWizard.App;

// Renders the wizard in a few states for design review.
// Usage: dotnet run -- <output folder>
var output = Path.GetFullPath(args.Length > 0 ? args[0] : "screenshots");
Directory.CreateDirectory(output);

// A throwaway home with a fake Build 42 game and tools, so steps can show their "done" states.
var home = Path.Combine(Path.GetTempPath(), "pzmw-shots");
if (Directory.Exists(home)) Directory.Delete(home, true);
var game = Path.Combine(home, "ProjectZomboid");
Directory.CreateDirectory(Path.Combine(game, "media", "texturepacks"));
File.WriteAllText(Path.Combine(game, "media", "newtiledefinitions.tiles"), "x");
File.WriteAllBytes(Path.Combine(game, "media", "texturepacks", "Tiles2x.pack"),
    Encoding.ASCII.GetBytes("PZPK").Concat(BitConverter.GetBytes(1)).Concat(new byte[8]).ToArray());
var tools = Path.Combine(home, "PZTools");
Directory.CreateDirectory(Path.Combine(tools, "bin"));
File.WriteAllText(Path.Combine(tools, "bin", "PZWorldEd.exe"), "");
File.WriteAllText(Path.Combine(tools, "bin", "TileZed.exe"), "");
Environment.SetEnvironmentVariable("HOME", home);
Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(home, ".config"));
// An old Build 41 map in Zomboid/mods, and Reverse Mapper Studio, for the convert step.
var oldMod = Path.Combine(home, "Zomboid", "mods", "Riverboat");
var oldMap = Path.Combine(oldMod, "media", "maps", "Riverboat");
Directory.CreateDirectory(oldMap);
File.WriteAllText(Path.Combine(oldMod, "mod.info"), "name=Louisville Riverboat\nid=Louisville_Riverboat\nauthor=Erika\n");
File.WriteAllBytes(Path.Combine(oldMap, "43_3.lotheader"), new byte[16]);
var reverseMapper = Path.Combine(home, "PZReverseMapper");
Directory.CreateDirectory(reverseMapper);
File.WriteAllText(Path.Combine(reverseMapper, "PZReverseMapper.exe"), "");
var settings = Path.Combine(home, ".config", "PzMapWizard");
Directory.CreateDirectory(settings);
File.WriteAllText(Path.Combine(settings, "settings.json"),
    $$"""{ "GameFolder": "{{game}}", "ToolsFolder": "{{tools}}", "ProjectsFolder": "{{Path.Combine(home, "PZ Map Projects")}}", "ReverseMapperFolder": "{{reverseMapper}}" }""");

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

void Save(Window window, string name)
{
    Dispatcher.UIThread.RunJobs();
    window.CaptureRenderedFrame()?.Save(Path.Combine(output, name));
    Console.WriteLine($"Saved {name}");
}

var window = new MainWindow { Width = 820, Height = 1900 };
window.Show();
Save(window, "1-start.png");

var title = window.GetVisualDescendants().OfType<TextBox>().First(t => t.Watermark?.ToString()?.Contains("For example") == true);
title.Text = "Riverbend";
Dispatcher.UIThread.RunJobs();
var create = window.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Create my map");
create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
Save(window, "2-created.png");

window.Height = 2700;
// Step 4: an old map chosen, showing what to enter in Reverse Mapper Studio.
var oldMaps = window.GetVisualDescendants().OfType<ComboBox>().First();
for (var i = 0; i < 50 && oldMaps.ItemCount == 0; i++)
{
    Thread.Sleep(100);
    Dispatcher.UIThread.RunJobs();
}
oldMaps.SelectedIndex = 0;
Dispatcher.UIThread.RunJobs();
Save(window, "3-convert.png");

// Step 4 finished, with a made-up result, to review the summary.
var map = PzMapWizard.Core.Conversion.OldMaps.FromFolder(oldMap)!;
var options = new PzMapWizard.Core.Conversion.ConversionOptions(map, "LouisvilleRiverboat_B42", "Louisville Riverboat (Build 42)",
    Path.Combine(home, "PZ Map Projects", "LouisvilleRiverboat_B42"), Path.Combine(home, "Zomboid", "Workshop"),
    PzMapWizard.Core.Game.GameInstall.TryOpen(game)!, Path.Combine(home, "Tiles"));
var selection = new PzMapWizard.Core.Conversion.ChunkSelection(Enumerable.Range(0, 24).ToList(), 440, 3, true);
var result = new PzMapWizard.Core.Conversion.ConversionResult("project.pzw", "mod", "map",
    new[] { new PzMapWizard.Core.Conversion.ConvertedCell(50, 4, "50_4.tmx", selection, 0) },
    Array.Empty<string>(), new[] { "vegetation_trees_01" }, 6, 9);
typeof(MainWindow).GetMethod("ShowConversion", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
    .Invoke(window, new object[] { options, result });
var panel = (Border)typeof(MainWindow).GetField("_convertPanel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window)!;
panel.IsVisible = true;
Save(window, "4-converted.png");

// Step 5: Riverbend after Generate Lots (stand-in files), checked, then prepared.
var riverbend = Path.Combine(home, "Zomboid", "Workshop", "Riverbend", "Contents", "mods", "Riverbend", "common", "media", "maps", "Riverbend");
var cell = File.ReadAllText(Path.Combine(riverbend, "spawnpoints.lua"));
var pos = System.Text.RegularExpressions.Regex.Match(cell, @"posX = (\d+), posY = (\d+)");
var (cx, cy) = (int.Parse(pos.Groups[1].Value) / 256, int.Parse(pos.Groups[2].Value) / 256);
var header = new byte[100 + 1024];
Array.Fill(header, (byte)3, 100, 1024);
File.WriteAllBytes(Path.Combine(riverbend, $"{cx}_{cy}.lotheader"), header);
File.WriteAllBytes(Path.Combine(riverbend, $"world_{cx}_{cy}.lotpack"), new byte[8]);
File.WriteAllBytes(Path.Combine(riverbend, $"chunkdata_{cx}_{cy}.bin"), new byte[8]);

void Click(string text)
{
    var button = window.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == text);
    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    for (var i = 0; i < 40; i++)
    {
        Thread.Sleep(100);
        Dispatcher.UIThread.RunJobs();
    }
}

window.Height = 3300;
Click("Check my map");
Save(window, "5-workshop-checked.png");

// The same step showing what the inside-the-map checks look like when they find something.
{
    var plan = PzMapWizard.Core.Projects.WorkshopPrep.Plan(
        Path.Combine(home, "Zomboid", "Workshop", "Riverbend"), PzMapWizard.Core.Projects.WorkshopPrep.DefaultWorkshopFolder());
    var results = (StackPanel)typeof(MainWindow).GetField("_checkResults", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window)!;
    results.Children.Clear();
    PzMapWizard.Core.Projects.MapFinding F(PzMapWizard.Core.Projects.FindingLevel l, string m, bool inside = true) => new(l, m, inside);
    var ok = PzMapWizard.Core.Projects.FindingLevel.Ok;
    var bad = PzMapWizard.Core.Projects.FindingLevel.Problem;
    var warn = PzMapWizard.Core.Projects.FindingLevel.Warning;
    var sample = new List<PzMapWizard.Core.Projects.MapFinding>
    {
        F(ok, "Map Riverbend: map.info is fine.", false),
        F(ok, "Map Riverbend: map files found for 1 cell.", false),
        F(ok, "Map Riverbend: zombie amounts look right.", false),
        F(ok, "Map Riverbend: 1 spawn point is inside the map.", false),
        F(ok, "Map Riverbend: every tile it uses is one the game has."),
        F(bad, "Map Riverbend: 1 door is blocked by furniture or another solid object right in front of it: in cell 112,10 at 121,114."),
        F(bad, "Map Riverbend: 1 room has no way in from outside: the cornerstorestorage in cell 112,10 at 121,112. Check for a missing door, or a door with a wall or furniture behind it."),
        F(warn, "Map Riverbend: 1 room can only be reached by climbing through a window: the bathroom in cell 112,10 at 103,111. That's fine if you meant it."),
        F(ok, "Map Riverbend: spawn points are on clear floor."),
    };
    typeof(MainWindow).GetMethod("ShowPlan", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
        .Invoke(window, new object[] { plan, sample });
    Dispatcher.UIThread.RunJobs();
    Save(window, "5b-workshop-inside-map.png");
}
Click("Prepare for upload");
Save(window, "6-workshop-ready.png");
