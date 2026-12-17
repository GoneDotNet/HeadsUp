namespace GoneDotNet.HeadsUp;

[ShellMap<MainPage>(registerRoute: false)]
public partial class MainViewModel(
    INavigator navigator,
    IDialogs dialogs,
    ICategoryRespository repository,
    IVersionTracking versionTracking,
    IBeepService beeper,
    ILogger<MainViewModel> logger
) : ObservableObject, IPageLifecycleAware
{
    [RelayCommand] Task NavToScoreList() => navigator.NavigateToScoreList();
    [RelayCommand] Task NavToManageCategories() => navigator.NavigateToCategoryList();
    [ObservableProperty] GameCategoryViewModel[] categories = [];
    [ObservableProperty] string themeSongIcon = GetThemeSongIcon();
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotSeeding))]
    bool isSeeding;

    public bool IsNotSeeding => !this.IsSeeding;
    static bool seedOffered;

    [RelayCommand]
    void ToggleThemeSong()
    {
        var enabled = Preferences.Default.Get("ThemeSongEnabled", true);
        enabled = !enabled;
        Preferences.Default.Set("ThemeSongEnabled", enabled);
        this.ThemeSongIcon = GetThemeSongIcon();

        if (enabled)
        {
            beeper.PlayThemeSong();
            beeper.SetThemeVolume(1.0f);
        }
        else
        {
            beeper.StopThemeSong();
        }
    }

    static string GetThemeSongIcon() =>
        Preferences.Default.Get("ThemeSongEnabled", true) ? "🔊" : "🔇";

    public async void OnAppearing()
    {
        this.ThemeSongIcon = GetThemeSongIcon();
        if (Preferences.Default.Get("ThemeSongEnabled", true))
        {
            beeper.PlayThemeSong();
            beeper.SetThemeVolume(1.0f);
        }

        // IsFirstLaunchEver stays true for the whole first session - only offer once
        if (versionTracking.IsFirstLaunchEver && !seedOffered)
        {
            seedOffered = true;
            var seed = await dialogs.Confirm(
                "Welcome!",
                "Would you like to create some default categories to get started?"
            );
            if (seed)
                await SeedDefaultCategories();
        }

        await LoadCategories();
    }

    [RelayCommand]
    async Task SeedDefaults()
    {
        await SeedDefaultCategories();
        await LoadCategories();
    }

    async Task SeedDefaultCategories()
    {
        this.IsSeeding = true;
        try
        {
            await repository.SeedDefaults();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to seed default categories");
        }
        finally
        {
            this.IsSeeding = false;
        }
    }

    async Task LoadCategories()
    {
        var cats = await repository.GetAll();
        this.Categories = cats
            .Select((x, i) => new GameCategoryViewModel(
                navigator, 
                dialogs, 
                x.Name, 
                x.Description,
                x.Answers.Count,
                i
            ))
            .ToArray();
    }

    public void OnDisappearing()
    {
    }
}

public partial class GameCategoryViewModel(
    INavigator navigator,
    IDialogs dialogs,
    string name, 
    string description,
    int answerCount,
    int index
) : ObservableObject
{
    // tile gradients - pairs from the game palette (Colors.xaml), cycled down the grid
    static readonly (string Start, string End)[] Palette =
    [
        ("#FF6B35", "#FF1B8D"), // orange -> pink
        ("#3498DB", "#8E44AD"), // blue -> purple
        ("#16A085", "#3498DB"), // teal -> blue
        ("#FF1B8D", "#8E44AD"), // pink -> purple
        ("#F1C40F", "#FF6B35"), // yellow -> orange
        ("#27AE60", "#16A085"), // green -> teal
        ("#E74C3C", "#FF1B8D"), // red -> pink
        ("#5DADE2", "#BB8FCE")  // light blue -> light purple
    ];

    // first keyword found in the name decides the tile's emoji
    static readonly (string Keyword, string Emoji)[] Emojis =
    [
        ("disney", "👑"), ("princess", "👑"), ("movie", "🎬"), ("film", "🎬"), ("music", "🎵"),
        ("song", "🎵"), ("band", "🎸"), ("rock", "🎸"), ("artist", "🎤"), ("singer", "🎤"),
        ("baseball", "⚾"), ("hockey", "🏒"), ("football", "🏈"), ("soccer", "⚽"), ("basketball", "🏀"),
        ("sport", "🏆"), ("team", "🏆"), ("cartoon", "🐭"), ("comic", "🦸"), ("hero", "🦸"),
        ("tv", "📺"), ("show", "📺"), ("actor", "⭐"), ("actress", "⭐"), ("celebrit", "⭐"),
        ("animal", "🐾"), ("food", "🍕"), ("country", "🌍"), ("place", "🌍"), ("game", "🎮"),
        ("book", "📚"), ("car", "🚗")
    ];

    public string Name => name;
    public string Description => description;
    public string CardCount => answerCount == 1 ? "1 card" : $"{answerCount} cards";
    public bool HasCards => answerCount > 0;
    public Color StartColor { get; } = Color.FromArgb(Palette[index % Palette.Length].Start);
    public Color EndColor { get; } = Color.FromArgb(Palette[index % Palette.Length].End);

    // built here, complete, rather than from bound GradientStops: a tile redrawn while its stops are mid-rebind
    // (coming back to this page reloads the list) hands MAUI a gradient without colours, and it crashes drawing it
    public Brush TileBrush => new LinearGradientBrush(
        [new GradientStop(this.StartColor, 0f), new GradientStop(this.EndColor, 1f)],
        new Point(0, 0),
        new Point(1, 1)
    );
    public string Emoji { get; } = Emojis
        .Where(x => name.Contains(x.Keyword, StringComparison.OrdinalIgnoreCase))
        .Select(x => x.Emoji)
        .FirstOrDefault("🎯");

    [RelayCommand]
    async Task NavToGame()
    {
        var confirm = await dialogs.Confirm(
            "Start Game", 
            $"Start a new game in the {Name} category?"
        );
        if (confirm)
            await navigator.NavigateTo<ReadyViewModel>(x => x.Category = Name);
    }
}
