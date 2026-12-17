namespace GoneDotNet.HeadsUp.Services;

public interface IAnswerDetector
{
    event EventHandler<AnswerType> AnswerDetected;

    /// <summary>
    /// Only makes sense with the phone in hand (on the forehead) - left out of CarPlay / Android Auto games
    /// </summary>
    bool IsHandheldOnly { get; }

    Task Start();
    Task Stop();
}
