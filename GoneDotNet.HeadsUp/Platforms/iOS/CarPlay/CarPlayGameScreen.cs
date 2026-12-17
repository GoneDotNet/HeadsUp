using CarPlay;
using Foundation;
using GoneDotNet.HeadsUp.Services;

namespace GoneDotNet.HeadsUp;

public class CarPlayGameScreen
{
    readonly CPInterfaceController controller;
    readonly IBeepService beeper;
    readonly IGameService gameService;
    readonly CarPlaySceneDelegate navigator;
    readonly IAnswerDetector[] detectors;
    readonly GameEngine engine;
    bool answerBlurred;
    int stopped;

    public CPInformationTemplate Template { get; private set; }

    public CarPlayGameScreen(
        CPInterfaceController controller,
        IBeepService beeper,
        IGameService gameService,
        CarPlaySceneDelegate navigator,
        IEnumerable<IAnswerDetector> detectors)
    {
        this.controller = controller;
        this.beeper = beeper;
        this.gameService = gameService;
        this.navigator = navigator;
        this.detectors = detectors.ToArray();

        engine = new GameEngine(beeper, gameService);
        engine.StateChanged += OnStateChanged;
        engine.GameOver += OnGameOver;

        Template = BuildTemplate();
        engine.Start();

        _ = StartDetectorsAsync();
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

    CPInformationTemplate BuildTemplate()
    {
        var displayText = answerBlurred ? "???" : engine.AnswerText;

        var items = new[]
        {
            new CPInformationItem("Answer", displayText),
            new CPInformationItem("Time", $"{engine.Countdown}s"),
            new CPInformationItem("Status", GetStateText(engine.State))
        };

        var successButton = new CPTextButton("✅ Success", CPTextButtonStyle.Confirm, _ =>
        {
            engine.SubmitAnswer(AnswerType.Success);
        });

        var passButton = new CPTextButton("⏭️ Pass", CPTextButtonStyle.Normal, _ =>
        {
            engine.SubmitAnswer(AnswerType.Pass);
        });

        var blurButton = new CPTextButton(answerBlurred ? "👁️ Show" : "👁️ Hide", CPTextButtonStyle.Normal, _ =>
        {
            answerBlurred = !answerBlurred;
            UpdateTemplate();
        });

        return new CPInformationTemplate(
            "🎮 GAME",
            CPInformationTemplateLayout.Leading,
            items,
            new[] { successButton, passButton, blurButton }
        );
    }

    void UpdateTemplate()
    {
        var displayText = answerBlurred ? "???" : engine.AnswerText;

        Template.Items = new[]
        {
            new CPInformationItem("Answer", displayText),
            new CPInformationItem("Time", $"{engine.Countdown}s"),
            new CPInformationItem("Status", GetStateText(engine.State))
        };

        Template.Actions = new[]
        {
            new CPTextButton("✅ Success", CPTextButtonStyle.Confirm, _ => engine.SubmitAnswer(AnswerType.Success)),
            new CPTextButton("⏭️ Pass", CPTextButtonStyle.Normal, _ => engine.SubmitAnswer(AnswerType.Pass)),
            new CPTextButton(answerBlurred ? "👁️ Show" : "👁️ Hide", CPTextButtonStyle.Normal, _ =>
            {
                answerBlurred = !answerBlurred;
                UpdateTemplate();
            })
        };
    }

    static string GetStateText(ScreenState state) => state switch
    {
        ScreenState.Success => "Success!",
        ScreenState.Pass => "Pass",
        ScreenState.GameOver => "Game Over",
        _ => "Waiting..."
    };

    void OnStateChanged(object? sender, GameEngineStateEventArgs e)
    {
        MainThread.BeginInvokeOnMainThread(() => UpdateTemplate());
    }

    /// <summary>
    /// Saves the game and lets go of the mic - from game over, the back button or CarPlay disconnecting
    /// </summary>
    public async Task StopGame()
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

    async void OnGameOver(object? sender, EventArgs e)
    {
        await StopGame();

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            navigator.GoBack(); // pop game screen
            navigator.NavigateToScore(gameService.Id, true);
        });
    }
}
