namespace GoneDotNet.HeadsUp;


[ShellMap<ReadyPage>]
public partial class ReadyViewModel(
    INavigator navigator, 
    IDialogs dialogs,
    IGameService gameService,
    IAnswerProvider answerProvider,
    ICategoryRespository categoryRepository,
    IBeepService beeper,
    IScreenInfo screen,
    ILogger<ReadyViewModel> logger
) : ObservableObject, IPageLifecycleAware
{
    [ObservableProperty] string category = String.Empty;
    [ObservableProperty] int countdown = 5;
    CancellationTokenSource? cts;
    bool startedGame;


    public async void OnAppearing()
    {
        this.cts?.Cancel();
        var source = this.cts = new CancellationTokenSource();
        var ct = source.Token;
        this.startedGame = false;

        // the game is played in landscape on the forehead - turn now so the players get set up
        await screen.SetOrientation(DeviceOrientation.Landscape);

        try
        {
            var answers = await GameAnswers.Deal(categoryRepository, answerProvider, this.Category, ct);

            this.Countdown = 5;
            var count = 5;
            while (count != 0)
            {
                await Task.Delay(1000, ct);
                count--;
                this.Countdown = count;
                beeper.Countdown();
            }

            // started only once the countdown is through - backing out of it leaves no game behind
            gameService.StartGame(this.Category, answers);
            this.startedGame = true;
            await navigator.NavigateTo<GameViewModel>();
        }
        catch (OperationCanceledException)
        {
            // the user left the page - do not carry on into a game they backed out of
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error starting game");
            await screen.ResetOrientation();
            await dialogs.Alert("Error", "An error occurred while starting the game.  Make sure you are connected to the internet");
            await navigator.GoBack();
        }
    }

    public void OnDisappearing()
    {
        this.cts?.Cancel();
        this.cts = null;

        // the game page takes the landscape lock over - anywhere else gets the rotation back
        if (!this.startedGame)
            _ = screen.ResetOrientation();
    }
}
