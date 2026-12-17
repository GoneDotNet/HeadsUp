namespace GoneDotNet.HeadsUp.Services;


public static class GameAnswers
{
    /// <summary>
    /// Deals a shuffled hand of answers for a game - from the category's stored answers, generating
    /// (and saving) them with AI only when the category has none yet
    /// </summary>
    public static async Task<ProvidedAnswer[]> Deal(
        ICategoryRespository repository,
        IAnswerProvider answerProvider,
        string category,
        CancellationToken cancellationToken
    )
    {
        var cat = await repository.GetByName(category);
        IReadOnlyList<ProvidedAnswer> pool;

        if (cat != null && cat.Answers.Count > 0)
        {
            pool = cat.Answers;
        }
        else
        {
            var generated = await answerProvider.GenerateAnswers(
                category,
                Constants.MaxAnswersPerCategory,
                cancellationToken
            );
            await repository.SaveAnswers(category, generated.ToList());
            pool = generated;
        }

        var answers = pool
            .Where(x => !String.IsNullOrWhiteSpace(x.DisplayValue))
            .OrderBy(_ => Random.Shared.Next())
            .Take(Constants.MaxAnswersPerGame)
            .ToArray();

        if (answers.Length == 0)
            throw new InvalidOperationException($"No answers available for category '{category}'");

        return answers;
    }
}
