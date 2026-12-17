using Shiny.Maui.Controls.Media;

namespace GoneDotNet.HeadsUp;

[ShellMap<ScorePage>]
public partial class ScoreViewModel(
    INavigator navigator,
    IGameService gameService,
    IFileSystem fileSystem,
    IDialogs dialogs,
    ILogger<ScoreViewModel> logger
) : ObservableObject, IPageLifecycleAware
{
    // the 3.x player takes a MediaSource - a bound path string is not converted the way a XAML literal is
    [ObservableProperty] MediaSource? videoSource;
    [ObservableProperty] string? category;
    [ObservableProperty] DateTimeOffset createdAt;
    [ObservableProperty] int score;
    [ObservableProperty] int passed;
    [ObservableProperty] int missed;
    [ObservableProperty] bool hasVideo;
    [ObservableProperty] List<AnswerResult> answers = [];
    
    [ObservableProperty] bool controlsVisible = true;

    [ShellProperty] public Guid GameId { get; set; }

    [ShellProperty]
    [ObservableProperty]
    public partial bool IsFromGame { get; set; }

    [RelayCommand]
    void ToggleControls() => ControlsVisible = !ControlsVisible;

    [RelayCommand] Task Back() => this.IsFromGame
        ? navigator.PopToRoot()
        : navigator.GoBack();
    
    public async void OnAppearing()
    {
        GameResult game;
        try
        {
            game = await gameService.GetGameResult(this.GameId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to load game {GameId}", this.GameId);
            await dialogs.Alert("Error", "This game could not be loaded.");
            await navigator.GoBack();
            return;
        }

        this.Category = game.Category;
        this.CreatedAt = game.CreatedAt;
        this.Score = game.Answers.Count(y => y.AnswerType == AnswerType.Success);
        this.Passed = game.Answers.Count(y => y.AnswerType == AnswerType.Pass);
        this.Missed = game.Answers.Count(y => y.AnswerType == null);

        // there is no video when the camera was refused or recording failed - pointing the player at a
        // missing file only gets an error from it
        var video = Path.Combine(fileSystem.AppDataDirectory, game.GameId + ".mp4");
        this.HasVideo = File.Exists(video);
        this.VideoSource = this.HasVideo ? MediaSource.FromFile(video) : null;
        
        this.Answers = game.Answers
            .Select(x => new AnswerResult(
                x.Answer, 
                x.AnswerType switch
                {
                    AnswerType.Success => AnswerResultType.Success,
                    AnswerType.Pass => AnswerResultType.Pass,
                    _ => AnswerResultType.Unanswered
                }
            ))
            .ToList();
    }

    
    public void OnDisappearing()
    {
    }
}

public record AnswerResult(string Text, AnswerResultType ResultType);

public enum AnswerResultType
{
    Success,
    Pass,
    Unanswered
}