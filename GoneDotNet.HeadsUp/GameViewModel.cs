namespace GoneDotNet.HeadsUp;


[ShellMap<GamePage>]
public partial class GameViewModel(
    ILogger<GameViewModel> logger,
    INavigator navigator,
    IBeepService beeper,
    IGameService gameService,
    IVideoRecorder videoRecorder,
    IFileSystem fileSystem,
    IScreenInfo screen,
    IEnumerable<IAnswerDetector> answerDetectors
) : ObservableObject, IPageLifecycleAware
{
    readonly GameEngine engine = new(beeper, gameService);
    
    // the big text - the answer while it is being guessed, the result while the phone is flipped
    [ObservableProperty] string displayText = "";
    [ObservableProperty] int countdown = GameEngine.GameLengthSeconds;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateBrush))]
    Color stateColor = Colors.Blue;

    // a complete brush per state - a gradient with a bound stop can be drawn without its colour and crash MAUI
    public Brush StateBrush => new LinearGradientBrush(
        [new GradientStop(this.StateColor, 0f), new GradientStop(Color.FromArgb("#8E44AD"), 1f)],
        new Point(0, 0),
        new Point(1, 1)
    );
    
    bool active;


    public async void OnAppearing()
    {
        if (this.active)
            return;

        this.active = true;

        // already turned by the ready page - held again in case the page was entered some other way
        await screen.SetOrientation(DeviceOrientation.Landscape);

        // wire detectors before starting them so nothing heard during start up is dropped
        foreach (var detector in answerDetectors)
            detector.AnswerDetected += OnDetectorAnswerDetected;

        foreach (var detector in answerDetectors)
        {
            try
            {
                await detector.Start();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to start answer detector {Detector}", detector.GetType().Name);
            }
        }

        try
        {
            // no audio track: the recorder and the speech recognizer cannot share the microphone -
            // on Android the last one to open it wins and the recognizer is handed silence
            var path = Path.Combine(fileSystem.AppDataDirectory, gameService.Id + ".mp4");
            await videoRecorder.StartRecording(path, true, false);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to start video recording");
        }

        engine.StateChanged += OnEngineStateChanged;
        engine.GameOver += OnEngineGameOver;
        engine.Start();
    }

    public async void OnDisappearing()
    {
        await this.StopGame();
    }

    async Task StopGame()
    {
        // not gated on IGameService.IsGameInProgress - the engine ends the game itself when time runs
        // out, and the mic, camera and handlers still have to be released after that
        if (!this.active)
            return;

        this.active = false;
        await screen.ResetOrientation();
        
        engine.StateChanged -= OnEngineStateChanged;
        engine.GameOver -= OnEngineGameOver;

        try
        {
            await engine.Stop();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to save game");
        }

        foreach (var detector in answerDetectors)
        {
            detector.AnswerDetected -= OnDetectorAnswerDetected;
            try
            {
                await detector.Stop();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to stop answer detector {Detector}", detector.GetType().Name);
            }
        }

        try
        {
            await videoRecorder.StopRecording();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to stop video recording");
        }
    }

    void OnDetectorAnswerDetected(object? sender, AnswerType answerType)
        => engine.SubmitAnswer(answerType);

    // the engine raises from its timer thread - bound properties have to change on the UI thread
    void OnEngineStateChanged(object? sender, GameEngineStateEventArgs e) => MainThread.BeginInvokeOnMainThread(() =>
    {
        this.Countdown = e.Countdown;
        SetState(e.State, e.AnswerText);
    });

    async void OnEngineGameOver(object? sender, EventArgs e)
    {
        try
        {
            // release the mic and camera before the score page tries to play back the recording
            await this.StopGame();
            await MainThread.InvokeOnMainThreadAsync(() => navigator.NavigateToScore(gameService.Id, true));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to show the score");
        }
    }

    void SetState(ScreenState state, string answer)
    {
        switch (state)
        {
            case ScreenState.InAnswer:
                StateColor = Color.FromArgb("#3498DB");
                DisplayText = answer;
                break;
            
            case ScreenState.Success:
                StateColor = Color.FromArgb("#27AE60");
                DisplayText = "CORRECT!";
                break;
            
            case ScreenState.Pass:
                StateColor = Color.FromArgb("#FF6B35");
                DisplayText = "PASS";
                break;
            
            case ScreenState.GameOver:
                StateColor = Color.FromArgb("#8E44AD");
                DisplayText = "TIME'S UP!";
                break;
        }
    }
}
