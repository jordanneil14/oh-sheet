namespace OhSheet.App.Services;

/// <summary>
/// Where the relay server is. There's no hosted relay yet, so debug builds talk to one running on the developer's PC
/// (src/OhSheet.Relay, port 5280): "localhost" from the Windows app, and 10.0.2.2, the emulator's name for the PC,
/// from the Android emulator. A real phone on the same Wi-Fi needs the PC's own address, set in Settings.
/// </summary>
public sealed class RelayAddress
{
    private const string Key = "relay.url";
    public const int Port = 5280;

    public static string Default =>
        DeviceInfo.Platform == DevicePlatform.Android ? $"http://10.0.2.2:{Port}/relay" : $"http://localhost:{Port}/relay";

    /// <summary>The relay to use: the address set in Settings, or the default for this device.</summary>
    public string Url => Preferences.Default.Get<string?>(Key, null) is { Length: > 0 } custom ? custom : Default;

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
