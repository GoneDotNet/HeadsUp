namespace GoneDotNet.HeadsUp;


[ShellMap<ScoreListPage>]
public partial class ScoreListViewModel(
    INavigator navigator,
    IGameService gameService,
    IDialogs dialogs,
    IFileSystem fileSystem,
    ILogger<ScoreListViewModel> logger
) : ObservableObject, IPageLifecycleAware
{
    [ObservableProperty] List<GameResultViewModel> games = [];
    [ObservableProperty] bool hasVideos;
    [ObservableProperty] string videoSize = String.Empty;

    [RelayCommand] Task Back() => navigator.GoBack();


    // each game's recording is <game id>.mp4 in app data - nothing else the app writes there is an mp4
    FileInfo[] GetVideos()
    {
        var dir = new DirectoryInfo(fileSystem.AppDataDirectory);
        return dir.Exists ? dir.GetFiles("*.mp4") : [];
    }


    void RefreshVideos()
    {
        var videos = GetVideos();
        this.HasVideos = videos.Length > 0;
        this.VideoSize = FormatSize(videos.Sum(x => x.Length));
    }


    [RelayCommand]
    async Task ClearVideos()
    {
        var videos = GetVideos();
        if (videos.Length == 0)
            return;

        var size = FormatSize(videos.Sum(x => x.Length));
        var count = videos.Length == 1 ? "1 game video" : $"{videos.Length} game videos";
        var confirm = await dialogs.Confirm(
            "Clear Videos",
            $"Delete {count} ({size})? Your scores are kept, but the videos cannot be recovered."
        );
        if (!confirm)
            return;

        var failed = 0;
        foreach (var video in videos)
        {
            try
            {
                video.Delete();
            }
            catch (Exception ex)
            {
                failed++;
                logger.LogWarning(ex, "Failed to delete video {Video}", video.Name);
            }
        }

        this.RefreshVideos();

        if (failed > 0)
            await dialogs.Alert("Clear Videos", $"{failed} video(s) could not be deleted.");
    }


    static string FormatSize(long bytes) => bytes switch
    {
        >= 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024 * 1024):0.#} GB",
        >= 1024L * 1024 => $"{bytes / (1024.0 * 1024):0} MB",
        _ => $"{Math.Max(1, bytes / 1024)} KB"
    };
    
    
    public async void OnAppearing()
    {
        this.RefreshVideos();

        List<GameResult> gameResults;
        try
        {
            gameResults = await gameService.GetGameResults();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to load game results");
            gameResults = [];
        }

        this.Games = gameResults
            .Select(x => new GameResultViewModel(
                navigator,
                x.GameId,
                x.Category,
                x.CreatedAt,
                x.Answers.Count(y => y.AnswerType == AnswerType.Success)
            ))
            .ToList();
    }

    public void OnDisappearing()
    {
    }
}

public partial class GameResultViewModel(
    INavigator navigator,
    Guid gameId,
    string category,
    DateTimeOffset createdAt,
    int correctAnswers
) : ObservableObject
{
    public string Category => category;
    public DateTimeOffset CreatedAt => createdAt;
    public string When => createdAt.ToLocalTime().ToString("ddd d MMM · h:mm tt");
    public int CorrectAnswers => correctAnswers;
    
    [RelayCommand]
    Task NavToScore() => navigator.NavigateToScore(gameId, false);
}