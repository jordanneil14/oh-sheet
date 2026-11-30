namespace OhSheet.App;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new MainPage()) { Title = "Oh Sheet!" };
#if WINDOWS
		// On the PC, open a phone-shaped window so the portrait table looks as it will on a phone.
		window.Width = 420;
		window.Height = 860;
#endif
		return window;
	}
}
