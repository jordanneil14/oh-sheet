using Android.App;
using Android.Runtime;

namespace OhSheet.App;

#if DEBUG
// Debug builds talk to a relay on the developer's PC over plain http (there's no hosted relay yet).
[Application(UsesCleartextTraffic = true)]
#else
[Application]
#endif
public class MainApplication : MauiApplication
{
	public MainApplication(IntPtr handle, JniHandleOwnership ownership)
		: base(handle, ownership)
	{
	}

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
