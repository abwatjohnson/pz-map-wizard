using PzMapWizard.Core.Steam;

namespace PzMapWizard.Core.Tests;

public class VdfParserTests
{
    [Fact]
    public void ParsesNestedObjectsEscapesAndComments()
    {
        var root = VdfParser.Parse("""
            // comment
            "a"
            {
                "path"  "C:\\Program Files (x86)\\Steam"
                "quote" "say \"hi\""
                "inner" { "k" "v" }
            }
            """);

        var a = root["a"]!;
        Assert.Equal(@"C:\Program Files (x86)\Steam", a["path"]!.Value);
        Assert.Equal("say \"hi\"", a["quote"]!.Value);
        Assert.Equal("v", a["inner"]!["k"]!.Value);
    }

    [Fact]
    public void KeysAreCaseInsensitive()
    {
        var root = VdfParser.Parse("\"LibraryFolders\" { \"0\" \"x\" }");
        Assert.NotNull(root["libraryfolders"]);
    }

    [Fact]
    public void ThrowsOnUnclosedObject()
    {
        Assert.Throws<FormatException>(() => VdfParser.Parse("\"a\" { \"b\" \"c\""));
    }
}
