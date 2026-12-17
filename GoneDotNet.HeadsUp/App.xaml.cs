namespace GoneDotNet.HeadsUp;

public partial class App : Application
{
    bool resumeThemeSong;

    public App() => this.InitializeComponent();

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new AppShell());
        window.Stopped += this.OnWindowStopped;
        window.Resumed += this.OnWindowResumed;
        return window;
    }


    static IBeepService Beeper => IPlatformApplication.Current!.Services.GetRequiredService<IBeepService>();


    // the theme song must not carry on once the app is put away - iOS would otherwise keep it going
    // under the audio background mode (which stays for CarPlay and in-car speech recognition)
    void OnWindowStopped(object? sender, EventArgs e)
    {
        if (CarConnection.IsConnected)
            return;

        var beeper = Beeper;
        this.resumeThemeSong = beeper.IsThemeSongPlaying;
        beeper.StopThemeSong();
    }


    // picks the song back up only if it was playing when the app left - not into a game or a score
    void OnWindowResumed(object? sender, EventArgs e)
    {
        if (!this.resumeThemeSong)
            return;

        this.resumeThemeSong = false;
        if (Preferences.Default.Get("ThemeSongEnabled", true))
            Beeper.PlayThemeSong();
    }
}
