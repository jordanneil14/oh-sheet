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

#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
