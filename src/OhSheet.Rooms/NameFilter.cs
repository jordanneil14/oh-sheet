using System.Globalization;
using System.Text;

namespace OhSheet.Rooms;

/// <summary>
/// Keeps rude display names out of the game (spec: Identity, a 3+ age rating). Used when a player makes their
/// profile, and again by the host's phone on every name a guest sends, so an old or modified app can't get one
/// past it.
/// </summary>
/// <remarks>
/// <para>Names are checked as they'd be read: case, accents, spaces and dots are ignored, look-alike digits and
/// symbols count as letters (5h1t, @ss, $lut), and stretched letters are squashed (fuuuck, diiick).</para>
/// <para>Two lists, to keep real names safe (the Scunthorpe problem). <see cref="Anywhere"/> words are blocked even
/// inside other words, so they're ones no ordinary name contains. <see cref="WholeWords"/> are only blocked as a word
/// of their own, or as the whole name: "Dick" and "Big Dick" are blocked, but Dickens, Hancock, Cassie, Titus,
/// Sexton and Fagan are fine. Camel case splits words too (BigDick). <see cref="Allowed"/> rescues the few real
/// names that contain a blocked word.</para>
/// </remarks>
public static class NameFilter
{
    /// <summary>The name a guest is shown as when the one they sent is rude.</summary>
    public const string Replacement = "Player";

    /// <summary>Blocked wherever they appear.</summary>
    private static readonly string[] Anywhere =
    [
        "fuck", "fck", "phuck", "shit", "cunt", "bitch", "bastard", "wank", "twat", "pussy", "slut", "whore",
        "nigger", "nigga", "retard", "bollock", "dildo", "porn", "penis", "vagina", "hitler", "motherf", "jizz",
        "dickhead", "asshole", "arsehole", "tosser", "bellend", "spastic", "faggot", "blowjob", "handjob",
        "nipple", "testicle", "scrotum", "clitoris", "orgasm", "masturbat",
    ];

    /// <summary>Blocked only as a word on its own, or as the whole name.</summary>
    private static readonly HashSet<string> WholeWords =
    [
        "ass", "arse", "arses", "asses", "dick", "dicks", "cock", "cocks", "tit", "tits", "titty", "titties", "piss",
        "crap", "fag", "fags", "fuk", "sex", "sexy", "rape", "rapist", "prick", "pricks", "knob", "knobs", "boob",
        "boobs", "cum", "damn", "wtf", "stfu", "milf", "anal", "anus", "butt", "butthole", "poop", "nob", "nobs",
        "slag", "slags", "skank", "thot", "pedo", "paedo", "nonce", "kys", "nazi", "nazis", "boner", "horny", "kkk",
    ];

    /// <summary>Real names that happen to contain a blocked word; taken out before checking.</summary>
    private static readonly string[] Allowed = ["kshitij", "scunthorpe", "peniston"];

    private static readonly string[] AnywhereSquashed = [.. Anywhere.Select(w => Squash(w))];

    /// <summary>Whether <paramref name="name"/> reads as rude.</summary>
    public static bool IsRude(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;

        // The whole name with everything but letters taken out: catches "f.u.c.k", "s h i t" and "d1ck".
        var letters = Plain(name);
        foreach (var ok in Allowed) letters = letters.Replace(ok, "");
        var squashed = Squash(letters);
        for (var i = 0; i < Anywhere.Length; i++)
            if (letters.Contains(Anywhere[i]) || squashed.Contains(AnywhereSquashed[i])) return true;
        if (IsWholeWord(letters)) return true;

        // Then each word on its own: split at spaces, punctuation and camel case ("BigDick" is "Big" "Dick").
        return Words(name).Any(word => IsWholeWord(Plain(word)));
    }

    /// <summary>
    /// A blocked whole word, as written or with stretched letters cut back: "assss" to "ass", "diiick" to "dick". Runs
    /// are cut to two and to one, so double letters in a real word still count (boobs) without "Bob" matching "boob".
    /// </summary>
    private static bool IsWholeWord(string letters) =>
        letters.Length > 0 && (WholeWords.Contains(letters) || WholeWords.Contains(Squash(letters, 2)) || WholeWords.Contains(Squash(letters)));

    /// <summary>
    /// Lower case, accents gone, look-alike digits and symbols read as the letters they stand for, and only letters
    /// kept.
    /// </summary>
    private static string Plain(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;   // é → e
            var c = char.ToLowerInvariant(ch) switch
            {
                '0' => 'o', '1' or '!' or '|' => 'i', '3' => 'e', '4' or '@' => 'a', '5' or '$' => 's', '7' or '+' => 't',
                '8' => 'b', '9' => 'g',
                var other => other,
            };
            if (c is >= 'a' and <= 'z') sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Runs of the same letter cut to at most <paramref name="keep"/>: "fuuuck" reads as "fuck".</summary>
    private static string Squash(string letters, int keep)
    {
        var sb = new StringBuilder(letters.Length);
        var run = 0;
        foreach (var c in letters)
        {
            run = sb.Length > 0 && sb[^1] == c ? run + 1 : 1;
            if (run <= keep) sb.Append(c);
        }
        return sb.ToString();
    }

    private static string Squash(string letters) => Squash(letters, 1);

    /// <summary>The words in a name: split at anything that isn't a letter or look-alike, and at camel case.</summary>
    private static IEnumerable<string> Words(string name)
    {
        var word = new StringBuilder();
        char? previous = null;
        foreach (var ch in name)
        {
            var part = char.IsLetterOrDigit(ch) || ch is '@' or '$' or '!' or '|' or '+';
            var newWord = !part || (char.IsUpper(ch) && previous is { } p && char.IsLower(p));
            if (newWord && word.Length > 0)
            {
                yield return word.ToString();
                word.Clear();
            }
            if (part) word.Append(ch);
            previous = ch;
        }
        if (word.Length > 0) yield return word.ToString();
    }
}
