using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using PzMapWizard.Core.Conversion;
using PzMapWizard.Core.Game;
using PzMapWizard.Core.Packs;
using PzMapWizard.Core.Projects;
using PzMapWizard.Core.PzTools;
using PzMapWizard.Core.RealPlace;
using PzMapWizard.Core.Wizard;

namespace PzMapWizard.App;

/// <summary>
/// One window: find the game, set up the mapping tools, create or convert a map, check it.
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
    private static readonly IBrush UpdateBack = Brush(0xFB, 0xF1, 0xD9);
    private static readonly IBrush UpdateLine = Brush(0xE6, 0xD3, 0xA3);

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
    private readonly CheckBox _townBox = new()
    {
        Content = "Start with a small town: a road through the first cell with three furnished houses, a corner shop and a garage",
    };
    private readonly CheckBox _realPlaceBox = new()
    {
        Content = "Start from a real place: roads, water, woods and parks from OpenStreetMap",
    };
    private readonly TextBox _placeBox = new() { Watermark = "A town, an address, a position (38.2028, -85.7620) or a map link" };
    private readonly Button _findPlaceButton = new() { Content = "Go" };
    private readonly PlaceMapView _placeMap = new() { Height = 400 };
    private readonly TextBlock _placeStatus = Status();
    private bool _placeChosen;
    private readonly StackPanel _realPlacePanel = new() { Spacing = 8, IsVisible = false, Margin = new Thickness(24, 0, 0, 0) };
    private readonly ProgressBar _mapProgress = new() { IsIndeterminate = true, IsVisible = false, Height = 6 };
    private readonly Image _previewImage = new() { MaxHeight = 320, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false };
    private readonly TextBlock _mapStatus = Status();
    private readonly Button _createButton = new() { Content = "Create my map" };
    private readonly Button _openFolderButton = new() { Content = "Open project folder", IsVisible = false };
    private readonly Button _worldEdButton = new() { Content = "Open in WorldEd", IsVisible = false };
    private readonly Button _tileZedButton = new() { Content = "Paint in TileZed", IsVisible = false };
    private readonly Button _openExistingButton = new() { Content = "Open an existing map in WorldEd..." };
    private readonly StackPanel _nextSteps = new() { Spacing = 6 };
    private readonly Border _successPanel = new() { IsVisible = false };
    private readonly Dictionary<int, Border> _badges = new();

    private readonly TextBox _checkBox = PathBox("Your map's folder in Zomboid\\Workshop, or its mod folder");
    private readonly Button _checkButton = new() { Content = "Check my map" };
    private readonly Button _prepareButton = new() { Content = "Prepare for upload", IsVisible = false };
    private readonly StackPanel _checkResults = new() { Spacing = 4 };
    private readonly StackPanel _uploadSteps = new() { Spacing = 6 };
    private readonly Button _openWorkshopButton = new() { Content = "Open the Workshop folder" };
    private readonly Border _uploadPanel = new() { IsVisible = false };
    private WorkshopPlan? _plan;

    private readonly ComboBox _oldMapBox = new() { PlaceholderText = "Looking for old maps...", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _oldMapNote = Status();
    private readonly TextBox _convertTitleBox = new() { PlaceholderText = "Name for the Build 42 version" };
    private readonly TextBox _convertIdBox = new() { PlaceholderText = "Filled in for you" };
    private readonly TextBox _reverseMapperBox = PathBox("Folder with PZ Reverse Mapper");
    private readonly StackPanel _reverseMapperSteps = new() { Spacing = 8 };
    private readonly Button _convertButton = new() { Content = "Finish conversion" };
    private readonly ProgressBar _convertProgress = new() { IsIndeterminate = true, IsVisible = false, Height = 6 };
    private readonly TextBlock _convertStatus = Status();
    private readonly StackPanel _convertSummary = new() { Spacing = 6 };
    private readonly Button _convertWorldEdButton = new() { Content = "Open in WorldEd" };
    private readonly Button _convertFolderButton = new() { Content = "Open project folder" };
    private readonly Border _convertPanel = new() { IsVisible = false };
    private List<OldMap> _oldMaps = new();
    private bool _convertIdEdited;
    private string? _lastConvertedProject;

    private bool _idEdited;
    private string? _lastProjectFolder;
    private string? _lastProjectFile;
    private string? _lastFirstCellMap;

    private readonly Border _updateBanner = new() { IsVisible = false };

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
        _createButton.Click += async (_, _) => await CreateMapAsync();
        _realPlaceBox.IsCheckedChanged += (_, _) => RealPlaceToggled();
        _townBox.IsCheckedChanged += (_, _) => { if (_townBox.IsChecked == true) _realPlaceBox.IsChecked = false; };
        _findPlaceButton.Click += async (_, _) => await FindPlaceAsync();
        _placeBox.KeyDown += async (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) await FindPlaceAsync(); };
        _placeMap.CentreChanged += (_, _) => _placeChosen = true;
        _widthBox.ValueChanged += (_, _) => _placeMap.SetCells((int)(_widthBox.Value ?? 1), (int)(_heightBox.Value ?? 1));
        _heightBox.ValueChanged += (_, _) => _placeMap.SetCells((int)(_widthBox.Value ?? 1), (int)(_heightBox.Value ?? 1));
        _realPlacePanel.Children.Add(Field("Find a place", Row(_placeBox, _findPlaceButton)));
        _realPlacePanel.Children.Add(_placeStatus);
        _realPlacePanel.Children.Add(new Border
        {
            Child = _placeMap,
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
        });
        _realPlacePanel.Children.Add(new TextBlock
        {
            Text = "Drag the map to move it under the grid, and scroll to zoom. Everything inside the grid goes into your map, " +
                   $"one square to a metre, so each cell covers 256 m. Change the size boxes above to change the grid (up to {PlaceArea.MaxCellsPerSide} x {PlaceArea.MaxCellsPerSide} cells).",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Muted,
        });
        _openFolderButton.Click += (_, _) => OpenFolder(_lastProjectFolder);
        _worldEdButton.Click += (_, _) => Launch(_lastProjectFile, ToolLauncher.OpenInWorldEd, "WorldEd");
        _tileZedButton.Click += (_, _) => Launch(_lastFirstCellMap, ToolLauncher.OpenInTileZed, "TileZed");
        _openExistingButton.Click += async (_, _) => await OpenExistingAsync();
        _checkButton.Click += async (_, _) => await CheckMapAsync();
        _prepareButton.Click += async (_, _) => await PrepareAsync();
        _openWorkshopButton.Click += (_, _) => OpenFolder(_plan?.ItemFolder);
        _checkBox.TextChanged += (_, _) => { _plan = null; _prepareButton.IsVisible = false; _uploadPanel.IsVisible = false; _checkResults.Children.Clear(); SetDone(5, false); };
        _oldMapBox.SelectionChanged += (_, _) => OldMapChosen();
        _convertTitleBox.TextChanged += (_, _) => { if (!_convertIdEdited) _convertIdBox.Text = MapPlacement.IdFromTitle(_convertTitleBox.Text ?? ""); UpdateReverseMapperSteps(); };
        _convertIdBox.KeyDown += (_, _) => _convertIdEdited = true;
        _convertIdBox.TextChanged += (_, _) => UpdateReverseMapperSteps();
        _reverseMapperBox.TextChanged += (_, _) => UpdateReverseMapperSteps();
        _projectsBox.TextChanged += (_, _) => UpdateReverseMapperSteps();
        _convertButton.Click += async (_, _) => await ConvertAsync();
        _convertWorldEdButton.Click += (_, _) => Launch(_lastConvertedProject, ToolLauncher.OpenInWorldEd, "WorldEd", _convertStatus);
        _convertFolderButton.Click += (_, _) => OpenFolder(_lastConvertedProject is null ? null : Path.GetDirectoryName(_lastConvertedProject));
        _reverseMapperBox.Text = _settings.ReverseMapperFolder ?? "";
        _convertButton.Classes.Add("accent");
        _convertWorldEdButton.Classes.Add("accent");
        _convertPanel.Child = new StackPanel { Spacing = 10, Children = { _convertSummary, Buttons(_convertWorldEdButton, _convertFolderButton) } };
        _convertPanel.Background = SuccessBack;
        _convertPanel.BorderBrush = SuccessLine;
        _convertPanel.BorderThickness = new Thickness(1);
        _convertPanel.CornerRadius = new CornerRadius(8);
        _convertPanel.Padding = new Thickness(16);
        _convertPanel.Margin = new Thickness(0, 6, 0, 0);

        var suggest = new Button { Content = "Find a free spot" };
        suggest.Click += (_, _) => SuggestSpot();
        _setupButton.Classes.Add("accent");
        _createButton.Classes.Add("accent");
        _checkButton.Classes.Add("accent");
        _prepareButton.Classes.Add("accent");
        _uploadPanel.Child = new StackPanel { Spacing = 10, Children = { _uploadSteps, Buttons(_openWorkshopButton) } };
        _uploadPanel.Background = SuccessBack;
        _uploadPanel.BorderBrush = SuccessLine;
        _uploadPanel.BorderThickness = new Thickness(1);
        _uploadPanel.CornerRadius = new CornerRadius(8);
        _uploadPanel.Padding = new Thickness(16);
        _uploadPanel.Margin = new Thickness(0, 6, 0, 0);
        _worldEdButton.Classes.Add("accent");
        _worldEdButton.IsVisible = _tileZedButton.IsVisible = _openFolderButton.IsVisible = true;

        _successPanel.Child = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                _nextSteps,
                _previewImage,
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
                DockTop(_updateBanner),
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
                                _townBox,
                                _realPlaceBox,
                                _realPlacePanel,
                                Buttons(_createButton, _openExistingButton),
                                _mapProgress,
                                _mapStatus,
                                _successPanel),
                            Card(4, "Convert a Build 41 map",
                                "Bring an old map you're subscribed to into Build 42. PZ Reverse Mapper (free, by Unjammer) reads the old map; the wizard does the rest and keeps only what the map changed, so the game's own Build 42 world shows around it.",
                                Field("Old map", Row(_oldMapBox, BrowseOldMapButton())),
                                _oldMapNote,
                                Columns(Field("Name for the Build 42 version", _convertTitleBox), Field("Folder name", _convertIdBox)),
                                Field("PZ Reverse Mapper folder", Row(_reverseMapperBox, BrowseButton(_reverseMapperBox, "Choose the folder you unzipped PZ Reverse Mapper into"))),
                                _reverseMapperSteps,
                                Buttons(_convertButton),
                                _convertProgress,
                                _convertStatus,
                                _convertPanel),
                            Card(5, "Prepare for Workshop",
                                "When your map is finished and Generate Lots has run, the wizard checks it against the game's upload rules, fixes what it can, and puts it in your Zomboid\\Workshop folder. You then upload it from the game's own Workshop menu.",
                                Field("Your map", Row(_checkBox, BrowseButton(_checkBox, "Choose your map's folder in Zomboid\\Workshop, or its mod folder"))),
                                Buttons(_checkButton, _prepareButton),
                                _checkResults,
                                _uploadPanel),
                        },
                    },
                },
            },
        };

        CheckGame();
        CheckTools();
        UpdateReverseMapperSteps();
        _ = LoadOldMapsAsync();
        _ = CheckForUpdateAsync();
    }

    // ---- New version check ----

    private async Task CheckForUpdateAsync()
    {
        if (!_settings.CheckForUpdates) return;
        var update = await UpdateCheck.FindNewerAsync();
        if (update is null || update.Latest.ToString(3) == _settings.SkippedVersion) return;
        ShowUpdate(update);
    }

    private void ShowUpdate(UpdateInfo update)
    {

        var download = new Button { Content = "Download" };
        download.Classes.Add("accent");
        download.Click += (_, _) => OpenUrl(update.Url);
        var later = new Button { Content = "Not now" };
        later.Click += (_, _) => _updateBanner.IsVisible = false;
        var skip = new Button { Content = "Skip this version" };
        skip.Click += (_, _) =>
        {
            _updateBanner.IsVisible = false;
            _settings.SkippedVersion = update.Latest.ToString(3);
            _settings.Save();
        };

        var message = new TextBlock
        {
            Text = $"PZ Map Wizard {update.Latest.ToString(3)} is out. You have {UpdateCheck.CurrentVersionText}.",
            Foreground = Ink, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        var row = new DockPanel { LastChildFill = true };
        var buttons = Buttons(download, later, skip);
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(buttons);
        row.Children.Add(message);
        _updateBanner.Child = row;
        _updateBanner.Background = UpdateBack;
        _updateBanner.BorderBrush = UpdateLine;
        _updateBanner.BorderThickness = new Thickness(0, 0, 0, 1);
        _updateBanner.Padding = new Thickness(28, 10);
        _updateBanner.IsVisible = true;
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

    private async Task FindPlaceAsync()
    {
        var text = _placeBox.Text ?? "";
        if (text.Trim().Length == 0)
            return;
        _findPlaceButton.IsEnabled = false;
        try
        {
            var found = await new PlaceSearch().FindAsync(text);
            if (found is null)
            {
                Show(_placeStatus, false, $"Couldn't find \"{text.Trim()}\". Try adding the state or country.");
                return;
            }
            _placeMap.GoTo(found.Value.Place);
            _placeChosen = true;
            Show(_placeStatus, true, found.Value.Name);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            Show(_placeStatus, false, "Couldn't search for the place. Check your internet connection, or paste a position instead.");
        }
        finally
        {
            _findPlaceButton.IsEnabled = true;
        }
    }

    private void RealPlaceToggled()
    {
        var on = _realPlaceBox.IsChecked == true;
        _realPlacePanel.IsVisible = on;
        if (on)
            _townBox.IsChecked = false;
        var max = on ? PlaceArea.MaxCellsPerSide : NewMapCreator.MaxCellsPerSide;
        _widthBox.Maximum = max;
        _heightBox.Maximum = max;
        if (on)
            _placeMap.SetCells((int)(_widthBox.Value ?? 1), (int)(_heightBox.Value ?? 1));
    }

    private async Task CreateMapAsync()
    {
        _successPanel.IsVisible = false;
        _previewImage.IsVisible = false;

        var title = _titleBox.Text?.Trim() ?? "";
        var id = _idBox.Text?.Trim() ?? "";
        var origin = new CellPos((int)(_xBox.Value ?? 0), (int)(_yBox.Value ?? 0));
        var w = (int)(_widthBox.Value ?? 1);
        var h = (int)(_heightBox.Value ?? 1);
        var projects = _projectsBox.Text?.Trim() ?? "";
        if (projects.Length == 0) { Show(_mapStatus, false, "Choose a projects folder."); return; }

        PlaceArea? area = null;
        if (_realPlaceBox.IsChecked == true)
        {
            if (!_placeChosen)
            {
                Show(_mapStatus, false, "Find your place on the map first: search for it, or drag the map until the grid covers it.");
                return;
            }
            area = new PlaceArea(_placeMap.Centre, w, h);
            var areaProblems = area.Validate();
            if (areaProblems.Count > 0) { Show(_mapStatus, false, string.Join("\n", areaProblems)); return; }
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var map = new NewMapOptions(id, title, origin, w, h,
            Path.GetFullPath(Path.Combine(projects, id.Length > 0 ? id : "_")),
            Path.Combine(home, "Zomboid", "Workshop"),
            StarterTown: _townBox.IsChecked == true);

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

        _createButton.IsEnabled = false;
        try
        {
            if (area is not null)
            {
                _mapProgress.IsVisible = true;
                Show(_mapStatus, null, "Downloading the place from OpenStreetMap. This can take up to a minute...");
                var features = await new OverpassClient().FetchAsync(area);
                Show(_mapStatus, null, $"Drawing {features.Count} roads, buildings and other features...");
                var terrain = await Task.Run(() => TerrainBuilder.Build(area, features));
                map = map with { RealPlace = terrain };
            }
            var result = await Task.Run(() => NewMapCreator.Create(map));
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
            _lastFirstCellMap = Path.Combine(map.ProjectFolder, NewMapCreator.CellMapRelativePath(map, 0, 0));
            _checkBox.Text = NewMapCreator.WorkshopItemPath(map);
            Show(_mapStatus, null, "");
            ShowNextSteps(title, map.StarterTown, map.RealPlace);
            ShowPreview(map.RealPlace is null ? null : Path.Combine(map.ProjectFolder, NewMapCreator.RealPlacePreviewFileName));
            _successPanel.IsVisible = true;
            _worldEdButton.IsVisible = tools is not null && ToolLauncher.ProgramPath(tools, ToolLauncher.WorldEd) is not null;
            _tileZedButton.IsVisible = tools is not null && ToolLauncher.ProgramPath(tools, ToolLauncher.TileZed) is not null;
            SetDone(3, true);
            _idEdited = false;
        }
        catch (HttpRequestException ex)
        {
            Show(_mapStatus, false, ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
        {
            Show(_mapStatus, false, $"Something went wrong: {ex.Message}");
        }
        finally
        {
            _mapProgress.IsVisible = false;
            _createButton.IsEnabled = true;
        }
    }

    private void ShowPreview(string? path)
    {
        _previewImage.Source = null;
        _previewImage.IsVisible = false;
        if (path is null || !File.Exists(path))
            return;
        try
        {
            using var stream = File.OpenRead(path);
            _previewImage.Source = new Avalonia.Media.Imaging.Bitmap(stream);
            _previewImage.IsVisible = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException) { }
    }

    private void ShowNextSteps(string title, bool starterTown, PlaceTerrain? realPlace = null)
    {
        _nextSteps.Children.Clear();
        _nextSteps.Children.Add(new TextBlock { Text = $"{title} is ready", FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Good });
        var steps = realPlace is not null ? new[]
        {
            "Open it in WorldEd. You'll see the real place as a picture over the cells.",
            "Choose File > BMP To TMX > All Cells... and click OK. WorldEd turns the picture into cell maps with roads, water, trees and grass. It takes a minute or two.",
            $"The light paved patches are where real buildings stand ({realPlace.BuildingCount} of them). Place BuildingEd buildings on them, or paint them over in TileZed.",
            "When you want to try it, choose File > Generate Lots 8x8 > All Cells... in WorldEd.",
            $"Start Project Zomboid and start a new game. Tick the \"{title}\" mod in that game's own mod list, then pick the map. You start on the road nearest the middle.",
            "Map data © OpenStreetMap contributors. The wizard added this credit to your mod's description; keep it when you share the map.",
        } : new[]
        {
            starterTown
                ? "Open it in WorldEd. The first cell has your town and any others start as grass. Each building is a BuildingEd file in the project's buildings folder."
                : "Open it in WorldEd. Every cell starts as a field of grass.",
            "To build, right-click a cell in WorldEd and choose Open in TileZed.",
            "When you want to try it, choose File > Generate Lots 8x8 > All Cells... in WorldEd.",
            $"Start Project Zomboid and start a new game. Tick the \"{title}\" mod in that game's own mod list, then pick the map.",
            "Before you share it, use step 5 below to check it.",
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

    private void Launch(string? file, Func<PzToolsInstall, string, ProcessStartInfo?> build, string name, TextBlock? status = null)
    {
        var _mapStatus = status ?? this._mapStatus;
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

    // ---- Step 4: convert a Build 41 map ----

    private OldMap? SelectedOldMap =>
        _oldMapBox.SelectedIndex >= 0 && _oldMapBox.SelectedIndex < _oldMaps.Count ? _oldMaps[_oldMapBox.SelectedIndex] : null;

    private async Task LoadOldMapsAsync()
    {
        var game = Game;
        var maps = await Task.Run(() => OldMaps.Find(CellClashCheck.DefaultModRoots(game)));
        _oldMaps = maps.ToList();
        RefreshOldMapList();
        _oldMapBox.PlaceholderText = _oldMaps.Count == 0
            ? "No Build 41 maps found in your mods. Click Browse to pick one."
            : "Choose an old map";
    }

    private void RefreshOldMapList(OldMap? select = null)
    {
        _oldMapBox.ItemsSource = _oldMaps.Select(m =>
            m.HasOwnTiles ? $"{m.Describe()}  (uses its own tiles)" : m.Describe()).ToList();
        if (select is not null)
            _oldMapBox.SelectedIndex = _oldMaps.IndexOf(select);
    }

    private Button BrowseOldMapButton()
    {
        var button = new Button { Content = "Browse..." };
        button.Click += async (_, _) =>
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose the old map's folder (mods/<mod>/media/maps/<map>)",
                AllowMultiple = false,
            });
            var path = folders.FirstOrDefault()?.TryGetLocalPath();
            if (path is null)
                return;
            var map = OldMaps.FromFolder(path);
            if (map is null)
            {
                Show(_oldMapNote, false, "That folder has no Build 41 map files. Choose the folder with the X_Y.lotheader files in it.");
                return;
            }
            var existing = _oldMaps.FirstOrDefault(m => SamePath(m.MapFolder, map.MapFolder));
            if (existing is null)
                _oldMaps.Insert(0, map);
            RefreshOldMapList(existing ?? map);
        };
        return button;
    }

    private void OldMapChosen()
    {
        _convertPanel.IsVisible = false;
        Show(_convertStatus, null, "");
        var map = SelectedOldMap;
        if (map is null)
        {
            Show(_oldMapNote, null, "");
            UpdateReverseMapperSteps();
            return;
        }
        _convertIdEdited = false;
        _convertTitleBox.Text = $"{map.Title} (Build 42)";
        _convertIdBox.Text = MapPlacement.IdFromTitle(_convertTitleBox.Text);
        var by = map.Author.Length > 0 ? $" by {map.Author}" : "";
        if (map.HasOwnTiles)
            Show(_oldMapNote, false, $"{map.Title} brings its own tile pictures, so the wizard can't convert it yet. Maps that only use the game's tiles work.");
        else if (map.HasBuild42Version)
            Show(_oldMapNote, null, $"{map.Title}{by} already has a Build 42 version from its author. You can still convert the old one to compare.");
        else
            Show(_oldMapNote, null, $"{map.Title}{by}: {map.Cells.Count} old cell{(map.Cells.Count == 1 ? "" : "s")} in {map.MapFolder}");
        UpdateReverseMapperSteps();
    }

    private string? ConvertOutputFolder()
    {
        var projects = _projectsBox.Text?.Trim() ?? "";
        var id = _convertIdBox.Text?.Trim() ?? "";
        return projects.Length == 0 || id.Length == 0 ? null : Path.GetFullPath(Path.Combine(projects, id));
    }

    /// <summary>
    /// Without the command-line Reverse Mapper, shows exactly what to enter in
    /// Reverse Mapper Studio, with copy buttons; with it, the wizard runs it itself.
    /// </summary>
    private void UpdateReverseMapperSteps()
    {
        _reverseMapperSteps.Children.Clear();
        var folder = _reverseMapperBox.Text?.Trim();
        var cli = ReverseMapper.FindCli(folder);
        var studio = ReverseMapper.FindStudio(folder);
        var map = SelectedOldMap;
        var game = Game;
        var output = ConvertOutputFolder();
        _convertButton.Content = cli is not null ? "Convert my map" : "Finish conversion";

        if (cli is not null)
        {
            _reverseMapperSteps.Children.Add(Note("Reverse Mapper's command-line version is here, so the wizard runs it for you."));
            return;
        }
        if (string.IsNullOrEmpty(folder) || studio is null)
        {
            var link = new Button { Content = "Get PZ Reverse Mapper" };
            link.Click += (_, _) => OpenUrl(ReverseMapper.DownloadPage);
            _reverseMapperSteps.Children.Add(Note(string.IsNullOrEmpty(folder)
                ? "Download PZ Reverse Mapper, unzip it, and choose its folder above."
                : "PZReverseMapper.exe isn't in that folder."));
            _reverseMapperSteps.Children.Add(Buttons(link));
            return;
        }
        if (map is null || game is null || output is null)
        {
            _reverseMapperSteps.Children.Add(Note("Choose an old map, and the wizard shows what to enter in Reverse Mapper."));
            return;
        }

        var open = new Button { Content = "Open Reverse Mapper" };
        open.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(studio) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(studio)! })?.Dispose(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            { Show(_convertStatus, false, $"Couldn't start Reverse Mapper: {ex.Message}"); }
        };
        _reverseMapperSteps.Children.Add(Note("In Reverse Mapper, fill in these boxes, then click Run export. Come back here when it says Export finished."));
        _reverseMapperSteps.Children.Add(CopyLine("Map folder", map.MapFolder));
        _reverseMapperSteps.Children.Add(CopyLine("Output folder", output));
        _reverseMapperSteps.Children.Add(CopyLine("Tiles/media", ReverseMapper.TilesFolder(game)));
        _reverseMapperSteps.Children.Add(CopyLine("Output grid", ReverseMapper.StudioOutputGrid, copy: false));
        _reverseMapperSteps.Children.Add(Buttons(open));
    }

    private Control CopyLine(string label, string value, bool copy = true)
    {
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(96)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        var name = new TextBlock { Text = label, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center };
        var text = new SelectableTextBlock { Text = value, TextWrapping = TextWrapping.Wrap, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(text, 1);
        grid.Children.Add(name);
        grid.Children.Add(text);
        if (copy)
        {
            var button = new Button { Content = "Copy", Padding = new Thickness(10, 3) };
            button.Click += async (_, _) =>
            {
                if (Clipboard is not null)
                {
                    await Clipboard.SetTextAsync(value);
                    button.Content = "Copied";
                }
            };
            Grid.SetColumn(button, 2);
            grid.Children.Add(button);
        }
        return grid;
    }

    private static TextBlock Note(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Muted };

    private async Task ConvertAsync()
    {
        _convertPanel.IsVisible = false;
        var map = SelectedOldMap;
        var game = Game;
        var tiles = _tilesBox.Text?.Trim() ?? "";
        var output = ConvertOutputFolder();
        if (map is null) { Show(_convertStatus, false, "Choose an old map first."); return; }
        if (game is null) { Show(_convertStatus, false, "Fix step 1 first: the game folder isn't right."); return; }
        if (output is null) { Show(_convertStatus, false, "Give the converted map a folder name, and choose a projects folder in step 3."); return; }
        if (tiles.Length == 0 || !TileUnpacker.IsUpToDate(game, tiles)) { Show(_convertStatus, false, "Set up the mapping tools first (step 2)."); return; }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var options = new ConversionOptions(map, _convertIdBox.Text?.Trim() ?? "", _convertTitleBox.Text?.Trim() ?? "",
            output, Path.Combine(home, "Zomboid", "Workshop"), game, TilesDirectory.Normalize(tiles));
        var cli = ReverseMapper.FindCli(_reverseMapperBox.Text?.Trim());

        _convertButton.IsEnabled = false;
        _convertProgress.IsVisible = true;
        try
        {
            if (cli is not null)
            {
                Show(_convertStatus, null, $"Reverse Mapper is reading {map.Title}...");
                await Task.Run(() => ReverseMapper.Run(cli, map, output, game, options.Id));
            }

            var problems = Build41Converter.Validate(options);
            if (problems.Count > 0) { Show(_convertStatus, false, string.Join("\n", problems)); return; }

            var progress = new Progress<string>(message => Show(_convertStatus, null, message));
            var result = await Task.Run(() => Build41Converter.Convert(options, progress));

            var tools = Tools;
            if (tools is not null)
            {
                var configDir = PzToolsSettings.ConfigDirectoryFor(tools);
                if (Directory.Exists(configDir))
                    WorldEdThumbnails.Show(configDir, result.ProjectFile, Build41Converter.ProjectCells(result.ProjectFile));
            }
            _settings.ReverseMapperFolder = _reverseMapperBox.Text?.Trim();
            _settings.Save();

            _lastConvertedProject = result.ProjectFile;
            _checkBox.Text = Build41Converter.WorkshopItemPath(options);
            ShowConversion(options, result);
            Show(_convertStatus, null, "");
            _convertPanel.IsVisible = true;
            _convertWorldEdButton.IsVisible = tools is not null && ToolLauncher.ProgramPath(tools, ToolLauncher.WorldEd) is not null;
            SetDone(4, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or InvalidDataException or InvalidOperationException)
        {
            Show(_convertStatus, false, ex.Message);
        }
        finally
        {
            _convertButton.IsEnabled = true;
            _convertProgress.IsVisible = false;
        }
    }

    private void ShowConversion(ConversionOptions options, ConversionResult result)
    {
        _convertSummary.Children.Clear();
        _convertSummary.Children.Add(new TextBlock { Text = $"{options.Title} is ready", FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Good });

        var facts = new List<string>();
        var kept = result.ChunksKept;
        facts.Add(result.Cells.All(c => !c.Chunks.HasVanillaCell)
            ? $"The whole old map was kept: it sits where the game has no map of its own."
            : $"Kept the {kept} parts of the map (8 x 8 squares each) that differ from the game's own Build 42 map. Everything else, including grass and wild trees, is the game's own.");
        if (result.RemovedTileSets.Count > 0)
            facts.Add($"Took out tiles Build 42 no longer has ({string.Join(", ", result.RemovedTileSets)}).");
        if (result.BlankPictures.Count > 0)
            facts.Add("Some old trees and bushes show as empty squares in WorldEd. The game still draws them.");
        facts.Add($"Moved {result.SpawnPoints} spawn point{(result.SpawnPoints == 1 ? "" : "s")} and set zombie amounts for Build 42 (highest {result.MaxZombieIntensity}).");
        foreach (var fact in facts)
            _convertSummary.Children.Add(new TextBlock { Text = "\u2022  " + fact, TextWrapping = TextWrapping.Wrap, Foreground = Ink });

        var steps = new[]
        {
            "Open it in WorldEd and choose File > Generate Lots 8x8 > All Cells...",
            $"In Project Zomboid, turn off the original {options.Map.Title} mod, turn on \"{options.Title}\", and start a new game.",
            "This is someone else's map: keep it to yourself unless the author agrees to you sharing it.",
        };
        _convertSummary.Children.Add(new TextBlock { Text = "Next", FontWeight = FontWeight.SemiBold, Foreground = Ink, Margin = new Thickness(0, 4, 0, 0) });
        for (var i = 0; i < steps.Length; i++)
            _convertSummary.Children.Add(Numbered(i + 1, steps[i]));
    }

    private static Control Numbered(int number, string text)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(18)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        var label = new TextBlock { Text = $"{number}.", Foreground = Muted };
        var body = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Ink };
        Grid.SetColumn(body, 1);
        grid.Children.Add(label);
        grid.Children.Add(body);
        return grid;
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    // ---- Step 5: prepare for Workshop ----

    private async Task CheckMapAsync()
    {
        var folder = _checkBox.Text?.Trim() ?? "";
        _checkResults.Children.Clear();
        _uploadPanel.IsVisible = false;
        _prepareButton.IsVisible = false;
        _plan = null;
        SetDone(5, false);
        if (folder.Length == 0)
        {
            _checkResults.Children.Add(Finding(FindingLevel.Problem, "Choose your map's folder first."));
            return;
        }

        _checkButton.IsEnabled = false;
        try
        {
            var game = Game;
            var full = Path.GetFullPath(folder);
            var (plan, mapFindings) = await Task.Run(() =>
            {
                var p = WorkshopPrep.Plan(full, WorkshopPrep.DefaultWorkshopFolder());
                var m = p.ModFolders.Count == 0
                    ? (IReadOnlyList<MapFinding>)Array.Empty<MapFinding>()
                    : MapChecker.Check(full, game, CellClashCheck.DefaultModRoots(game), checkPreview: false);
                return (p, m);
            });
            ShowPlan(plan, mapFindings);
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

    private void ShowPlan(WorkshopPlan plan, IReadOnlyList<MapFinding> mapFindings)
    {
        _plan = plan;
        var findings = mapFindings.Concat(plan.Findings).ToList();
        var problems = findings.Count(f => f.Level == FindingLevel.Problem);
        var warnings = findings.Count(f => f.Level == FindingLevel.Warning);
        var ready = problems == 0 && plan.Fixes.Count == 0;

        _checkResults.Children.Add(new TextBlock
        {
            FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap,
            Text = problems > 0 ? $"{problems} thing{(problems == 1 ? "" : "s")} to fix first."
                : plan.Fixes.Count > 0 ? "Nearly there. The wizard can do the rest."
                : warnings > 0 ? "Ready to upload. Have a look at the items marked with !"
                : "Ready to upload.",
            Foreground = problems > 0 ? Bad : Good,
        });
        foreach (var finding in findings.OrderByDescending(f => f.Level))
            _checkResults.Children.Add(Finding(finding.Level, finding.Message));

        if (plan.Fixes.Count > 0 && !plan.HasBlockingProblems)
        {
            _checkResults.Children.Add(new TextBlock { Text = "Prepare for upload will:", FontWeight = FontWeight.SemiBold, Foreground = Ink, Margin = new Thickness(0, 8, 0, 0) });
            foreach (var fix in plan.Fixes)
                _checkResults.Children.Add(new TextBlock { Text = "\u2022  " + Describe(fix, plan), TextWrapping = TextWrapping.Wrap, Foreground = Ink });
            _prepareButton.IsVisible = true;
        }

        if (ready)
            ShowUploadSteps(plan);
    }

    private static string Describe(WorkshopFix fix, WorkshopPlan plan) => fix switch
    {
        WorkshopFix.CopyToWorkshop => File.Exists(Path.Combine(plan.ItemFolder, WorkshopPrep.CopyMarkerName))
            ? $"Replace the earlier copy in {plan.ItemFolder} with the map as it is now. Your original folder isn't changed."
            : $"Copy the map to {plan.ItemFolder}, leaving out files only needed for editing. Your original folder isn't changed.",
        WorkshopFix.MakePreview => $"Make the Workshop picture (preview.png, 256 x 256) from {Path.GetFileName(plan.PreviewSource)}.",
        WorkshopFix.WriteWorkshopTxt => $"Fill in the upload screen for you: title \"{plan.Title}\" and the Build 42 and Map tags. You can change them there.",
        _ => fix.ToString(),
    };

    private async Task PrepareAsync()
    {
        var plan = _plan;
        if (plan is null)
            return;
        _prepareButton.IsEnabled = false;
        _checkButton.IsEnabled = false;
        try
        {
            var item = await Task.Run(() => WorkshopPrep.Apply(plan));
            _checkBox.Text = item; // clears the old results
            await CheckMapAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            _checkResults.Children.Add(Finding(FindingLevel.Problem, $"Couldn't prepare the map: {ex.Message}"));
        }
        finally
        {
            _prepareButton.IsEnabled = true;
            _checkButton.IsEnabled = true;
        }
    }

    private void ShowUploadSteps(WorkshopPlan plan)
    {
        _uploadSteps.Children.Clear();
        _uploadSteps.Children.Add(new TextBlock { Text = "Upload it from the game", FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Good });
        var name = Path.GetFileName(plan.ItemFolder);
        var published = WorkshopPrep.ReadWorkshopTxt(Path.Combine(plan.ItemFolder, WorkshopPrep.WorkshopTxtName))?.Id is not null;
        var steps = new List<string>
        {
            "Start Project Zomboid and click WORKSHOP on the main menu.",
            $"Click \"Create and update items\", choose {name} from the list, and click Next.",
            "Check the title, description and tags, then click Next.",
        };
        if (!published)
            steps.Add("Choose \"This is a new workshop item\".");
        steps.Add("Click \"Upload to Steam Workshop now!\" When it's done, \"Open Steam Overlay to this item\" shows its Steam page, where you can add more pictures.");
        for (var i = 0; i < steps.Count; i++)
            _uploadSteps.Children.Add(Numbered(i + 1, steps[i]));
        _uploadSteps.Children.Add(Note(published
            ? "This map is already on the Workshop, so this updates it. Add a change note so subscribers know what's new."
            : "New items are public straight away. To look it over first, set Visibility to Hidden on the upload screen."));
        _uploadPanel.IsVisible = true;
        SetDone(5, true);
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
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 10,
                    Children =
                    {
                        new TextBlock { Text = "PZ Map Wizard", FontSize = 24, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                        new TextBlock
                        {
                            Text = "Version " + UpdateCheck.CurrentVersionText, FontSize = 13,
                            Foreground = Brush(0x9C, 0xA8, 0x95), VerticalAlignment = VerticalAlignment.Bottom,
                            Margin = new Thickness(0, 0, 0, 4),
                        },
                    },
                },
                new TextBlock
                {
                    Text = "Set up the mapping tools, then start a new Build 42 map or bring an old one over.",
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
            var stretch = children[i] is TextBox or ComboBox;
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
