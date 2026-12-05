namespace PzMapWizard.Core.Packs;

/// <summary>
/// Splits a sprite name like floors_exterior_natural_01_042 into its tileset
/// (floors_exterior_natural_01) and tile index (42), the same way TileZed's
/// BuildingTilesMgr::parseTileName does.
/// </summary>
public static class TileName
{
    public static bool TryParse(string name, out string tileset, out int index)
    {
        tileset = "";
        index = -1;
        var underscore = name.LastIndexOf('_');
        if (underscore <= 0 || underscore == name.Length - 1)
            return false;

        var number = name[(underscore + 1)..];
        if (!number.All(char.IsAsciiDigit) ||
            !int.TryParse(number, out index) || index < 0)
        {
            index = -1;
            return false;
        }
        tileset = name[..underscore];
        return true;
    }
}
