namespace GoneDotNet.HeadsUp.Services;


public class GameEngine
{
    public const int GameLengthSeconds = 60;

    readonly IBeepService beeper;
    readonly IGameService gameService;
    readonly System.Timers.Timer gameTimer = new(1000);
    readonly Lock sync = new();
    CancellationTokenSource? gameTokenSource;
    TaskCompletionSource<AnswerType>? answerTcs;
    int finishing;

    public GameEngine(IBeepService beeper, IGameService gameService)
    {
        this.beeper = beeper;
        this.gameService = gameService;
        this.gameTimer.Elapsed += this.OnGameTimerElapsed;
    }

    public int Countdown { get; private set; } = GameLengthSeconds;
    public string AnswerText { get; private set; } = "";
    public ScreenState State { get; private set; }
    public bool IsRunning { get; private set; }
    public Guid GameId => gameService.Id;

    public event EventHandler<GameEngineStateEventArgs>? StateChanged;
    public event EventHandler? GameOver;

    public void Start()
    {
        lock (this.sync)
        {
            if (this.IsRunning)
                return;

            this.IsRunning = true;
            this.finishing = 0;
        }

        this.Countdown = GameLengthSeconds;
        this.gameTokenSource = new CancellationTokenSource();

        // the theme song cannot be ducked (Shiny.Audio has no per-player volume), and music playing
        // into an open mic wrecks speech recognition - the main page starts it again
        this.beeper.StopThemeSong();
        _ = this.DoAnswer(this.gameTokenSource.Token);

        this.gameTimer.Start();
    }

    public async Task Stop()
    {
        lock (this.sync)
        {
            if (!this.IsRunning)
                return;

            this.IsRunning = false;
        }

        this.gameTimer.Stop();
        this.gameTokenSource?.Cancel();
        await this.gameService.EndGame();
    }

    /// <summary>
    /// Manually submit an answer (for CarPlay button presses or other non-detector input)
    /// </summary>
    public void SubmitAnswer(AnswerType answerType)
    {
        if (this.IsRunning)
            this.answerTcs?.TrySetResult(answerType);
    }

    async void OnGameTimerElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        // a tick already queued when the game was stopped must not count down (or end) a dead game
        if (!this.IsRunning)
            return;

        this.Countdown--;

        if (this.Countdown <= 0)
        {
            await this.Finish();
            return;
        }

        if (this.Countdown <= 10)
            this.beeper.Countdown();

        this.RaiseStateChanged();
    }

    async Task Finish()
    {
        // the timer and running out of answers can both get here
        if (Interlocked.Exchange(ref this.finishing, 1) == 1)
            return;

        try
        {
            await this.Stop();
            this.SetState(ScreenState.GameOver);
            this.RaiseStateChanged();
            await Task.Delay(2000);
            this.GameOver?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to finish game: {ex}");
        }
    }

    async Task DoAnswer(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            // continuations run off the detector's thread - the speech recognizer and accelerometer
            // raise their events on platform threads that must not be held up by the game loop
            var tcs = new TaskCompletionSource<AnswerType>(TaskCreationOptions.RunContinuationsAsynchronously);
            this.answerTcs = tcs;
            this.SetState(ScreenState.InAnswer);
            this.AnswerText = this.gameService.CurrentAnswer.DisplayValue;
            this.RaiseStateChanged();

            try
            {
                await using var registration = cancellationToken.Register(() => tcs.TrySetCanceled());
                var answerType = await tcs.Task;
                var hasMore = this.gameService.MarkAnswer(answerType);

                var state = answerType == AnswerType.Pass ? ScreenState.Pass : ScreenState.Success;
                this.SetState(state);
                this.RaiseStateChanged();
                await Task.Delay(2000, cancellationToken);

                if (!hasMore)
                {
                    // every answer has been played - end early rather than indexing past the deck
                    _ = this.Finish();
                    break;
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    void RaiseStateChanged()
        => this.StateChanged?.Invoke(this, new GameEngineStateEventArgs(this.State, this.AnswerText, this.Countdown));

    void SetState(ScreenState state)
    {
        this.State = state;
        switch (state)
        {
            case ScreenState.Success:
                this.beeper.Success();
                break;
            case ScreenState.Pass:
                this.beeper.Pass();
                break;
        }
    }
}

public record GameEngineStateEventArgs(ScreenState State, string AnswerText, int Countdown);

public enum ScreenState
{
    Success,
    Pass,
    InAnswer,
    GameOver
}
