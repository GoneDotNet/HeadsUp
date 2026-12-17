using Shiny.Speech;

namespace GoneDotNet.HeadsUp.Services.Impl;


[Singleton]
public class SpeechToTextAnswerDetector(
    ISpeechToTextService stt,
    IGameService gameService,
    IConnectivity connectivity,
    ILogger<SpeechToTextAnswerDetector> logger
) : IAnswerDetector
{
    // spoken controls - live for every question, on top of the current answer itself
    // "next" on its own is deliberately absent - it turns up mid sentence far too often to spend a
    // question on ("the next door neighbour")
    static readonly string[][] PassPhrases = AnswerMatcher.ToPhrases(["next question", "pass", "skip"]);
    static readonly string[][] SuccessPhrases = AnswerMatcher.ToPhrases(["correct", "close enough", "got it"]);

    // the engine parks on the success/pass screen for 2s before it takes another answer
    static readonly TimeSpan FireCooldown = TimeSpan.FromSeconds(2);

    public event EventHandler<AnswerType>? AnswerDetected;
    public bool IsHandheldOnly => false;

    readonly Lock sync = new();
    string[][] answerPhrases = [];
    int wordsConsumed;
    int lastWordCount;
    DateTimeOffset resumeAt;
    bool listening;


    public async Task Start()
    {
        if (this.listening)
            return;

        if (!stt.IsSupported)
        {
            logger.LogWarning("Speech-to-text is not supported on this device");
            return;
        }

        var access = await stt.RequestAccess();
        if (access != AccessState.Available)
        {
            logger.LogWarning("Speech-to-text access denied: {State}", access);
            return;
        }

        this.OnCurrentAnswerChanged(this, EventArgs.Empty);
        gameService.CurrentAnswerChanged += this.OnCurrentAnswerChanged;
        stt.ResultReceived += this.OnResultReceived;
        stt.Error += this.OnError;

        try
        {
            // one session for the whole game - Shiny holds the mic open and re-arms recognition
            // itself, so stopping and starting per question only tears the audio engine down and
            // loses whatever was said while it came back up
            await stt.Start(new SpeechRecognitionOptions
            {
                // the server recognizers know far more names, titles and pop culture than the
                // on-device models, which is most of what this game asks for - on-device is only
                // used when there is no connection (a car out of coverage)
                PreferOnDevice = connectivity.NetworkAccess != NetworkAccess.Internet
            });
            this.listening = true;
            logger.LogDebug("Speech-to-text answer detection started");
        }
        catch (Exception ex)
        {
            this.Unsubscribe();
            logger.LogWarning(ex, "Failed to start speech-to-text");
        }
    }


    public async Task Stop()
    {
        if (!this.listening)
            return;

        this.listening = false;
        this.Unsubscribe();

        try
        {
            await stt.Stop();
            logger.LogDebug("Speech-to-text answer detection stopped");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to stop speech-to-text");
        }
    }


    void Unsubscribe()
    {
        gameService.CurrentAnswerChanged -= this.OnCurrentAnswerChanged;
        stt.ResultReceived -= this.OnResultReceived;
        stt.Error -= this.OnError;
    }


    void OnCurrentAnswerChanged(object? sender, EventArgs e)
    {
        var answer = gameService.CurrentAnswer;
        var values = new List<string>();

        if (answer != null)
        {
            values.Add(answer.DisplayValue);

            if (answer.AlternateVersions != null)
                values.AddRange(answer.AlternateVersions);
        }

        lock (this.sync)
        {
            this.answerPhrases = AnswerMatcher.ToPhrases(values);
            // anything already in the transcript was said about the previous question
            this.wordsConsumed = this.lastWordCount;
        }
    }


    void OnResultReceived(object? sender, SpeechRecognitionResult result)
    {
        var words = AnswerMatcher.ToWords(result.Text);
        AnswerType? detected = null;

        lock (this.sync)
        {
            // a recognition task builds one transcript up across partials and closes it on the final
            // result, so a shorter transcript than we have consumed means a new one has begun
            if (words.Length < this.wordsConsumed)
                this.wordsConsumed = 0;

            if (DateTimeOffset.UtcNow < this.resumeAt)
            {
                // the engine is showing the success/pass screen and will drop anything we submit -
                // swallow what is said over it rather than letting it score the next answer
                this.wordsConsumed = words.Length;
            }
            else
            {
                detected = AnswerMatcher.Detect(
                    words.AsSpan(this.wordsConsumed),
                    this.answerPhrases,
                    SuccessPhrases,
                    PassPhrases
                );

                if (detected != null)
                {
                    this.wordsConsumed = words.Length;
                    this.resumeAt = DateTimeOffset.UtcNow.Add(FireCooldown);
                }
            }

            this.lastWordCount = words.Length;

            if (result.IsFinal)
            {
                // the next result opens a fresh transcript
                this.wordsConsumed = 0;
                this.lastWordCount = 0;
            }
        }

        if (detected == null)
            return;

        logger.LogDebug("Detected {Answer} in '{Transcript}'", detected, result.Text);
        this.AnswerDetected?.Invoke(this, detected.Value);
    }


    void OnError(object? sender, SpeechRecognitionError e)
        // Shiny.Speech re-arms the recognizer itself after a transient error (with backoff) - stopping
        // and starting the session here tore the mic down on every routine "no match" timeout and lost
        // whatever was said while it came back up
        => logger.LogDebug(e.Exception, "Speech recognition error: {Message}", e.Message);
}
