using Android;
using Android.Content;
using Android.Hardware.Camera2;
using Android.Hardware.Camera2.Params;
using Android.Media;
using Android.Views;
using AndroidX.Core.App;
using AndroidX.Core.Content;

namespace GoneDotNet.HeadsUp.Services;


[Singleton(Type = typeof(IVideoRecorder))]
public class VideoRecorder(ILogger<VideoRecorder> logger) : BaseVideoRecorder(logger)
{
    static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(5);

    CameraDevice? cameraDevice;
    CameraCaptureSession? captureSession;
    MediaRecorder? mediaRecorder;
    CameraManager? cameraManager;

    public override bool IsSupported => true;


    protected override async Task StartRecordingPlatformAsync(string outputPath, bool useFrontCamera, bool captureAudio)
    {
        try
        {
            if (!await CheckPermissionsAsync(captureAudio))
                throw new UnauthorizedAccessException("Camera permission is required");

            var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("No current activity");
            this.cameraManager = (CameraManager)activity.GetSystemService(Context.CameraService)!;

            var cameraId = this.GetCameraId(useFrontCamera)
                ?? throw new InvalidOperationException($"No {(useFrontCamera ? "front" : "back")} camera found");

            var characteristics = this.cameraManager.GetCameraCharacteristics(cameraId);
            var size = ChooseVideoSize(characteristics);

            // order matters: sources, output format, encoders, then prepare
            this.mediaRecorder = OperatingSystem.IsAndroidVersionAtLeast(31)
                ? new MediaRecorder(activity)
#pragma warning disable CA1422
                : new MediaRecorder();
#pragma warning restore CA1422

            if (captureAudio)
                this.mediaRecorder.SetAudioSource(AudioSource.Mic);

            this.mediaRecorder.SetVideoSource(VideoSource.Surface);
            this.mediaRecorder.SetOutputFormat(OutputFormat.Mpeg4);
            this.mediaRecorder.SetOutputFile(outputPath);
            this.mediaRecorder.SetVideoEncoder(VideoEncoder.H264);

            if (captureAudio)
                this.mediaRecorder.SetAudioEncoder(AudioEncoder.Aac);

            this.mediaRecorder.SetVideoSize(size.Width, size.Height);
            this.mediaRecorder.SetVideoFrameRate(30);
            this.mediaRecorder.SetVideoEncodingBitRate(size.Width >= 1920 ? 10_000_000 : 5_000_000);
            // without this the file plays back sideways - the sensor is mounted at its own angle and the
            // game is played in landscape
            this.mediaRecorder.SetOrientationHint(GetRelativeRotation(characteristics, activity));
            this.mediaRecorder.Prepare();

            var surface = this.mediaRecorder.Surface ?? throw new InvalidOperationException("MediaRecorder has no input surface");

            var opened = new TaskCompletionSource<CameraDevice>(TaskCreationOptions.RunContinuationsAsynchronously);
            this.cameraManager.OpenCamera(cameraId, new CameraStateCallback(this, opened), null);
            this.cameraDevice = await opened.Task.WaitAsync(OpenTimeout);

            var configured = new TaskCompletionSource<CameraCaptureSession>(TaskCreationOptions.RunContinuationsAsynchronously);
#pragma warning disable CA1422 // the SessionConfiguration overload is API 28+, this one covers every supported version
            this.cameraDevice.CreateCaptureSession([surface], new CaptureStateCallback(configured), null);
#pragma warning restore CA1422
            this.captureSession = await configured.Task.WaitAsync(OpenTimeout);

            // a session does nothing until it is asked for frames - without a repeating request the
            // recorder never receives one, writes an empty file and throws on Stop
            var request = this.cameraDevice.CreateCaptureRequest(CameraTemplate.Record);
            request.AddTarget(surface);
            this.captureSession.SetRepeatingRequest(request.Build(), null, null);

            this.mediaRecorder.Start();
        }
        catch
        {
            this.Cleanup();
            throw;
        }
    }


    protected override Task<string?> StopRecordingPlatform()
    {
        try
        {
            // MediaRecorder.Stop finishes the file before it returns
            this.captureSession?.StopRepeating();
            this.mediaRecorder?.Stop();
            return Task.FromResult(CurrentOutputPath);
        }
        finally
        {
            this.Cleanup();
        }
    }


    static async Task<bool> CheckPermissionsAsync(bool captureAudio)
    {
        var activity = Platform.CurrentActivity;
        if (activity == null)
            return false;

        // the video goes to app private storage - no storage permission (which API 33+ never grants anyway)
        string[] required = captureAudio
            ? [Manifest.Permission.Camera, Manifest.Permission.RecordAudio]
            : [Manifest.Permission.Camera];

        if (required.All(x => IsGranted(activity, x)))
            return true;

        ActivityCompat.RequestPermissions(activity, required, 1001);

        // the result comes back to the activity - poll for it rather than wiring a callback through MainActivity
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(500);
            if (required.All(x => IsGranted(activity, x)))
                return true;
        }
        return false;
    }


    static bool IsGranted(Context context, string permission)
        => ContextCompat.CheckSelfPermission(context, permission) == Android.Content.PM.Permission.Granted;


    string? GetCameraId(bool useFrontCamera)
    {
        var wanted = useFrontCamera ? (int)LensFacing.Front : (int)LensFacing.Back;

        return this.cameraManager!
            .GetCameraIdList()
            .FirstOrDefault(id =>
            {
                var facing = this.cameraManager.GetCameraCharacteristics(id).Get(CameraCharacteristics.LensFacing);
                return facing != null && (int)facing == wanted;
            });
    }


    /// <summary>
    /// Front cameras often cannot record 1080p - take the largest 16:9 size up to 1080p the camera
    /// says MediaRecorder can have, rather than failing Prepare / session configuration
    /// </summary>
    static Android.Util.Size ChooseVideoSize(CameraCharacteristics characteristics)
    {
        var map = characteristics.Get(CameraCharacteristics.ScalerStreamConfigurationMap) as StreamConfigurationMap;
        var sizes = map?.GetOutputSizes(Java.Lang.Class.FromType(typeof(MediaRecorder))) ?? [];

        return sizes
            .Where(x => x.Width <= 1920 && x.Height <= 1080 && x.Width * 9 == x.Height * 16)
            .OrderByDescending(x => x.Width)
            .FirstOrDefault()
            ?? sizes
                .Where(x => x.Width <= 1920 && x.Height <= 1080)
                .OrderByDescending(x => x.Width * x.Height)
                .FirstOrDefault()
            ?? new Android.Util.Size(1280, 720);
    }


    /// <summary>
    /// The rotation to record with so the video is upright for how the screen is turned right now
    /// (developer.android.com - camera orientations, computeRelativeRotation)
    /// </summary>
    static int GetRelativeRotation(CameraCharacteristics characteristics, Android.App.Activity activity)
    {
        var sensorDegrees = (int)(characteristics.Get(CameraCharacteristics.SensorOrientation) ?? 0);
        var facing = characteristics.Get(CameraCharacteristics.LensFacing);
        var sign = facing != null && (int)facing == (int)LensFacing.Front ? 1 : -1;

#pragma warning disable CA1422, CA1416
        var rotation = OperatingSystem.IsAndroidVersionAtLeast(30)
            ? activity.Display?.Rotation
            : activity.WindowManager?.DefaultDisplay?.Rotation;
#pragma warning restore CA1422, CA1416

        var surfaceDegrees = rotation switch
        {
            SurfaceOrientation.Rotation90 => 90,
            SurfaceOrientation.Rotation180 => 180,
            SurfaceOrientation.Rotation270 => 270,
            _ => 0
        };

        return (sensorDegrees - surfaceDegrees * sign + 360) % 360;
    }


    void Cleanup()
    {
        try { this.captureSession?.Close(); }
        catch (Exception ex) { this.OnError(ex); }
        finally { this.captureSession = null; }

        try { this.cameraDevice?.Close(); }
        catch (Exception ex) { this.OnError(ex); }
        finally { this.cameraDevice = null; }

        try { this.mediaRecorder?.Release(); }
        catch (Exception ex) { this.OnError(ex); }
        finally { this.mediaRecorder = null; }
    }


    class CameraStateCallback(VideoRecorder service, TaskCompletionSource<CameraDevice> opened) : CameraDevice.StateCallback
    {
        public override void OnOpened(CameraDevice camera)
        {
            if (!opened.TrySetResult(camera))
                camera.Close(); // opened after we gave up waiting
        }

        public override void OnDisconnected(CameraDevice camera)
        {
            camera.Close();
            opened.TrySetException(new InvalidOperationException("Camera disconnected"));
            service.cameraDevice = null;
        }

        public override void OnError(CameraDevice camera, CameraError error)
        {
            camera.Close();
            service.cameraDevice = null;

            var ex = new InvalidOperationException($"Camera Error: {error}");
            if (!opened.TrySetException(ex))
                service.OnError(ex);
        }
    }

    class CaptureStateCallback(TaskCompletionSource<CameraCaptureSession> configured) : CameraCaptureSession.StateCallback
    {
        public override void OnConfigured(CameraCaptureSession session)
            => configured.TrySetResult(session);

        public override void OnConfigureFailed(CameraCaptureSession session)
            => configured.TrySetException(new InvalidOperationException("Camera capture session configuration failed"));
    }
}
