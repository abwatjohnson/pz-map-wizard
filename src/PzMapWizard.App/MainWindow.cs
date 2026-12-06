using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using PzMapWizard.Core.Game;
using PzMapWizard.Core.Packs;
using PzMapWizard.Core.Projects;
using PzMapWizard.Core.PzTools;
using PzMapWizard.Core.Wizard;

namespace PzMapWizard.App;

/// <summary>
/// One window, three steps: find the game, set up the mapping tools, create a map.
/// All the real work is in PzMapWizard.Core; this only collects choices and shows results.
/// </summary>
public sealed class MainWindow : Window
{
    private static readonly IBrush Good = Brush(0x2F, 0x6B, 0x2B);
    private static readonly IBrush Bad = Brush(0xB3, 0x36, 0x2C);
    private static readonly IBrush Warn = Brush(0x9A, 0x62, 0x00);
    private static readonly IBrush Muted = Brush(0x5F, 0x63, 0x5B);
    private static readonly IBrush Ink = Brush(0x1E, 0x21, 0x1C);
    private static readonly IBrush Page = Brush(0xF3, 0xF2, 0xEE);
    private static readonly IBrush Line = Brush(0xE2, 0xE0, 0xD8);
    private static readonly IBrush HeaderBack = Brush(0x22, 0x2B, 0x20);
    private static readonly IBrush SuccessBack = Brush(0xEC, 0xF4, 0xE8);
    private static readonly IBrush SuccessLine = Brush(0xBF, 0xD8, 0xB6);

    private readonly WizardSettings _settings = WizardSettings.Load();

    private readonly TextBox _gameBox = PathBox("Project Zomboid folder");
    private readonly TextBlock _gameStatus = Status();
    private readonly TextBox _toolsBox = PathBox("PZ Mapping Tools folder (the one with PZWorldEd.exe)");
    private readonly TextBox _tilesBox = PathBox("Folder for tile pictures");
    private readonly TextBlock _toolsStatus = Status();
    private readonly Button _setupButton = new() { Content = "Set up the tools" };
    private readonly ProgressBar _progress = new() { IsIndeterminate = true, IsVisible = false, Height = 6 };

    private readonly TextBox _titleBox = new() { Watermark = "For example: My Town" };
    private readonly TextBox _idBox = new() { Watermark = "Filled in for you" };
    private readonly NumericUpDown _xBox = Number(0, 1000, 100, spinner: false);
    private readonly NumericUpDown _yBox = Number(0, 1000, 0, spinner: false);
    private readonly NumericUpDown _widthBox = Number(1, NewMapCreator.MaxCellsPerSide, 1);
    private readonly NumericUpDown _heightBox = Number(1, NewMapCreator.MaxCellsPerSide, 1);
    private readonly TextBox _projectsBox = PathBox("Where map projects are kept");
    private readonly TextBlock _mapStatus = Status();
    private readonly Button _createButton = new() { Content = "Create my map" };
    private readonly Button _openFolderButton = new() { Content = "Open project folder", IsVisible = false };
    private readonly Button _worldEdButton = new() { Content = "Open in WorldEd", IsVisible = false };
    private readonly Button _tileZedButton = new() { Content = "Paint in TileZed", IsVisible = false };
    private readonly Button _openExistingButton = new() { Content = "Open an existing map in WorldEd..." };
    private readonly StackPanel _nextSteps = new() { Spacing = 6 };
    private readonly Border _successPanel = new() { IsVisible = false };
    private readonly Dictionary<int, Border> _badges = new();

    private readonly TextBox _checkBox = PathBox("Your map's folder in Zomboid\\Workshop");
    private readonly Button _checkButton = new() { Content = "Check my map" };
    private readonly StackPanel _checkResults = new() { Spacing = 4 };

    private bool _idEdited;
    private string? _lastProjectFolder;
    private string? _lastProjectFile;
    private string? _lastFirstCellMap;

    public MainWindow()
    {
        Title = "PZ Map Wizard";
        Width = 840;
        Height = 900;
        MinWidth = 620;

        _gameBox.Text = _settings.GameFolder ?? GameLocator.FindInstalls().FirstOrDefault()?.RootPath ?? "";
        _toolsBox.Text = _settings.ToolsFolder ?? "";
        _tilesBox.Text = _settings.TilesFolder ?? "";
        _projectsBox.Text = _settings.ProjectsFolder ?? DefaultProjectsFolder();

        _gameBox.TextChanged += (_, _) => CheckGame();
        _toolsBox.TextChanged += (_, _) => { SuggestTilesFolder(); CheckTools(); };
        _tilesBox.TextChanged += (_, _) => CheckTools();
        _titleBox.TextChanged += (_, _) => { if (!_idEdited) _idBox.Text = MapPlacement.IdFromTitle(_titleBox.Text ?? ""); };
        _idBox.KeyDown += (_, _) => _idEdited = true;
        _setupButton.Click += async (_, _) => await SetUpToolsAsync();
        _createButton.Click += (_, _) => CreateMap();
        _openFolderButton.Click += (_, _) => OpenFolder(_lastProjectFolder);
        _worldEdButton.Click += (_, _) => Launch(_lastProjectFile, ToolLauncher.OpenInWorldEd, "WorldEd");
        _tileZedButton.Click += (_, _) => Launch(_lastFirstCellMap, ToolLauncher.OpenInTileZed, "TileZed");
        _openExistingButton.Click += async (_, _) => await OpenExistingAsync();
        _checkButton.Click += async (_, _) => await CheckMapAsync();

        var suggest = new Button { Content = "Find a free spot" };
        suggest.Click += (_, _) => SuggestSpot();
        _setupButton.Classes.Add("accent");
        _createButton.Classes.Add("accent");
        _checkButton.Classes.Add("accent");
        _worldEdButton.Classes.Add("accent");
        _worldEdButton.IsVisible = _tileZedButton.IsVisible = _openFolderButton.IsVisible = true;

        _successPanel.Child = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                _nextSteps,
                Buttons(_worldEdButton, _tileZedButton, _openFolderButton),
            },
        };
        _successPanel.Background = SuccessBack;
        _successPanel.BorderBrush = SuccessLine;
        _successPanel.BorderThickness = new Thickness(1);
        _successPanel.CornerRadius = new CornerRadius(8);
        _successPanel.Padding = new Thickness(16);
        _successPanel.Margin = new Thickness(0, 6, 0, 0);

        Background = Page;
        Content = new DockPanel
        {
            Children =
            {
                Header(),
                new ScrollViewer
                {
                    Content = new StackPanel
                    {
                        Margin = new Thickness(28, 24, 28, 32),
                        MaxWidth = 760,
                        Spacing = 18,
                        Children =
                        {
                            Card(1, "Project Zomboid",
                                "The wizard looks for the game through Steam. You only need to change this if you have more than one copy.",
                                Field("Game folder", Row(_gameBox, BrowseButton(_gameBox, "Choose your Project Zomboid folder"))),
                                _gameStatus),
                            Card(2, "Mapping tools",
                                "Point the wizard at the PZ Mapping Tools. It copies the game's tile pictures for the tools to use (a few minutes the first time) and sets the tools up to find them.",
                                Field("Mapping tools folder", Row(_toolsBox, BrowseButton(_toolsBox, "Choose the PZ Mapping Tools folder"))),
                                Field("Tiles folder", Row(_tilesBox, BrowseButton(_tilesBox, "Choose a folder for tile pictures"))),
                                Buttons(_setupButton),
                                _progress,
                                _toolsStatus),
                            Card(3, "New map",
                                "Your map is made of cells, each 256 by 256 squares. It sits beside the main map in the game world, so it must not overlap it or any other map mod.",
                                Columns(Field("Map name", _titleBox), Field("Folder name", _idBox)),
                                Columns(
                                    Field("Position in the world (cell X, Y)", Buttons(_xBox, _yBox, suggest)),
                                    Field("Size (cells wide, tall)", Buttons(_widthBox, _heightBox)),
                                    3, 2),
                                Field("Projects folder", Row(_projectsBox, BrowseButton(_projectsBox, "Choose where to keep map projects"))),
                                Buttons(_createButton, _openExistingButton),
                                _mapStatus,
                                _successPanel),
                            Card(4, "Check before publishing",
                                "After Generate Lots, check your map for common problems before you share it on the Workshop.",
                                Field("Your map's Workshop folder", Row(_checkBox, BrowseButton(_checkBox, "Choose your map's folder in Zomboid\\Workshop"))),
                                Buttons(_checkButton),
                                _checkResults),
                        },
                    },
                },
            },
        };

        CheckGame();
        CheckTools();
    }

    // ---- Step 1 ----

    private GameInstall? Game => string.IsNullOrWhiteSpace(_gameBox.Text) ? null : GameInstall.TryOpen(_gameBox.Text.Trim());

    private void CheckGame()
    {
        var game = Game;
        if (string.IsNullOrWhiteSpace(_gameBox.Text))
            Show(_gameStatus, false, "Couldn't find Project Zomboid through Steam. Click Browse and choose the game's folder.");
        else if (game is null)
            Show(_gameStatus, false, "That folder isn't a Project Zomboid install.");
        else if (game.Build != GameBuild.Build42)
            Show(_gameStatus, false, "This looks like an older version of the game. The wizard is made for Build 42.");
        else
            Show(_gameStatus, true, "Project Zomboid Build 42 found.");
        SetDone(1, game is not null && game.Build == GameBuild.Build42);
    }

    // ---- Step 2 ----

    private PzToolsInstall? Tools => string.IsNullOrWhiteSpace(_toolsBox.Text) ? null : PzToolsInstall.TryOpen(_toolsBox.Text.Trim());

    private void SuggestTilesFolder()
    {
        var tools = Tools;
        if (tools is null || !string.IsNullOrWhiteSpace(_tilesBox.Text))
            return;
        var configured = PzToolsSettings.Read(tools).TilesDirectory;
        _tilesBox.Text = !string.IsNullOrWhiteSpace(configured)
            ? configured.Replace('/', Path.DirectorySeparatorChar)
            : Path.Combine(Path.GetDirectoryName(tools.RootPath) ?? tools.RootPath, "Tiles");
    }

    private void CheckTools()
    {
        var tools = Tools;
        var game = Game;
        if (string.IsNullOrWhiteSpace(_toolsBox.Text))
        {
            Show(_toolsStatus, null, "Choose the folder you unzipped the PZ Mapping Tools into.");
            SetDone(2, false);
            return;
        }
        if (tools is null)
        {
            Show(_toolsStatus, false, "No PZWorldEd, TileZed or BuildingEd found in that folder.");
            SetDone(2, false);
            return;
        }
        var tiles = _tilesBox.Text?.Trim() ?? "";
        var unpacked = game is not null && tiles.Length > 0 && TileUnpacker.IsUpToDate(game, tiles);
        var configured = PzToolsSettings.Read(tools);
        var pointsHere = tiles.Length > 0 && configured.TilesDirectory is not null
            && SamePath(configured.TilesDirectory, tiles)
            && game is not null && configured.GameDirectory is not null && SamePath(configured.GameDirectory, game.RootPath);
        if (unpacked && pointsHere)
            Show(_toolsStatus, true, "The tools are set up. You can go straight to step 3.");
        else if (unpacked)
            Show(_toolsStatus, null, "Tile pictures are ready. Click Set up the tools to point the tools at them.");
        else
            Show(_toolsStatus, null, "Click Set up the tools when you're ready.");
        SetDone(2, unpacked && pointsHere);
    }

    private async Task SetUpToolsAsync()
    {
        var game = Game;
        var tools = Tools;
        var tiles = _tilesBox.Text?.Trim() ?? "";
        if (game is null) { Show(_toolsStatus, false, "Fix step 1 first: the game folder isn't right."); return; }
        if (tools is null) { Show(_toolsStatus, false, "Choose the mapping tools folder first."); return; }
        if (tiles.Length == 0) { Show(_toolsStatus, false, "Choose a tiles folder first."); return; }

        _setupButton.IsEnabled = false;
        _progress.IsVisible = true;
        try
        {
            var progress = new Progress<string>(message => Show(_toolsStatus, null, message));
            Show(_toolsStatus, null, "Copying tile pictures from the game...");
            var result = await Task.Run(() => TileUnpacker.Unpack(game, Path.GetFullPath(tiles), false, progress));
            PzToolsSettings.Write(tools, TilesDirectory.Normalize(tiles), game);

            _settings.GameFolder = game.RootPath;
            _settings.ToolsFolder = tools.RootPath;
            _settings.TilesFolder = Path.GetFullPath(tiles);
            _settings.Save();

            SetDone(2, true);
            Show(_toolsStatus, true, result is null
                ? "Done. Tile pictures were already up to date, and the tools now point at them."
                : $"Done. Copied {result.SheetsWritten} tile sheets and pointed the tools at them.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Show(_toolsStatus, false, $"Something went wrong: {ex.Message}");
        }
        finally
        {
            _setupButton.IsEnabled = true;
            _progress.IsVisible = false;
        }
    }

    // ---- Step 3 ----

    private void SuggestSpot()
    {
        var w = (int)(_widthBox.Value ?? 1);
        var h = (int)(_heightBox.Value ?? 1);
        var game = Game;
        var spot = MapPlacement.SuggestOrigin(w, h, game, CellClashCheck.DefaultModRoots(game));
        _xBox.Value = spot.X;
        _yBox.Value = spot.Y;
        Show(_mapStatus, true, $"Cells {spot.X},{spot.Y} are free.");
    }

    private void CreateMap()
    {
        _successPanel.IsVisible = false;

        var title = _titleBox.Text?.Trim() ?? "";
        var id = _idBox.Text?.Trim() ?? "";
        var origin = new CellPos((int)(_xBox.Value ?? 0), (int)(_yBox.Value ?? 0));
        var w = (int)(_widthBox.Value ?? 1);
        var h = (int)(_heightBox.Value ?? 1);
        var projects = _projectsBox.Text?.Trim() ?? "";
        if (projects.Length == 0) { Show(_mapStatus, false, "Choose a projects folder."); return; }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var map = new NewMapOptions(id, title, origin, w, h,
            Path.GetFullPath(Path.Combine(projects, id.Length > 0 ? id : "_")),
            Path.Combine(home, "Zomboid", "Workshop"));

        var problems = NewMapCreator.Validate(map);
        if (problems.Count > 0) { Show(_mapStatus, false, string.Join("\n", problems)); return; }

        var game = Game;
        var clashes = CellClashCheck.Find(MapCells.Footprint(origin, w, h), game, CellClashCheck.DefaultModRoots(game));
        if (clashes.Count > 0)
        {
            Show(_mapStatus, false, string.Join("\n", clashes.Select(c => $"Those cells are already used by {c.MapName}.")) +
                "\nClick Find a free spot, or change the position.");
            return;
        }

        try
        {
            var result = NewMapCreator.Create(map);
            var tools = Tools;
            if (tools is not null)
            {
                var configDir = PzToolsSettings.ConfigDirectoryFor(tools);
                if (Directory.Exists(configDir))
                    WorldEdThumbnails.Show(configDir, result.ProjectFile,
                        MapCells.Footprint(origin, w, h).Select(c => (c.X - origin.X, c.Y - origin.Y)));
            }

            _settings.ProjectsFolder = Path.GetFullPath(projects);
            _settings.Save();

            _lastProjectFolder = map.ProjectFolder;
            _lastProjectFile = result.ProjectFile;
            _lastFirstCellMap = Path.Combine(map.ProjectFolder, NewMapCreator.CellMapRelativePath(0, 0));
            _checkBox.Text = NewMapCreator.WorkshopItemPath(map);
            Show(_mapStatus, null, "");
            ShowNextSteps(title);
            _successPanel.IsVisible = true;
            _worldEdButton.IsVisible = tools is not null && ToolLauncher.ProgramPath(tools, ToolLauncher.WorldEd) is not null;
            _tileZedButton.IsVisible = tools is not null && ToolLauncher.ProgramPath(tools, ToolLauncher.TileZed) is not null;
            SetDone(3, true);
            _idEdited = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Show(_mapStatus, false, $"Something went wrong: {ex.Message}");
        }
    }

    private void ShowNextSteps(string title)
    {
        _nextSteps.Children.Clear();
        _nextSteps.Children.Add(new TextBlock { Text = $"{title} is ready", FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Good });
        var steps = new[]
        {
            "Open it in WorldEd. Every cell starts as a field of grass.",
            "To build, right-click a cell in WorldEd and choose Open in TileZed.",
            "When you want to try it, choose File > Generate Lots 8x8 > All Cells... in WorldEd.",
            $"Start Project Zomboid, turn on the \"{title}\" mod, and pick the map when you start a new game.",
            "Before you share it, use step 4 below to check it.",
        };
        for (var i = 0; i < steps.Length; i++)
        {
            var grid = new Grid { ColumnSpacing = 8 };
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(18)));
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var number = new TextBlock { Text = $"{i + 1}.", Foreground = Muted };
            var text = new TextBlock { Text = steps[i], TextWrapping = TextWrapping.Wrap, Foreground = Ink };
            Grid.SetColumn(text, 1);
            grid.Children.Add(number);
            grid.Children.Add(text);
            _nextSteps.Children.Add(grid);
        }
    }

    private void Launch(string? file, Func<PzToolsInstall, string, ProcessStartInfo?> build, string name)
    {
        var tools = Tools;
        if (tools is null)
        {
            Show(_mapStatus, false, $"Choose the mapping tools folder in step 2 so the wizard can find {name}.");
            return;
        }
        if (file is null || !File.Exists(file))
        {
            Show(_mapStatus, false, $"Couldn't find {file ?? "the map"}.");
            return;
        }
        var info = build(tools, file);
        if (info is null)
        {
            Show(_mapStatus, false, $"{name} isn't in {tools.BinPath}.");
            return;
        }
        try
        {
            Process.Start(info)?.Dispose();
            Show(_mapStatus, true, $"Opening {Path.GetFileName(file)} in {name}. It can take a little while to load the tiles.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Show(_mapStatus, false, $"Couldn't start {name}: {ex.Message}");
        }
    }

    private async Task OpenExistingAsync()
    {
        var options = new FilePickerOpenOptions
        {
            Title = "Choose a WorldEd project",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("WorldEd project") { Patterns = new[] { "*.pzw" } } },
        };
        var projects = _projectsBox.Text?.Trim();
        if (!string.IsNullOrEmpty(projects) && Directory.Exists(projects))
            options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(projects);
        var files = await StorageProvider.OpenFilePickerAsync(options);
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path is not null)
            Launch(path, ToolLauncher.OpenInWorldEd, "WorldEd");
    }

    // ---- Step 4 ----

    private async Task CheckMapAsync()
    {
        var folder = _checkBox.Text?.Trim() ?? "";
        _checkResults.Children.Clear();
        if (folder.Length == 0)
        {
            _checkResults.Children.Add(Finding(FindingLevel.Problem, "Choose your map's folder first."));
            return;
        }

        _checkButton.IsEnabled = false;
        try
        {
            var game = Game;
            var findings = await Task.Run(() => MapChecker.Check(Path.GetFullPath(folder), game, CellClashCheck.DefaultModRoots(game)));
            var problems = findings.Count(f => f.Level == FindingLevel.Problem);
            var warnings = findings.Count(f => f.Level == FindingLevel.Warning);
            var summary = new TextBlock
            {
                FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap,
                Text = problems > 0 ? $"{problems} thing{(problems == 1 ? "" : "s")} to fix before publishing."
                    : warnings > 0 ? "Ready to publish, but have a look at the items marked with !"
                    : "Ready to publish.",
                Foreground = problems > 0 ? Bad : Good,
            };
            _checkResults.Children.Add(summary);
            foreach (var finding in findings.OrderByDescending(f => f.Level))
                _checkResults.Children.Add(Finding(finding.Level, finding.Message));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _checkResults.Children.Add(Finding(FindingLevel.Problem, $"Couldn't check the map: {ex.Message}"));
        }
        finally
        {
            _checkButton.IsEnabled = true;
        }
    }

    private static Control Finding(FindingLevel level, string message)
    {
        var (mark, brush) = level switch
        {
            FindingLevel.Ok => ("\u2713", Good),
            FindingLevel.Warning => ("!", (IBrush)new SolidColorBrush(Color.FromRgb(0xA6, 0x6A, 0x00))),
            _ => ("\u2717", Bad),
        };
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(16)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        var markBlock = new TextBlock { Text = mark, Foreground = brush, FontWeight = FontWeight.Bold };
        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(text, 1);
        grid.Children.Add(markBlock);
        grid.Children.Add(text);
        return grid;
    }

    // ---- Helpers ----

    private static string DefaultProjectsFolder()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var root = string.IsNullOrEmpty(documents) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : documents;
        return Path.Combine(root, "PZ Map Projects");
    }

    private static bool SamePath(string a, string b)
    {
        static string Norm(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p.Replace('/', Path.DirectorySeparatorChar)));
        try { return string.Equals(Norm(a), Norm(b), StringComparison.OrdinalIgnoreCase); }
        catch (ArgumentException) { return false; }
    }

    private static void OpenFolder(string? folder)
    {
        if (folder is null || !Directory.Exists(folder))
            return;
        try { Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private static void Show(TextBlock block, bool? ok, string text)
    {
        void Apply()
        {
            block.Text = text.Length == 0 ? "" : (ok switch { true => "\u2713  ", false => "\u26A0  ", null => "" }) + text;
            block.Foreground = ok switch { true => Good, false => Bad, null => Muted };
            block.IsVisible = text.Length > 0;
        }
        if (Dispatcher.UIThread.CheckAccess()) Apply(); else Dispatcher.UIThread.Post(Apply);
    }

    private void SetDone(int step, bool done)
    {
        if (!_badges.TryGetValue(step, out var badge))
            return;
        badge.Background = done ? Good : Brushes.Transparent;
        badge.BorderBrush = done ? Good : Line;
        ((TextBlock)badge.Child!).Text = done ? "\u2713" : step.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ((TextBlock)badge.Child!).Foreground = done ? Brushes.White : Muted;
    }

    private Button BrowseButton(TextBox target, string title)
    {
        var button = new Button { Content = "Browse..." };
        button.Click += async (_, _) =>
        {
            var options = new FolderPickerOpenOptions { Title = title, AllowMultiple = false };
            var current = target.Text?.Trim();
            if (!string.IsNullOrEmpty(current) && Directory.Exists(current))
                options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(current);
            var folders = await StorageProvider.OpenFolderPickerAsync(options);
            var path = folders.FirstOrDefault()?.TryGetLocalPath();
            if (path is not null)
                target.Text = path;
        };
        return button;
    }

    private static TextBox PathBox(string watermark) => new() { Watermark = watermark };

    private static TextBlock Status() => new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), IsVisible = false };

    private static IBrush Brush(byte r, byte g, byte b) => new SolidColorBrush(Color.FromRgb(r, g, b));

    private static NumericUpDown Number(int min, int max, int value, bool spinner = true) => new()
    {
        Minimum = min, Maximum = max, Value = value, Increment = 1, FormatString = "0",
        ShowButtonSpinner = spinner, Width = spinner ? 112 : 76,
    };

    private static Control Header() => DockTop(new Border
    {
        Background = HeaderBack,
        Padding = new Thickness(28, 20),
        Child = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = "PZ Map Wizard", FontSize = 24, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                new TextBlock
                {
                    Text = "Set up the mapping tools and start a Build 42 map that's ready for WorldEd and the game.",
                    TextWrapping = TextWrapping.Wrap, Foreground = Brush(0xC8, 0xD1, 0xC1),
                },
            },
        },
    });

    private static Control DockTop(Control control)
    {
        DockPanel.SetDock(control, Dock.Top);
        return control;
    }

    /// <summary>A text box that fills the row, followed by fixed-size buttons.</summary>
    private static Control Row(params Control[] children)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        for (var i = 0; i < children.Length; i++)
        {
            var stretch = children[i] is TextBox;
            grid.ColumnDefinitions.Add(new ColumnDefinition(stretch ? GridLength.Star : GridLength.Auto));
            Grid.SetColumn(children[i], i);
            children[i].VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    /// <summary>Controls side by side at their natural size.</summary>
    private static Control Buttons(params Control[] children)
    {
        var panel = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        foreach (var child in children)
        {
            child.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(child);
        }
        return panel;
    }

    /// <summary>Two fields side by side, each taking half the width.</summary>
    private static Control Columns(Control left, Control right, double leftShare = 1, double rightShare = 1)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(leftShare, GridUnitType.Star));
        grid.ColumnDefinitions.Add(new ColumnDefinition(rightShare, GridUnitType.Star));
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    private static Control Field(string label, Control input) => new StackPanel
    {
        Spacing = 6,
        Children =
        {
            new TextBlock { Text = label, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Ink },
            input,
        },
    };

    private Control Card(int step, string title, string help, params Control[] content)
    {
        var badge = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(15),
            BorderThickness = new Thickness(1.5), BorderBrush = Line,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = step.ToString(System.Globalization.CultureInfo.InvariantCulture),
                FontWeight = FontWeight.SemiBold, Foreground = Muted,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        _badges[step] = badge;

        var heading = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12,
            Children = { badge, new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center } },
        };

        var panel = new StackPanel { Spacing = 14 };
        panel.Children.Add(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                heading,
                new TextBlock { Text = help, TextWrapping = TextWrapping.Wrap, Foreground = Muted, Margin = new Thickness(42, 0, 0, 0) },
            },
        });
        var body = new StackPanel { Spacing = 14, Margin = new Thickness(42, 0, 0, 0) };
        foreach (var control in content)
            body.Children.Add(control);
        panel.Children.Add(body);

        return new Border
        {
            Child = panel,
            Padding = new Thickness(20, 18, 24, 22),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            BorderBrush = Line,
            Background = Brushes.White,
        };
    }
}
