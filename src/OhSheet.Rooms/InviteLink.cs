namespace OhSheet.Rooms;

/// <summary>
/// Invite links to a private room. The link the host sends is a web page (<see cref="For"/>), so it works in any chat
/// app: on an Android phone with Oh Sheet! it opens the app straight into the room (through the <c>ohsheet://join/ABCD</c>
/// address the page hands over), and otherwise it shows the code and where to get the app.
/// </summary>
public static class InviteLink
{
    /// <summary>The invite page on the developer's website, alongside the privacy policy.</summary>
    public const string Page = "https://jordanneil14.github.io/oh-sheet/join/";

    /// <summary>The app's own address scheme, which the invite page uses to open the app.</summary>
    public const string Scheme = "ohsheet";

    // The same letters the relay makes codes from: no vowels, nothing that looks like a number.
    private const string CodeLetters = "BCDFGHJKLMNPQRSTVWXZ";

    /// <summary>The link to send for room <paramref name="code"/>.</summary>
    public static string For(string code) => $"{Page}?code={code}";

    /// <summary>
    /// The room code in a link that opened the app (<c>ohsheet://join/ABCD</c>, or the invite page itself), or null if
    /// it isn't an invite or the code can't be one of ours.
    /// </summary>
    public static string? CodeFrom(string? link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri)) return null;
        string? code = null;
        if (uri.Scheme == Scheme && uri.Host == "join") code = uri.AbsolutePath.Trim('/');
        else if (uri.Scheme == Uri.UriSchemeHttps && link!.StartsWith(Page, StringComparison.OrdinalIgnoreCase))
            code = uri.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2))
                .FirstOrDefault(p => p.Length == 2 && p[0] == "code")?[1];
        code = code?.Trim().ToUpperInvariant();
        return code is { Length: 4 } && code.All(CodeLetters.Contains) ? code : null;
    }
}
