namespace GoneDotNet.HeadsUp;


[ShellMap<CategoryCreatePage>]
public partial class CategoryCreateViewModel(
    INavigator navigator,
    IDialogs dialogs,
    ICategoryRespository repo,
    IAnswerProvider answerProvider,
    IConnectivity connectivity
) : ObservableObject
{
    [ObservableProperty] 
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    [NotifyPropertyChangedFor(nameof(CanCreate))]
    string name = String.Empty;
    
    [ObservableProperty] string description = String.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyPropertyChangedFor(nameof(CanCreate))]
    bool isBusy;

    public bool IsNotBusy => !this.IsBusy;

    [ObservableProperty] string busyMessage = String.Empty;


    [RelayCommand] Task Back() => navigator.GoBack();

    [RelayCommand(CanExecute = nameof(CanAdd))]
    async Task Add()
    {
        if (connectivity.NetworkAccess != NetworkAccess.Internet)
        {
            await dialogs.Alert("No Connection", "An internet connection is required to generate answers for the category.");
            return;
        }

        this.IsBusy = true;
        this.BusyMessage = "Generating answers with AI...";
        try
        {
            // "Movies " and "Movies" would otherwise be two categories that look the same
            var name = this.Name.Trim();
            var answers = await answerProvider.GenerateAnswers(
                name,
                Constants.MaxAnswersPerCategory,
                CancellationToken.None
            );

            this.BusyMessage = "Saving category...";
            var created = await repo.Create(name, this.Description?.Trim() ?? String.Empty, answers.ToList());
            if (!created)
            {
                await dialogs.Alert("Error", "Could not create category, it may already exist.");
            }
            else
            {
                await dialogs.Alert(
                    "Created", 
                    $"Category '{name}' created with {answers.Length} answers!"
                );
                await navigator.GoBack();
            }
        }
        catch (Exception)
        {
            await dialogs.Alert("Error", "Failed to generate answers. Please check your internet connection and try again.");
        }
        finally
        {
            this.IsBusy = false;
            this.BusyMessage = string.Empty;
        }
    }

    public bool CanCreate => this.CanAdd();

    bool CanAdd() => !String.IsNullOrWhiteSpace(this.Name) && !this.IsBusy;
}