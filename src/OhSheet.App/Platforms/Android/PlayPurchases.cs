using Android.BillingClient.Api;

namespace OhSheet.App.Services;

/// <summary>
/// The £0.99 online unlock through Google Play Billing (Billing Library 8): a one-time product, <see cref="ProductId"/>,
/// set up in the Play Console. Promo codes for it, redeemed in the Play Store or on the purchase sheet, arrive here as
/// ordinary purchases. Purchases are checked on the phone only; there is no server to check them against.
/// </summary>
public sealed class PlayPurchases : IPurchases
{
    /// <summary>The product's id in the Play Console (Monetize → One-time products).</summary>
    public const string ProductId = "unlock_online";

    private BillingClient? _client;
    private TaskCompletionSource<(BillingResult Result, IList<Purchase>? Purchases)>? _buying;

    public async Task<string?> PriceAsync()
    {
        try
        {
            var client = await ConnectAsync();
            return client is null ? null : (await ProductAsync(client))?.GetOneTimePurchaseOfferDetails()?.FormattedPrice;
        }
        catch (Exception e)
        {
            Console.WriteLine($"OhSheet: couldn't get the unlock's price: {e}");
            return null;
        }
    }

    public async Task<PurchaseResult> BuyUnlockAsync()
    {
        try
        {
            if (await ConnectAsync() is not { } client) return CantReachPlay;
            if (await ProductAsync(client) is not { } product)
                return new(false, "The unlock isn't available in the store yet. Try again later.");
            if (Platform.CurrentActivity is not { } activity) return CantReachPlay;

            var flow = BillingFlowParams.NewBuilder()
                .SetProductDetailsParamsList([BillingFlowParams.ProductDetailsParams.NewBuilder().SetProductDetails(product).Build()])
                .Build();
            var buying = _buying = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var launched = client.LaunchBillingFlow(activity, flow);
            if (launched.ResponseCode == BillingResponseCode.ItemAlreadyOwned) return await RestoreAsync();
            if (launched.ResponseCode != BillingResponseCode.Ok) return Failed(launched);

            // Google Play's own sheet is showing; its answer comes back through OnPurchasesUpdated.
            var (result, purchases) = await buying.Task;
            return result.ResponseCode switch
            {
                BillingResponseCode.Ok => await SettleAsync(client, purchases) ?? Failed(result),
                BillingResponseCode.UserCancelled => new(false, null),
                BillingResponseCode.ItemAlreadyOwned => await RestoreAsync(),
                _ => Failed(result),
            };
        }
        catch (Exception e)
        {
            Console.WriteLine($"OhSheet: the purchase failed: {e}");
            return CantReachPlay;
        }
    }

    public async Task<PurchaseResult> RestoreAsync()
    {
        try
        {
            if (await ConnectAsync() is not { } client) return CantReachPlay;
            var owned = await client.QueryPurchasesAsync(
                QueryPurchasesParams.NewBuilder().SetProductType(BillingClient.ProductType.Inapp).Build());
            if (owned.Result.ResponseCode != BillingResponseCode.Ok) return Failed(owned.Result);
            return await SettleAsync(client, owned.Purchases)
                ?? new(false, "No unlock found for the Google account on this phone.");
        }
        catch (Exception e)
        {
            Console.WriteLine($"OhSheet: restoring purchases failed: {e}");
            return CantReachPlay;
        }
    }

    /// <summary>
    /// The unlock among <paramref name="purchases"/>, if any. A completed purchase is acknowledged (Google refunds ones
    /// that aren't within 3 days) and unlocks; one still being paid for (cash at a shop, say) says so and unlocks later.
    /// </summary>
    private static async Task<PurchaseResult?> SettleAsync(BillingClient client, IList<Purchase>? purchases)
    {
        var unlock = purchases?.FirstOrDefault(p => p.Products.Contains(ProductId));
        if (unlock is null) return null;
        if (unlock.PurchaseState == PurchaseState.Pending)
            return new(false, "Your payment is still going through. Online play unlocks as soon as it's done.");
        if (unlock.PurchaseState != PurchaseState.Purchased) return null;

        if (!unlock.IsAcknowledged)
        {
            var acknowledged = await client.AcknowledgePurchaseAsync(
                AcknowledgePurchaseParams.NewBuilder().SetPurchaseToken(unlock.PurchaseToken).Build());
            if (acknowledged.ResponseCode != BillingResponseCode.Ok)
                Console.WriteLine($"OhSheet: acknowledging the unlock failed ({acknowledged.ResponseCode}); it's retried on the next launch.");
        }
        return new(true, null);
    }

    private async Task<BillingClient?> ConnectAsync()
    {
        if (_client is { IsReady: true }) return _client;
        if (_client is null)
        {
            var builder = BillingClient.NewBuilder(Android.App.Application.Context);
            builder.SetListener(OnPurchasesUpdated);
            builder.EnablePendingPurchases(PendingPurchasesParams.NewBuilder().EnableOneTimeProducts().Build());
            _client = builder.Build();
        }
        var result = await _client.StartConnectionAsync(() => { });
        return result.ResponseCode == BillingResponseCode.Ok ? _client : null;
    }

    private static async Task<ProductDetails?> ProductAsync(BillingClient client)
    {
        var query = QueryProductDetailsParams.NewBuilder()
            .SetProductList([QueryProductDetailsParams.Product.NewBuilder().SetProductId(ProductId).SetProductType(BillingClient.ProductType.Inapp).Build()])
            .Build();
        var found = await client.QueryProductDetailsAsync(query);
        return found.ProductDetailsList?.FirstOrDefault();
    }

    private void OnPurchasesUpdated(BillingResult result, IList<Purchase>? purchases) => _buying?.TrySetResult((result, purchases));

    private static readonly PurchaseResult CantReachPlay = new(false, "Couldn't reach Google Play. Check your connection and try again.");

    private static PurchaseResult Failed(BillingResult result)
    {
        Console.WriteLine($"OhSheet: Google Play said {result.ResponseCode}: {result.DebugMessage}");
        return new(false, "Google Play couldn't complete that. Try again in a moment.");
    }
}
