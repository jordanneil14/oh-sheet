namespace OhSheet.App.Services;

/// <summary>
/// Solo play against bots is free and unlimited. Private rooms (online play) need a one-off £0.99 unlock (spec: Social
/// and monetisation). The unlock comes from the store: Restore purchase brings it back on a new phone or after a
/// reinstall, and a promo code redeemed in the store shows up by itself at the next launch.
/// </summary>
public sealed class Unlock(IPurchases purchases)
{
    private const string UnlockedKey = "unlock.unlocked";

    /// <summary>
    /// Set to true to unlock online play for everyone (no paywall), for example in a test build for
    /// friends who can't buy through Google Play. Off: private rooms are locked until the £0.99 unlock.
    /// </summary>
    public const bool UnlockedForNow = false;

    public bool IsUnlocked => UnlockedForNow || Preferences.Default.Get(UnlockedKey, false);
    /// <summary>Whether this phone may host or join a room. Solo play is never limited.</summary>
    public bool CanPlayOnline => IsUnlocked;

    public async Task<string?> BuyAsync()
    {
        var result = await purchases.BuyUnlockAsync();
        if (result.Unlocked) Preferences.Default.Set(UnlockedKey, true);
        return result.Message;
    }

    public async Task<string?> RestoreAsync()
    {
        var result = await purchases.RestoreAsync();
        if (result.Unlocked) Preferences.Default.Set(UnlockedKey, true);
        return result.Message;
    }

    /// <summary>
    /// Checks the store quietly for an unlock this phone doesn't know about yet: one redeemed with a promo code in the
    /// Play Store, a payment that has just gone through, or a purchase made before a reinstall. Returns true if it
    /// unlocked. Run once at start-up; it never shows anything.
    /// </summary>
    public async Task<bool> RefreshAsync()
    {
        if (IsUnlocked) return false;
        var result = await purchases.RestoreAsync();
        if (result.Unlocked) Preferences.Default.Set(UnlockedKey, true);
        return result.Unlocked;
    }

    /// <summary>The price as the store shows it to this player (in their currency), or null if the store can't say.</summary>
    public Task<string?> PriceAsync() => purchases.PriceAsync();
}

public sealed record PurchaseResult(bool Unlocked, string? Message);

/// <summary>The App Store / Google Play purchase of the £0.99 unlock.</summary>
public interface IPurchases
{
    Task<PurchaseResult> BuyUnlockAsync();
    Task<PurchaseResult> RestoreAsync();
    Task<string?> PriceAsync();
}

/// <summary>
/// For builds that aren't sold through a store (Windows): it never unlocks.
/// </summary>
public sealed class StorePurchasesNotSetUp : IPurchases
{
    private static readonly PurchaseResult NotYet = new(false, "Purchases aren't available in this version of the app.");
    public Task<PurchaseResult> BuyUnlockAsync() => Task.FromResult(NotYet);
    public Task<PurchaseResult> RestoreAsync() => Task.FromResult(NotYet);
    public Task<string?> PriceAsync() => Task.FromResult<string?>(null);
}
