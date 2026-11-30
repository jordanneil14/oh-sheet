namespace OhSheet.App.Services;

/// <summary>
/// 10 free games, then a one-off £0.99 unlock (spec: Social and monetisation). The count is kept on the phone, so a
/// reinstall resets it; the unlock itself comes from the store and is brought back by Restore purchases.
/// </summary>
public sealed class Unlock(IPurchases purchases)
{
    public const int FreeGames = 10;
    private const string PlayedKey = "unlock.gamesPlayed";
    private const string UnlockedKey = "unlock.unlocked";

    /// <summary>
    /// Temporary: the whole game is unlocked for everyone while it's being built and tested, so there's no free-game
    /// count and no paywall. Set to false to bring back the 10 free games and the £0.99 unlock.
    /// </summary>
    public const bool UnlockedForNow = true;

    public int GamesPlayed => Preferences.Default.Get(PlayedKey, 0);
    public bool IsUnlocked => UnlockedForNow || Preferences.Default.Get(UnlockedKey, false);
    public int FreeGamesLeft => Math.Max(0, FreeGames - GamesPlayed);
    public bool CanStartGame => IsUnlocked || FreeGamesLeft > 0;

    /// <summary>A game counts once it is dealt, whether it is finished, forfeited or abandoned.</summary>
    public void RecordGameDealt()
    {
        if (!IsUnlocked) Preferences.Default.Set(PlayedKey, GamesPlayed + 1);
    }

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
}

public sealed record PurchaseResult(bool Unlocked, string? Message);

/// <summary>The App Store / Google Play purchase of the £0.99 unlock.</summary>
public interface IPurchases
{
    Task<PurchaseResult> BuyUnlockAsync();
    Task<PurchaseResult> RestoreAsync();
}

/// <summary>
/// Placeholder until the store products are set up (Google Play Billing, StoreKit). It never unlocks.
/// </summary>
public sealed class StorePurchasesNotSetUp : IPurchases
{
    private static readonly PurchaseResult NotYet = new(false, "Store purchases aren't set up yet.");
    public Task<PurchaseResult> BuyUnlockAsync() => Task.FromResult(NotYet);
    public Task<PurchaseResult> RestoreAsync() => Task.FromResult(NotYet);
}
