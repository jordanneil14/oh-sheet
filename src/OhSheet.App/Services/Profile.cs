using System.Text.RegularExpressions;

namespace OhSheet.App.Services;

/// <summary>
/// The player's profile, kept on the phone only (spec: Identity, Privacy): a display name and a built-in avatar.
/// </summary>
public sealed partial class Profile
{
    private const string NameKey = "profile.name";
    private const string LookKey = "profile.look";

    public string? Name => Preferences.Default.Get<string?>(NameKey, null);
    public AvatarLook Look => AvatarLook.Decode(Preferences.Default.Get<string?>(LookKey, null));
    public bool Exists => !string.IsNullOrWhiteSpace(Name);

    public void Save(string name, AvatarLook look)
    {
        Preferences.Default.Set(NameKey, name.Trim());
        Preferences.Default.Set(LookKey, look.Encode());
    }

    /// <summary>Reset profile (Settings): clears the name and avatar. The unlock and free-game count are kept.</summary>
    public void Reset()
    {
        Preferences.Default.Remove(NameKey);
        Preferences.Default.Remove(LookKey);
        Preferences.Default.Remove("profile.avatar");   // the old emoji avatar setting
    }

    /// <summary>Why a display name can't be used, or null if it's fine.</summary>
    public static string? CheckName(string? raw)
    {
        var name = raw?.Trim() ?? "";
        if (name.Length < 2) return "Use at least 2 characters.";
        if (name.Length > 16) return "Use 16 characters or fewer.";
        if (EmailLike().IsMatch(name)) return "Names can't include an email address.";
        if (PhoneLike().IsMatch(name)) return "Names can't include a phone number.";
        var squashed = new string(name.ToLowerInvariant().Where(char.IsLetter).ToArray());
        if (Blocked.Any(squashed.Contains)) return "Please choose a different name.";
        return null;
    }

    [GeneratedRegex(@"\S+@\S+")]
    private static partial Regex EmailLike();

    [GeneratedRegex(@"(\d[\s\-]*){6,}")]
    private static partial Regex PhoneLike();

    // A starter list; the real filter needs a maintained word list before launch.
    private static readonly string[] Blocked =
        ["fuck", "shit", "cunt", "bitch", "bastard", "wank", "twat", "piss", "dick", "cock", "pussy", "slut", "whore", "nigg", "fag", "retard", "arse", "bollock"];
}
