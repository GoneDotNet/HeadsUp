namespace GoneDotNet.HeadsUp.Services;

public interface IVideoRecorder
{
    Task StartRecording(string outputPath, bool useFrontCamera = true, bool captureAudio = false);
    /// <summary>
    /// Stops and waits for the file to be finished, so it can be played straight away
    /// </summary>
    Task<string?> StopRecording();
    bool IsRecording { get; }
    bool IsSupported { get; }
    event EventHandler<bool>? StatusChanged;
    event EventHandler<Exception>? ErrorOccurred;
}
