namespace OhSheet.App.Services;

/// <summary>
/// Where the relay server is. Release builds use the hosted relay (<see cref="Hosted"/>) over HTTPS. Debug builds
/// default to one running on the developer's PC (src/OhSheet.Relay, port 5280): "localhost" from the Windows app, and
/// 10.0.2.2, the emulator's name for the PC, from the Android emulator. A real phone on the same Wi-Fi needs the PC's
/// own address, and any debug build can be pointed at the hosted relay; both are set in Settings.
/// </summary>
public sealed class RelayAddress
{
    private const string Key = "relay.url";
    public const int Port = 5280;

    /// <summary>
    /// The hosted relay on Fly.io (see src/OhSheet.Relay/README.md). Release builds always use it; set it to null to lock
    /// private rooms in release builds again.
    /// </summary>
    public static readonly string? Hosted = "https://oh-sheet-relay.fly.dev/relay";

    /// <summary>Whether this build can reach a relay at all: always in debug builds, and in release once it's hosted.</summary>
#if DEBUG
    public static bool Available => true;
#else
    public static bool Available => Hosted is not null;
#endif

    public static string Default =>
#if DEBUG
        DeviceInfo.Platform == DevicePlatform.Android ? $"http://10.0.2.2:{Port}/relay" : $"http://localhost:{Port}/relay";
#else
        Hosted ?? "";
#endif

    /// <summary>The relay to use: in debug builds the address set in Settings, otherwise the default.</summary>
    public string Url =>
#if DEBUG
        Preferences.Default.Get<string?>(Key, null) is { Length: > 0 } custom ? custom : Default;
#else
        Default;   // release builds always use the hosted relay
#endif

    /// <summary>The address set in Settings, or an empty string for the default.</summary>
    public string Custom
    {
        get => Preferences.Default.Get(Key, "");
        set
        {
            if (string.IsNullOrWhiteSpace(value)) Preferences.Default.Remove(Key);
            else Preferences.Default.Set(Key, Normalise(value));
        }
    }

    /// <summary>"192.168.1.20" becomes "http://192.168.1.20:5280/relay"; a full address is kept as it is.</summary>
    public static string Normalise(string value)
    {
        var v = value.Trim();
        if (v.Contains("://")) return v;
        if (!v.Contains(':')) v += $":{Port}";
        return $"http://{v}/relay";
    }
}
