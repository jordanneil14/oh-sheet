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
		builder.Services.AddSingleton<IPurchases, StorePurchasesNotSetUp>();
		builder.Services.AddSingleton<Unlock>();
		builder.Services.AddSingleton<SoloGame>();
		builder.Services.AddSingleton<RelayAddress>();
		builder.Services.AddSingleton<PrivateRoom>();

#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
