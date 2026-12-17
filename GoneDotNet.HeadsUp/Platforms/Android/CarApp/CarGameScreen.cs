using AndroidX.Car.App;
using AndroidX.Car.App.Model;
using GoneDotNet.HeadsUp.Services;
using Action = AndroidX.Car.App.Model.Action;

namespace GoneDotNet.HeadsUp;

public class CarGameScreen : Screen
{
    readonly GameEngine engine;
    readonly IAnswerDetector[] detectors;
    bool answerBlurred;
    int stopped;

    public CarGameScreen(CarContext carContext) : base(carContext)
    {
        detectors = CarServiceResolver.AnswerDetectors.ToArray();
        engine = new GameEngine(CarServiceResolver.Beeper, CarServiceResolver.GameService);
        engine.StateChanged += OnStateChanged;
        engine.GameOver += OnGameOver;
        engine.Start();

        // leaving mid game has to save it and let go of the mic, not leave both running behind the menu
        carContext.OnBackPressedDispatcher.AddCallback(this, new QuitOnBack(this));

        _ = StartDetectorsAsync();
    }


    async Task StopGame()
    {
        if (Interlocked.Exchange(ref stopped, 1) == 1)
            return;

        engine.StateChanged -= OnStateChanged;
        engine.GameOver -= OnGameOver;

        try
        {
            await engine.Stop();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save game: {ex}");
        }

        foreach (var detector in detectors)
        {
            detector.AnswerDetected -= OnDetectorAnswerDetected;
            try
            {
                await detector.Stop();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to stop detector: {ex}");
            }
        }
    }


    class QuitOnBack(CarGameScreen screen) : AndroidX.Activity.OnBackPressedCallback(true)
    {
        public override void HandleOnBackPressed()
        {
            _ = screen.StopGame();
            screen.ScreenManager.Pop();
        }
    }

    async Task StartDetectorsAsync()
    {
        foreach (var detector in detectors)
        {
            detector.AnswerDetected += OnDetectorAnswerDetected;
            await detector.Start();
        }
    }

    void OnDetectorAnswerDetected(object? sender, AnswerType answerType)
        => engine.SubmitAnswer(answerType);

    public override ITemplate OnGetTemplate()
    {
        var displayText = answerBlurred ? "???" : engine.AnswerText;
        var stateText = engine.State switch
        {
            ScreenState.Success => "✅ Success!",
            ScreenState.Pass => "⏭️ Pass",
            ScreenState.GameOver => "🏁 Game Over",
            _ => "Waiting for answer..."
        };

        var paneBuilder = new Pane.Builder();

        paneBuilder.AddRow(
            new Row.Builder()
                .SetTitle(displayText)
                .AddText($"⏰ {engine.Countdown}s remaining")
                .Build()
        );

        paneBuilder.AddRow(
            new Row.Builder()
                .SetTitle("Status")
                .AddText(stateText)
                .Build()
        );

        paneBuilder.AddAction(
            new Action.Builder()
                .SetTitle("✅ Success")
                .SetBackgroundColor(CarColor.Green)
                .SetOnClickListener(new ActionClickListener(() =>
                {
                    engine.SubmitAnswer(AnswerType.Success);
                }))
                .Build()
        );

        paneBuilder.AddAction(
            new Action.Builder()
                .SetTitle("⏭️ Pass")
                .SetBackgroundColor(CarColor.Yellow)
                .SetOnClickListener(new ActionClickListener(() =>
                {
                    engine.SubmitAnswer(AnswerType.Pass);
                }))
                .Build()
        );

        var actionStrip = new ActionStrip.Builder()
            .AddAction(
                new Action.Builder()
                    .SetTitle(answerBlurred ? "👁️ Show" : "👁️ Hide")
                    .SetOnClickListener(new ActionClickListener(() =>
                    {
                        answerBlurred = !answerBlurred;
                        Invalidate();
                    }))
                    .Build()
            )
            .Build();

        return new PaneTemplate.Builder(paneBuilder.Build())
            .SetTitle("🎮 GAME")
            .SetHeaderAction(Action.Back)
            .SetActionStrip(actionStrip)
            .Build();
    }

    void OnStateChanged(object? sender, GameEngineStateEventArgs e)
    {
        MainThread.BeginInvokeOnMainThread(() => Invalidate());
    }

    async void OnGameOver(object? sender, EventArgs e)
    {
        await StopGame();

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            ScreenManager.Pop();
            ScreenManager.Push(new CarScoreScreen(CarContext, CarServiceResolver.GameService.Id, true));
        });
    }
}
