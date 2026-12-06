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
var settings = Path.Combine(home, ".config", "PzMapWizard");
Directory.CreateDirectory(settings);
File.WriteAllText(Path.Combine(settings, "settings.json"),
    $$"""{ "GameFolder": "{{game}}", "ToolsFolder": "{{tools}}", "ProjectsFolder": "{{Path.Combine(home, "PZ Map Projects")}}" }""");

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
