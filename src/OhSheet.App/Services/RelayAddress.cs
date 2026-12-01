namespace OhSheet.App.Services;

/// <summary>
/// Where the relay server is: the hosted relay (<see cref="Hosted"/>) over HTTPS, in every build. Debug builds can be
/// pointed at one running on the developer's PC instead (src/OhSheet.Relay, port 5280) in Settings: <see cref="Local"/>
/// ("localhost" from the Windows app, 10.0.2.2 from the Android emulator), or the PC's Wi-Fi address from a phone.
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

    /// <summary>Whether this build can reach a relay at all: always in debug builds (a local one can be set), and in
    /// release builds while one is hosted.</summary>
#if DEBUG
    public static bool Available => true;
#else
    public static bool Available => Hosted is not null;
#endif

    /// <summary>The relay to use unless Settings says otherwise.</summary>
    public static string Default => Hosted ?? Local;

    /// <summary>The relay on the developer's PC, as this device reaches it: the emulator calls the PC 10.0.2.2.</summary>
    public static string Local =>
        DeviceInfo.Platform == DevicePlatform.Android ? $"http://10.0.2.2:{Port}/relay" : $"http://localhost:{Port}/relay";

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
