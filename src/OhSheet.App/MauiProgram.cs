using Microsoft.Extensions.Logging;
using OhSheet.App.Services;

namespace OhSheet.App;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder.UseMauiApp<App>();

		builder.Services.AddMauiBlazorWebView();

		builder.Services.AddSingleton<Profile>();
#if ANDROID
		builder.Services.AddSingleton<IPurchases, PlayPurchases>();   // Google Play Billing
#else
		builder.Services.AddSingleton<IPurchases, StorePurchasesNotSetUp>();
#endif
		builder.Services.AddSingleton<Unlock>();
		builder.Services.AddSingleton<SoloGame>();
		builder.Services.AddSingleton<RelayAddress>();
		builder.Services.AddSingleton<PrivateRoom>();
		builder.Services.AddSingleton<Invites>();

#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
