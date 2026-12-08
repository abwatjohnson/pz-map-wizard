using System.Text;
using SkiaSharp;
using PzMapWizard.Core.Conversion;

namespace PzMapWizard.Core.Projects;

/// <summary>One fix the wizard can make before upload.</summary>
public enum WorkshopFix
{
    /// <summary>Copy the mod into Zomboid/Workshop, in the layout the game uploads.</summary>
    CopyToWorkshop,
    /// <summary>Write a 256 x 256 preview.png from the map's own picture.</summary>
    MakePreview,
    /// <summary>Write workshop.txt with the title, description and the Build 42 and Map tags.</summary>
    WriteWorkshopTxt,
}

/// <summary>What the Prepare for Workshop step found, and what it can fix.</summary>
/// <param name="Source">The folder the mapper chose.</param>
/// <param name="ItemFolder">Where the Workshop item is (or will be after copying): Zomboid/Workshop/&lt;name&gt;.</param>
/// <param name="Title">The mod's name from mod.info, used for workshop.txt.</param>
/// <param name="Findings">Upload rules, in plain language. Mod and map checks come from <see cref="MapChecker"/>.</param>
/// <param name="Fixes">What <see cref="WorkshopPrep.Apply"/> will do, in order.</param>
/// <param name="PreviewSource">The picture a new preview.png is made from, when <see cref="WorkshopFix.MakePreview"/> is planned.</param>
/// <param name="SkippedFiles">Files the copy leaves out (relative to the mod), with the reason.</param>
public sealed record WorkshopPlan(
    string Source,
    string ItemFolder,
    string Title,
    string Description,
    IReadOnlyList<MapFinding> Findings,
    IReadOnlyList<WorkshopFix> Fixes,
    string? PreviewSource,
    IReadOnlyList<(string File, string Reason)> SkippedFiles,
    IReadOnlyList<string> ModFolders)
{
    public bool InWorkshopFolder => !Fixes.Contains(WorkshopFix.CopyToWorkshop);

    /// <summary>Problems that no planned fix takes care of. Upload fails until these are fixed by hand.</summary>
    public bool HasBlockingProblems => Findings.Any(f => f.Level == FindingLevel.Problem);
}

/// <summary>
/// Gets a Build 42 map mod ready for the game's own Workshop upload screen
/// (main menu > Workshop > Create and update items). The rules mirror the
/// game's checks in zombie.core.znet.SteamWorkshopItem.validateContents, so a
/// map that passes here isn't refused there:
/// - the item folder holds preview.png (exactly 256 x 256, at most 1000 KB)
///   and Contents/, and Contents/ holds only the folders mods/, buildings/ or creative/;
/// - Contents/mods/ holds only folders, each with a mod.info (in the mod or its 42 folder);
/// - every map folder has a map.info;
/// - no .exe, .dll, .bat, .app, .dylib, .sh, .so or .zip file anywhere.
/// </summary>
public static class WorkshopPrep
{
    public const int PreviewSize = 256;

    /// <summary>The game refuses a preview.png over 1000 KB (1,024,000 bytes).</summary>
    public const long MaxPreviewBytes = 1000 * 1024;

    public const string WorkshopTxtName = "workshop.txt";

    /// <summary>Written into a Workshop item the wizard copied, so a later copy may replace it.</summary>
    public const string CopyMarkerName = "pzmw-workshop-copy.txt";

    /// <summary>Tags written into a new workshop.txt. Both are in the game's media/WorkshopTags.txt.</summary>
    public static readonly IReadOnlyList<string> DefaultTags = new[] { "Build 42", "Map" };

    /// <summary>The folders the game allows directly inside Contents/.</summary>
    public static readonly IReadOnlyList<string> AllowedContentsFolders = new[] { "mods", "buildings", "creative" };

    /// <summary>File types the game refuses to upload.</summary>
    public static readonly IReadOnlyList<string> BlockedExtensions = new[] { ".exe", ".dll", ".bat", ".app", ".dylib", ".sh", ".so", ".zip" };

    /// <summary>Mapping project files that players don't need. The copy leaves them out.</summary>
    private static readonly string[] SourceExtensions = { ".tmx", ".tbx", ".pzw", ".pzchunks", ".bak", ".psd", ".xcf", ".kra" };

    private static readonly string[] JunkFiles = { "thumbs.db", "desktop.ini", ".ds_store" };

    private static readonly string[] SourceFolders = { ".pzeditor", ".git", ".svn", ".vs" };

    /// <summary>The same tag list the game offers (media/WorkshopTags.txt in Build 42).</summary>
    public static readonly IReadOnlyList<string> KnownTags = new[]
    {
        "Build 40", "Build 41", "Build 42", "Animals", "Audio", "Balance", "Building", "Clothing/Armor",
        "Farming", "Food", "Framework", "Hardmode", "Interface", "Items", "Language/Translation", "Literature",
        "Map", "Military", "Misc", "Models", "Multiplayer", "Pop Culture", "Realistic", "Silly/Fun", "Skills",
        "Textures", "Traits", "Vehicles", "QoL", "WIP", "Weapons",
    };

    public static string DefaultWorkshopFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Zomboid", "Workshop");

    /// <summary>
    /// Looks at a Workshop item folder (Workshop/&lt;name&gt;), its Contents/mods/&lt;mod&gt;
    /// folder, or a mod folder anywhere else, and works out what upload needs.
    /// </summary>
    public static WorkshopPlan Plan(string folder, string workshopRoot)
    {
        var findings = new List<MapFinding>();
        var fixes = new List<WorkshopFix>();
        var skipped = new List<(string, string)>();
        void Ok(string m) => findings.Add(new MapFinding(FindingLevel.Ok, m));
        void Warn(string m) => findings.Add(new MapFinding(FindingLevel.Warning, m));
        void Problem(string m) => findings.Add(new MapFinding(FindingLevel.Problem, m));

        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        workshopRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(workshopRoot));
        if (!Directory.Exists(folder))
        {
            Problem($"The folder {folder} doesn't exist.");
            return new WorkshopPlan(folder, folder, "", "", findings, fixes, null, skipped, Array.Empty<string>());
        }

        // Work out the Workshop item folder and its mods.
        string? item = null;
        List<string> mods;
        if (Directory.Exists(Path.Combine(folder, "Contents")))
        {
            item = folder;
            var modsDir = Path.Combine(folder, "Contents", "mods");
            mods = Directory.Exists(modsDir) ? Directory.GetDirectories(modsDir).ToList() : new List<string>();
        }
        else if (LooksLikeMod(folder))
        {
            mods = new List<string> { folder };
            var parent = Path.GetDirectoryName(folder);
            if (parent is not null && NameIs(parent, "mods") && NameIs(Path.GetDirectoryName(parent), "Contents"))
                item = Path.GetDirectoryName(Path.GetDirectoryName(parent));
        }
        else
        {
            Problem("This doesn't look like a mod folder. Choose the folder with your map's mod in it (the one holding 42 and common).");
            return new WorkshopPlan(folder, folder, "", "", findings, fixes, null, skipped, Array.Empty<string>());
        }

        var inWorkshop = item is not null && IsInside(item, workshopRoot);
        var firstMod = mods.FirstOrDefault();
        var info = firstMod is null ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) : ReadModInfo(firstMod);
        var title = info.GetValueOrDefault("name", firstMod is null ? Path.GetFileName(folder) : Path.GetFileName(firstMod));
        var description = info.GetValueOrDefault("description", "");

        string target;
        if (inWorkshop)
        {
            target = item!;
            Ok("The map is in your Workshop folder, where the game's upload screen looks for it.");
        }
        else
        {
            var name = item is not null ? Path.GetFileName(item) : Path.GetFileName(folder);
            target = Path.Combine(workshopRoot, name);
            if (Directory.Exists(target) && !File.Exists(Path.Combine(target, CopyMarkerName)))
                Problem($"Your Workshop folder already has a different folder called {name}. Rename one of them, then check again.");
            else
                fixes.Add(WorkshopFix.CopyToWorkshop);
        }

        // Contents/ layout, for items that already have one.
        if (item is not null)
        {
            var contents = Path.Combine(item, "Contents");
            var extraFolders = Directory.GetDirectories(contents).Select(Path.GetFileName)
                .Where(n => !AllowedContentsFolders.Contains(n!, StringComparer.Ordinal)).ToList();
            var extraFiles = Directory.GetFiles(contents).Select(Path.GetFileName).ToList();
            if (extraFolders.Count > 0)
                Problem($"Contents may only hold the folders mods, buildings and creative, but it also has {string.Join(", ", extraFolders)}. The game will refuse the upload.");
            if (extraFiles.Count > 0)
                Problem($"Contents may only hold folders, but it has {string.Join(", ", extraFiles.Take(3))}. Move {(extraFiles.Count == 1 ? "it" : "them")} into the mod folder or out of Contents.");
            var modsDir = Path.Combine(contents, "mods");
            if (Directory.Exists(modsDir))
            {
                var stray = Directory.GetFiles(modsDir).Select(Path.GetFileName).ToList();
                if (stray.Count > 0)
                    Problem($"Contents\\mods may only hold mod folders, but it has {string.Join(", ", stray.Take(3))}.");
            }
            if (mods.Count == 0)
                Problem("Contents\\mods has no mod folder in it.");
        }

        // Files the game refuses, and files players don't need.
        var blocked = new List<string>();
        var source = new List<string>();
        foreach (var mod in mods)
        {
            foreach (var (file, reason) in FilesToSkip(mod))
            {
                var relative = Path.GetRelativePath(mod, file);
                if (reason == SkipReason.Blocked)
                    blocked.Add(relative);
                else
                    source.Add(relative);
                skipped.Add((Path.Combine(Path.GetFileName(mod), relative),
                    reason == SkipReason.Blocked ? "the game won't upload this file type" : "only needed for editing"));
            }
        }
        if (blocked.Count > 0)
        {
            var list = string.Join(", ", blocked.Take(3)) + (blocked.Count > 3 ? ", ..." : "");
            if (inWorkshop)
                Problem($"The game won't upload these file types (.exe, .dll, .zip and similar): {list}. Move them out of the mod folder.");
            else
                Warn($"The game won't upload these file types, so the copy leaves them out: {list}.");
        }
        if (source.Count > 0)
        {
            var list = string.Join(", ", source.Take(3)) + (source.Count > 3 ? ", ..." : "");
            if (inWorkshop)
                Warn($"The mod holds editing files players don't need ({list}). They'd be uploaded too and make the download bigger. Move them to your project folder if you like.");
            else
                Ok($"The copy leaves out {source.Count} editing file{(source.Count == 1 ? "" : "s")} players don't need.");
        }

        // preview.png
        string? previewSource = null;
        var preview = item is null ? null : Path.Combine(item, "preview.png");
        var previewState = preview is null ? PreviewState.Missing : CheckPreview(preview);
        if (previewState == PreviewState.Fine)
        {
            if (LooksLikePlaceholder(preview!))
                Warn("preview.png is still the wizard's plain placeholder. It works, but a picture of your map will get more players. Replace preview.png (256 x 256) with your own.");
            else
                Ok("The Workshop picture (preview.png) is the right size.");
        }
        else
        {
            previewSource = PreviewCandidates(item, mods).FirstOrDefault(p => CanRead(p));
            var why = previewState switch
            {
                PreviewState.Missing => "There's no Workshop picture (preview.png) yet",
                PreviewState.WrongSize => "The Workshop picture (preview.png) isn't 256 x 256, so the game will refuse it",
                PreviewState.TooBig => "The Workshop picture (preview.png) is over 1000 KB, so the game will refuse it",
                _ => "The game can't read preview.png as a PNG picture",
            };
            if (previewSource is not null)
            {
                fixes.Add(WorkshopFix.MakePreview);
                Ok($"{why}. The wizard will make one from {Path.GetFileName(previewSource)}.");
            }
            else if (fixes.Contains(WorkshopFix.CopyToWorkshop))
            {
                // The copy can go ahead; the picture is needed before upload.
                Warn($"{why}, and the map has no picture to make one from. After preparing, save a 256 x 256 PNG called preview.png in {target}.");
            }
            else
            {
                Problem($"{why}. Save a 256 x 256 PNG called preview.png in {target}, then check again.");
            }
        }

        // workshop.txt
        var txtFolder = item ?? target;
        var txt = ReadWorkshopTxt(Path.Combine(txtFolder, WorkshopTxtName));
        if (txt is null)
        {
            fixes.Add(WorkshopFix.WriteWorkshopTxt);
        }
        else
        {
            var unknown = txt.Tags.Where(t => !KnownTags.Contains(t, StringComparer.Ordinal)).ToList();
            if (unknown.Count > 0)
                Warn($"workshop.txt has tags the game doesn't offer ({string.Join(", ", unknown)}). Steam ignores them.");
            else if (!txt.Tags.Contains("Build 42") || !txt.Tags.Contains("Map"))
                Warn("Tick the Build 42 and Map tags on the upload screen, so players searching for maps find it.");
            if (txt.Id is not null)
                Ok($"This map is already on the Workshop (item {txt.Id}). Uploading again updates it.");
        }

        // A conversion is someone else's work.
        if (item is not null && File.Exists(Path.Combine(item, Build41Converter.MarkerFileName)))
            Warn("This is a conversion of someone else's map. Ask the original author before you publish it, and credit them in the description.");

        return new WorkshopPlan(folder, target, title, description, findings, fixes, previewSource, skipped, mods);
    }

    /// <summary>Carries out the plan's fixes and returns the Workshop item folder.</summary>
    public static string Apply(WorkshopPlan plan)
    {
        var item = plan.ItemFolder;
        if (plan.Fixes.Contains(WorkshopFix.CopyToWorkshop))
            CopyToWorkshop(plan);

        if (plan.Fixes.Contains(WorkshopFix.MakePreview) && plan.PreviewSource is not null)
        {
            // The copy may have brought a bad preview.png along; read the source before replacing it.
            var bytes = File.ReadAllBytes(plan.PreviewSource);
            WritePreview(bytes, Path.Combine(item, "preview.png"));
        }

        if (plan.Fixes.Contains(WorkshopFix.WriteWorkshopTxt) && !File.Exists(Path.Combine(item, WorkshopTxtName)))
            WriteWorkshopTxt(Path.Combine(item, WorkshopTxtName), plan.Title, plan.Description, DefaultTags);

        return item;
    }

    private static void CopyToWorkshop(WorkshopPlan plan)
    {
        var item = plan.ItemFolder;
        var contents = Path.Combine(item, "Contents");
        if (Directory.Exists(item))
        {
            // Only ever replace a copy the wizard made itself. workshop.txt holds
            // the published item id, so it stays.
            if (!File.Exists(Path.Combine(item, CopyMarkerName)))
                throw new IOException($"{item} already exists and wasn't made by the wizard.");
            if (Directory.Exists(contents))
                Directory.Delete(contents, recursive: true);
        }
        Directory.CreateDirectory(contents);

        foreach (var mod in plan.ModFolders)
        {
            var skip = FilesToSkip(mod).Select(s => s.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
            CopyTree(mod, Path.Combine(contents, "mods", Path.GetFileName(mod)), skip);
        }

        // Bring the item's own extras along when the source was a whole Workshop item.
        var sourceItem = Directory.Exists(Path.Combine(plan.Source, "Contents")) ? plan.Source : null;
        if (sourceItem is not null)
        {
            foreach (var extra in new[] { "buildings", "creative" })
            {
                var from = Path.Combine(sourceItem, "Contents", extra);
                if (Directory.Exists(from))
                    CopyTree(from, Path.Combine(contents, extra), new HashSet<string>());
            }
            foreach (var file in new[] { "preview.png", WorkshopTxtName })
            {
                var from = Path.Combine(sourceItem, file);
                var to = Path.Combine(item, file);
                if (File.Exists(from) && !(file == WorkshopTxtName && File.Exists(to)))
                    File.Copy(from, to, overwrite: true);
            }
        }

        File.WriteAllText(Path.Combine(item, CopyMarkerName),
            $"Copied here by PZ Map Wizard from {plan.Source}.\nThe wizard replaces the Contents folder when you prepare the map again.\n");
    }

    private static void CopyTree(string from, string to, HashSet<string> skip)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from))
        {
            if (!skip.Contains(file))
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
        }
        foreach (var dir in Directory.EnumerateDirectories(from))
        {
            if (!SourceFolders.Contains(Path.GetFileName(dir).ToLowerInvariant()))
                CopyTree(dir, Path.Combine(to, Path.GetFileName(dir)), skip);
        }
    }

    private enum SkipReason { Blocked, Source }

    private static IEnumerable<(string File, SkipReason Reason)> FilesToSkip(string mod)
    {
        var pending = new Stack<string>();
        pending.Push(mod);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                if (SourceFolders.Contains(Path.GetFileName(sub).ToLowerInvariant()))
                {
                    foreach (var file in Directory.EnumerateFiles(sub, "*", SearchOption.AllDirectories))
                        yield return (file, SkipReason.Source);
                }
                else
                {
                    pending.Push(sub);
                }
            }
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                var name = Path.GetFileName(file).ToLowerInvariant();
                var ext = Path.GetExtension(name);
                // The game lets its own pyramid.zip through.
                if (BlockedExtensions.Contains(ext) && name != "pyramid.zip")
                    yield return (file, SkipReason.Blocked);
                else if (SourceExtensions.Contains(ext) || JunkFiles.Contains(name))
                    yield return (file, SkipReason.Source);
            }
        }
    }

    public enum PreviewState { Fine, Missing, WrongSize, TooBig, Unreadable }

    public static PreviewState CheckPreview(string path)
    {
        if (!File.Exists(path))
            return PreviewState.Missing;
        if (new FileInfo(path).Length > MaxPreviewBytes)
            return PreviewState.TooBig;
        using var codec = SKCodec.Create(path);
        if (codec is null || codec.EncodedFormat != SKEncodedImageFormat.Png)
            return PreviewState.Unreadable;
        return codec.Info.Width == PreviewSize && codec.Info.Height == PreviewSize ? PreviewState.Fine : PreviewState.WrongSize;
    }

    /// <summary>
    /// The wizard's placeholder pictures: a flat dark background with the title
    /// in the middle. Any real picture is very unlikely to have that exact colour
    /// in all four corners.
    /// </summary>
    public static bool LooksLikePlaceholder(string path)
    {
        using var bitmap = SKBitmap.Decode(path);
        if (bitmap is null)
            return false;
        var back = new SKColor(0x2B, 0x2F, 0x2A);
        var w = bitmap.Width - 1;
        var h = bitmap.Height - 1;
        return new[] { bitmap.GetPixel(0, 0), bitmap.GetPixel(w, 0), bitmap.GetPixel(0, h), bitmap.GetPixel(w, h) }
            .All(c => c.Red == back.Red && c.Green == back.Green && c.Blue == back.Blue);
    }

    /// <summary>Pictures a preview can be made from, best first.</summary>
    private static IEnumerable<string> PreviewCandidates(string? item, List<string> mods)
    {
        if (item is not null)
            yield return Path.Combine(item, "preview.png");
        foreach (var mod in mods)
        {
            var info = ReadModInfo(mod);
            if (info.TryGetValue("poster", out var poster) && poster.Length > 0)
            {
                yield return Path.Combine(mod, "42", poster);
                yield return Path.Combine(mod, poster);
            }
            yield return Path.Combine(mod, "42", "poster.png");
            yield return Path.Combine(mod, "poster.png");
            foreach (var root in new[] { Path.Combine(mod, "common", "media", "maps"), Path.Combine(mod, "42", "media", "maps"), Path.Combine(mod, "media", "maps") })
            {
                if (!Directory.Exists(root))
                    continue;
                foreach (var map in Directory.GetDirectories(root))
                    yield return Path.Combine(map, "thumb.png");
            }
        }
    }

    private static bool CanRead(string path)
    {
        if (!File.Exists(path))
            return false;
        using var codec = SKCodec.Create(path);
        return codec is not null && codec.Info.Width >= 64 && codec.Info.Height >= 64;
    }

    /// <summary>
    /// Scales a picture to fill 256 x 256, trimming the longer side evenly
    /// rather than squashing it, and saves it as PNG.
    /// </summary>
    public static void WritePreview(byte[] sourcePicture, string target)
    {
        using var source = SKBitmap.Decode(sourcePicture) ?? throw new InvalidDataException("The picture couldn't be read.");
        var side = Math.Min(source.Width, source.Height);
        var crop = SKRectI.Create((source.Width - side) / 2, (source.Height - side) / 2, side, side);
        using var square = new SKBitmap(side, side, SKColorType.Bgra8888, SKAlphaType.Premul);
        if (!source.ExtractSubset(square, crop))
            throw new InvalidDataException("The picture couldn't be cropped.");
        using var scaled = square.Resize(new SKImageInfo(PreviewSize, PreviewSize, SKColorType.Bgra8888, SKAlphaType.Premul),
            new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var image = SKImage.FromBitmap(scaled);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using var file = File.Create(target);
        data.SaveTo(file);
    }

    public sealed record WorkshopTxt(string? Id, string Title, IReadOnlyList<string> Tags, string Visibility);

    /// <summary>Reads workshop.txt the way the game does: key=value lines, # and // comments, tags split on ';'.</summary>
    public static WorkshopTxt? ReadWorkshopTxt(string path)
    {
        if (!File.Exists(path))
            return null;
        string? id = null;
        var title = "";
        var visibility = "public";
        var tags = new List<string>();
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal))
                continue;
            if (line.StartsWith("id=", StringComparison.Ordinal))
                id = line[3..].Trim() is { Length: > 0 } v ? v : null;
            else if (line.StartsWith("title=", StringComparison.Ordinal))
                title = line[6..];
            else if (line.StartsWith("tags=", StringComparison.Ordinal))
                tags.AddRange(line[5..].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            else if (line.StartsWith("visibility=", StringComparison.Ordinal))
                visibility = line[11..];
        }
        return new WorkshopTxt(id, title, tags, visibility);
    }

    /// <summary>Writes workshop.txt in the game's own format. No id: the game adds it after the first upload.</summary>
    public static void WriteWorkshopTxt(string path, string title, string description, IEnumerable<string> tags)
    {
        var sb = new StringBuilder();
        sb.Append("version=1\n");
        sb.Append("title=").Append(OneLine(title)).Append('\n');
        var lines = description.Replace("\r", "").Split('\n');
        foreach (var line in lines)
            sb.Append("description=").Append(line).Append('\n');
        sb.Append("tags=").Append(string.Join(';', tags)).Append('\n');
        sb.Append("visibility=public\n");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static string OneLine(string s) => s.Replace("\r", " ").Replace("\n", " ").Trim();

    private static bool LooksLikeMod(string folder) =>
        File.Exists(Path.Combine(folder, "42", "mod.info")) || File.Exists(Path.Combine(folder, "mod.info"))
        || Directory.Exists(Path.Combine(folder, "common"));

    private static Dictionary<string, string> ReadModInfo(string mod)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var file = new[] { Path.Combine(mod, "42", "mod.info"), Path.Combine(mod, "mod.info") }.FirstOrDefault(File.Exists);
        if (file is null)
            return values;
        foreach (var line in File.ReadLines(file))
        {
            var eq = line.IndexOf('=');
            if (eq <= 0)
                continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            // mod.info may repeat description= for more lines.
            values[key] = key.Equals("description", StringComparison.OrdinalIgnoreCase) && values.TryGetValue(key, out var earlier)
                ? earlier + "\n" + value
                : value;
        }
        return values;
    }

    private static bool NameIs(string? path, string name) =>
        path is not null && string.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase);

    private static bool IsInside(string path, string root)
    {
        var relative = Path.GetRelativePath(root, path);
        return relative != "." && !relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative)
               && !relative.Contains(Path.DirectorySeparatorChar);
    }
}
