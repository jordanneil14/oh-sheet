using OhSheet.Rooms;

namespace OhSheet.App.Services;

/// <summary>
/// An invite link that opened the app (see <see cref="InviteLink"/>). Android hands the link over when the app starts
/// or is already running; the layout then takes the player to join that room, through the profile and unlock steps if
/// they still need them, and the join screen picks the code up from here.
/// </summary>
public sealed class Invites
{
    /// <summary>The room code from the last invite, until the join screen uses it.</summary>
    public string? Pending { get; private set; }

    public event Action? Arrived;

    /// <summary>A link opened the app. Ignored unless it's a real invite.</summary>
    public void Open(string? link)
    {
        if (InviteLink.CodeFrom(link) is not { } code) return;
        Pending = code;
        Arrived?.Invoke();
    }

    /// <summary>The pending invite's code, once: the join screen takes it to fill in and join.</summary>
    public string? Take()
    {
        var code = Pending;
        Pending = null;
        return code;
    }
}
