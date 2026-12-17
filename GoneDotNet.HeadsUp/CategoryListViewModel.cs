namespace GoneDotNet.HeadsUp;


[ShellMap<CategoryListPage>]
public partial class CategoryListViewModel(
    INavigator navigator,
    IDialogs dialogs,
    ICategoryRespository repository
) : ObservableObject, IPageLifecycleAware
{
    [ObservableProperty] bool isBusy;
    [ObservableProperty] List<CategoryItemViewModel> categories = [];
    [RelayCommand] Task Create() => navigator.NavigateToCategoryCreate();
    [RelayCommand] Task Back() => navigator.GoBack();
    [RelayCommand]
    async Task Load()
    {
        this.IsBusy = true;
        try
        {
            var items = await repository.GetAll();
            this.Categories = items
                .Select(x => new CategoryItemViewModel(
                    dialogs,
                    x,
                    async () =>
                    {
                        await repository.Remove(x.Id);
                        await this.Load();
                    }
                ))
                .ToList();
        }
        finally
        {
            this.IsBusy = false;
        }
    }

    public void OnAppearing()
    {
        this.LoadCommand.Execute(null!);
    }

    public void OnDisappearing()
    {
    }
}

public partial class CategoryItemViewModel(
    IDialogs dialogs,
    GameCategory category,
    Func<Task> callback
) : ObservableObject
{
    public string Name => category.Name;
    public string Description => category.Description;

    [RelayCommand]
    async Task Delete()
    {
        var confirm = await dialogs.Confirm(
            "Delete Category", 
            $"Are you sure you want to delete the category '{Name}'?"
        );
        if (confirm)
        {
            await callback.Invoke();
            await dialogs.Alert("Done", $"Category '{Name}' deleted.");
        }
    }
}