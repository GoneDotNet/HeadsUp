namespace GoneDotNet.HeadsUp.Services;


public interface IGameService
{
    bool IsGameInProgress { get; }
    Guid Id { get; }
    ProvidedAnswer CurrentAnswer { get; }
    string CurrentCategory { get; }
    int AnswerNumber { get; }

    event EventHandler? CurrentAnswerChanged;

    void StartGame(string category, ProvidedAnswer[] answers);
    Task EndGame();

    /// <summary>
    /// Records the current answer and moves to the next one
    /// </summary>
    /// <returns>false when the deck is used up and there is no next answer</returns>
    bool MarkAnswer(AnswerType answerType);

    Task<GameResult> GetGameResult(Guid gameId);
    Task<List<GameResult>> GetGameResults();
    Task<List<string>> GetRecentAnswersByCategory(string categoryName);
}

public record GameResult(
    Guid GameId,
    string Category,
    DateTimeOffset CreatedAt,
    List<(string Answer, AnswerType? AnswerType)> Answers
);