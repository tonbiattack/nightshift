namespace Nightshift.App;

internal static class TrayIconCache
{
    private static readonly Dictionary<IconState, Icon> Icons = new();

    internal static Icon Get(IconState state)
    {
        if (!Icons.TryGetValue(state, out var icon))
        {
            icon = TrayIconFactory.Create(state);
            Icons[state] = icon;
        }

        return icon;
    }
}
