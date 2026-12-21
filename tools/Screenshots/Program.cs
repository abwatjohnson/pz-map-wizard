using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using PzMapWizard.App;
using SkiaSharp;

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
    $$"""{ "GameFolder": "{{game}}", "ToolsFolder": "{{tools}}", "ProjectsFolder": "{{Path.Combine(home, "PZ Map Projects")}}", "ReverseMapperFolder": "{{reverseMapper}}", "CheckForUpdates": false }""");

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

// The throwaway folders live in a temp folder; pictures show them as the Windows folders a user would have.
var shownAs = new (string Real, string Shown)[]
{
    (game, @"C:\Program Files (x86)\Steam\steamapps\common\ProjectZomboid"),
    (tools, @"C:\PZ Mapping\PZ_Mapping_Tools"),
    (Path.Combine(home, "Tiles"), @"C:\PZ Mapping\Tiles"),
    (reverseMapper, @"C:\PZ Mapping\PZReverseMapper"),
    (Path.Combine(home, "PZ Map Projects"), @"C:\Users\You\Documents\PZ Map Projects"),
    (home, @"C:\Users\You"),
};

string WindowsLooking(string text)
{
    foreach (var (real, shown) in shownAs)
    {
        var at = text.IndexOf(real, StringComparison.Ordinal);
        if (at < 0) continue;
        var end = text.IndexOfAny(new[] { '"', '\n' }, at);
        if (end < 0) end = text.Length;
        var rest = text[(at + real.Length)..end].Replace('/', '\\');
        return WindowsLooking(text[..at] + shown + rest + text[end..]);
    }
    return text;
}

void Save(Window window, string name, params (int Card, string File)[] cards)
{
    Dispatcher.UIThread.RunJobs();
    // A text box's own text can't change without the wizard reacting to it, so its text is
    // hidden and the Windows-looking version is drawn over it instead.
    var covered = new List<(TextBox Box, TextPresenter Presenter, TextBlock Cover)>();
    foreach (var box in window.GetVisualDescendants().OfType<TextBox>())
    {
        if (box.Text is not { } text || WindowsLooking(text) == text) continue;
        var presenter = box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        if (presenter is null) continue;
        var at = presenter.TranslatePoint(new Point(0, 0), box)!.Value;
        var cover = new TextBlock
        {
            Text = WindowsLooking(text), FontSize = presenter.FontSize, FontFamily = presenter.FontFamily,
            Foreground = presenter.Foreground, Margin = new Thickness(at.X, at.Y, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
        };
        presenter.Opacity = 0;
        AdornerLayer.SetAdorner(box, cover);
        covered.Add((box, presenter, cover));
    }
    foreach (var block in window.GetVisualDescendants().OfType<TextBlock>())
        if (block.Inlines is not { Count: > 0 } && block.Text is { } text && WindowsLooking(text) != text) block.Text = WindowsLooking(text);
    Dispatcher.UIThread.RunJobs();

    var frame = window.CaptureRenderedFrame();
    if (frame is null) return;
    var path = Path.Combine(output, name);
    frame.Save(path);
    Console.WriteLine($"Saved {name}");

    // Single steps, cropped from the frame, for the user guide.
    if (cards.Length > 0)
    {
        var steps = window.GetVisualDescendants().OfType<StackPanel>().First(p => p.MaxWidth == 760).Children;
        using var full = SKBitmap.Decode(path);
        var scale = full.Width / window.Bounds.Width;
        foreach (var (card, file) in cards)
        {
            // A negative card number means the whole window width, from the top down to that card.
            var control = steps[Math.Abs(card) - 1];
            var top = control.TranslatePoint(new Point(0, 0), window)!.Value;
            var pad = 12;
            var rect = card > 0
                ? new SKRectI(
                    (int)(top.X * scale) - pad, (int)(top.Y * scale) - pad,
                    (int)((top.X + control.Bounds.Width) * scale) + pad, (int)((top.Y + control.Bounds.Height) * scale) + pad)
                : new SKRectI(0, 0, full.Width, (int)((top.Y + control.Bounds.Height) * scale) + 2 * pad);
            using var part = new SKBitmap();
            full.ExtractSubset(part, rect);
            using var data = SKImage.FromBitmap(part).Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(output, file), data.ToArray());
            Console.WriteLine($"Saved {file}");
        }
    }

    foreach (var (box, presenter, _) in covered)
    {
        AdornerLayer.SetAdorner(box, null);
        presenter.Opacity = 1;
    }
    Dispatcher.UIThread.RunJobs();
}

var window = new MainWindow { Width = 820, Height = 1900 };
window.Show();
Save(window, "1-start.png", (-2, "guide-window.png"), (1, "guide-1-game.png"), (2, "guide-2-tools.png"));

// The new-version banner, with a made-up newer release.
typeof(MainWindow).GetMethod("ShowUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
    .Invoke(window, new object[] { new PzMapWizard.Core.Wizard.UpdateInfo(new Version(1, 1, 0), PzMapWizard.Core.Wizard.UpdateCheck.ReleasesPage) });
Save(window, "1-update.png", (-1, "guide-update.png"));
window.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Not now")
    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

var title = window.GetVisualDescendants().OfType<TextBox>().First(t => t.Watermark?.ToString()?.Contains("For example") == true);
title.Text = "Riverbend";
// Step 3 with "Start from a real place" ticked, before the town is chosen.
window.GetVisualDescendants().OfType<CheckBox>().First(c => (c.Content as string)?.StartsWith("Start from a real place") == true).IsChecked = true;
Dispatcher.UIThread.RunJobs();
window.GetVisualDescendants().OfType<TextBox>().First(t => t.Watermark?.ToString()?.Contains("38.2028") == true).Text = "38.2028, -85.7620";
window.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Go").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
// Let the map pictures download (needs the internet; the map shows a note without it).
for (var i = 0; i < 60; i++)
{
    Thread.Sleep(100);
    Dispatcher.UIThread.RunJobs();
}
Save(window, "2-real-place.png", (3, "guide-3-real-place.png"));
window.GetVisualDescendants().OfType<CheckBox>().First(c => (c.Content as string)?.StartsWith("Start from a real place") == true).IsChecked = false;
window.GetVisualDescendants().OfType<CheckBox>().First(c => (c.Content as string)?.StartsWith("Start with a small town") == true).IsChecked = true;
Dispatcher.UIThread.RunJobs();
var create = window.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Create my map");
create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
Save(window, "2-created.png", (3, "guide-3-new-map.png"));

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
Save(window, "3-convert.png", (4, "guide-4-convert.png"));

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
Click("Prepare for upload");
Save(window, "6-workshop-ready.png", (5, "guide-5-workshop.png"));
