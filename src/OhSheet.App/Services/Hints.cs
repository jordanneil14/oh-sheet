namespace OhSheet.App.Services;

/// <summary>
/// Whether the table shows the controls hint at the bottom of the screen. On by default; closing the hint with its ✕
/// turns it off, and Settings turns it back on. Kept on the phone like the other settings.
/// </summary>
public static class Hints
{
    private const string ShowKey = "settings.hints";

    public static bool Show
    {
        get => Preferences.Default.Get(ShowKey, true);
        set => Preferences.Default.Set(ShowKey, value);
    }
}
