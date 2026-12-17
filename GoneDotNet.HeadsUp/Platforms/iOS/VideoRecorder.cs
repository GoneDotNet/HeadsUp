using AVFoundation;
using Foundation;
using UIKit;

namespace GoneDotNet.HeadsUp.Services;


[Singleton(Type = typeof(IVideoRecorder))]
public class VideoRecorder(ILogger<VideoRecorder> logger) : BaseVideoRecorder(logger)
{
    AVCaptureSession? captureSession;
    AVCaptureMovieFileOutput? movieOutput;
    AVCaptureDevice? videoDevice;
    AVCaptureDeviceInput? videoInput;
    AVCaptureDeviceInput? audioInput;
    NSUrl? outputFileUrl;
    TaskCompletionSource? finished;


    public override bool IsSupported => UIDevice.CurrentDevice.CheckSystemVersion(10, 0); // iOS 10.0+

    protected override async Task StartRecordingPlatformAsync(string outputPath, bool useFrontCamera, bool captureAudio)
    {
        try
        {
            var cameraStatus = await AVCaptureDevice.RequestAccessForMediaTypeAsync(AVAuthorizationMediaType.Video);
            if (!cameraStatus)
                throw new UnauthorizedAccessException("Camera permission is required");

            if (captureAudio && !await AVCaptureDevice.RequestAccessForMediaTypeAsync(AVAuthorizationMediaType.Audio))
                throw new UnauthorizedAccessException("Microphone permission is required");

            // Setup capture session — do NOT let it reconfigure our shared AVAudioSession
            // (would otherwise interrupt SFSpeechRecognizer / Shiny.Speech in the middle of a game)
            this.captureSession = new AVCaptureSession();
            this.captureSession.AutomaticallyConfiguresApplicationAudioSession = false;

            // Setup video input
            var devicePosition = useFrontCamera ? AVCaptureDevicePosition.Front : AVCaptureDevicePosition.Back;
            this.videoDevice = GetCameraDevice(devicePosition);

            if (this.videoDevice == null)
                throw new InvalidOperationException($"No {(useFrontCamera ? "front" : "back")} camera found");

            this.videoInput = new AVCaptureDeviceInput(this.videoDevice, out var videoError);
            if (videoError != null)
                throw new InvalidOperationException($"Failed to create video input: {videoError.LocalizedDescription}");

            if (!this.captureSession.CanAddInput(this.videoInput))
                throw new InvalidOperationException("Cannot add video input to capture session");

            this.captureSession.AddInput(this.videoInput);

            // not every front camera does 1080p
            this.captureSession.SessionPreset = this.captureSession.CanSetSessionPreset(AVCaptureSession.Preset1920x1080)
                ? AVCaptureSession.Preset1920x1080
                : AVCaptureSession.PresetHigh;

            // Setup audio input
            if (captureAudio)
            {
                var audioDevice = AVCaptureDevice.GetDefaultDevice(AVMediaTypes.Audio);
                if (audioDevice != null)
                {
                    this.audioInput = new AVCaptureDeviceInput(audioDevice, out var audioError);
                    if (audioError == null && this.captureSession.CanAddInput(this.audioInput))
                        this.captureSession.AddInput(this.audioInput);
                }
            }

            // Setup movie file output
            this.movieOutput = new AVCaptureMovieFileOutput();
            if (!this.captureSession.CanAddOutput(this.movieOutput))
                throw new InvalidOperationException("Cannot add movie output to capture session");
            
            this.captureSession.AddOutput(this.movieOutput);
            this.SetVideoOrientation();

            this.outputFileUrl = NSUrl.FromFilename(outputPath);

            // StartRunning blocks until the camera is up - keep it off the UI thread
            var session = this.captureSession;
            await Task.Run(session.StartRunning);

            // Start recording
            this.finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var recordingDelegate = new MovieFileOutputRecordingDelegate(this);
            this.movieOutput.StartRecordingToOutputFile(this.outputFileUrl, recordingDelegate);
        }
        catch
        {
            // thrown rather than swallowed - otherwise the base class reports a recording that never started
            this.Cleanup();
            throw;
        }
    }


    /// <summary>
    /// Records upright for the way the interface is turned - without it every game (played in
    /// landscape) plays back sideways
    /// </summary>
    void SetVideoOrientation()
    {
        var connection = this.movieOutput?.ConnectionFromMediaType(AVMediaTypes.Video.GetConstant()!);
        if (connection == null)
            return;

        var interfaceOrientation = UIApplication.SharedApplication
            .ConnectedScenes
            .OfType<UIWindowScene>()
            .Select(x => OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26)
                ? x.EffectiveGeometry.InterfaceOrientation
#pragma warning disable CA1422
                : x.InterfaceOrientation)
#pragma warning restore CA1422
            .FirstOrDefault(UIInterfaceOrientation.Portrait);

#pragma warning disable CA1422 // VideoOrientation is replaced by VideoRotationAngle on 17+, but still works and covers 15/16
        if (connection.SupportsVideoOrientation)
        {
            connection.VideoOrientation = interfaceOrientation switch
            {
                UIInterfaceOrientation.LandscapeLeft => AVCaptureVideoOrientation.LandscapeLeft,
                UIInterfaceOrientation.LandscapeRight => AVCaptureVideoOrientation.LandscapeRight,
                UIInterfaceOrientation.PortraitUpsideDown => AVCaptureVideoOrientation.PortraitUpsideDown,
                _ => AVCaptureVideoOrientation.Portrait
            };
        }
#pragma warning restore CA1422
    }

    protected override async Task<string?> StopRecordingPlatform()
    {
        try
        {
            // the movie file is finished asynchronously - tearing the session down before
            // FinishedRecording leaves a truncated file the score page cannot play
            var finished = this.finished;
            if (this.movieOutput?.Recording == true && finished != null)
            {
                this.movieOutput.StopRecording();
                await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            return this.outputFileUrl?.Path;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to stop video recorder");
            throw;
        }
        finally
        {
            this.Cleanup();
        }
    }

    static AVCaptureDevice? GetCameraDevice(AVCaptureDevicePosition position)
    {
        var devices = AVCaptureDeviceDiscoverySession
            .Create(
                [
                    AVCaptureDeviceType.BuiltInDualCamera,
                    AVCaptureDeviceType.BuiltInDualWideCamera,
                    AVCaptureDeviceType.BuiltInTripleCamera,
                    AVCaptureDeviceType.BuiltInTrueDepthCamera,
                    AVCaptureDeviceType.BuiltInUltraWideCamera,
                    AVCaptureDeviceType.BuiltInWideAngleCamera,
                    AVCaptureDeviceType.BuiltInTelephotoCamera
                ],
                AVMediaTypes.Video,
                position
            );

        return devices.Devices.FirstOrDefault();
    }


    void Cleanup()
    {
        try
        {
            this.captureSession?.StopRunning();

            if (this.videoInput != null)
            {
                this.captureSession?.RemoveInput(this.videoInput);
                this.videoInput?.Dispose();
                this.videoInput = null;
            }

            if (this.audioInput != null)
            {
                this.captureSession?.RemoveInput(this.audioInput);
                this.audioInput?.Dispose();
                this.audioInput = null;
            }

            if (this.movieOutput != null)
            {
                this.captureSession?.RemoveOutput(this.movieOutput);
                this.movieOutput?.Dispose();
                this.movieOutput = null;
            }

            this.captureSession?.Dispose();
            this.captureSession = null;

            this.videoDevice?.Dispose();
            this.videoDevice = null;
        }
        catch (Exception ex)
        {
            this.OnError(ex);
        }
    }


    internal void ProcessDelegate(NSError? error, NSUrl outputFileUrl)
    {
        // an error here can still mean a usable file (AVErrorRecordingSuccessfullyFinishedKey) - either
        // way the stop is over
        this.finished?.TrySetResult();

        if (error != null)
            this.OnError(new Exception(error.LocalizedDescription));
    }

    class MovieFileOutputRecordingDelegate(VideoRecorder service) : AVCaptureFileOutputRecordingDelegate
    {
        public override void FinishedRecording(
            AVCaptureFileOutput output,
            NSUrl outputFileUrl,
            NSObject[] connections,
            NSError? error
        ) => service.ProcessDelegate(error, outputFileUrl);
    }
}
