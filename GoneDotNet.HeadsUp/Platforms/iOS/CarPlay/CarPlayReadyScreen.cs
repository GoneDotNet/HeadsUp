using CarPlay;
using Foundation;
using GoneDotNet.HeadsUp.Services;

namespace GoneDotNet.HeadsUp;

public class CarPlayReadyScreen
{
    readonly CPInterfaceController controller;
    readonly IBeepService beeper;
    readonly IGameService gameService;
    readonly IAnswerProvider answerProvider;
    readonly ICategoryRespository categoryRepository;
    readonly string category;
    readonly CarPlaySceneDelegate navigator;

    public CPInformationTemplate Template { get; }

    public CarPlayReadyScreen(
        CPInterfaceController controller,
        IBeepService beeper,
        IGameService gameService,
        IAnswerProvider answerProvider,
        ICategoryRespository categoryRepository,
        string category,
        CarPlaySceneDelegate navigator)
    {
        this.controller = controller;
        this.beeper = beeper;
        this.gameService = gameService;
        this.answerProvider = answerProvider;
        this.categoryRepository = categoryRepository;
        this.category = category;
        this.navigator = navigator;

        var items = new[]
        {
            new CPInformationItem("Category", category),
            new CPInformationItem("Status", "Generating answers...")
        };

        Template = new CPInformationTemplate(
            "🎮 GET READY!",
            CPInformationTemplateLayout.Leading,
            items,
            Array.Empty<CPTextButton>()
        );

        _ = StartCountdown();
    }

    async Task StartCountdown()
    {
        try
        {
            var questions = await GameAnswers.Deal(categoryRepository, answerProvider, category, CancellationToken.None);

            for (int count = 5; count > 0; count--)
            {
                Template.Items = new[]
                {
                    new CPInformationItem("Category", category),
                    new CPInformationItem("Starting in", count.ToString())
                };

                beeper.Countdown();
                await Task.Delay(1000);
            }

            gameService.StartGame(category, questions);
            navigator.GoBack(); // pop ready screen
            navigator.NavigateToGamePlay();
        }
        catch (Exception)
        {
            navigator.ShowAlert("Error", "An error occurred while starting the game. Make sure you are connected to the internet.", () =>
            {
                navigator.GoBack();
            });
        }
    }
}
