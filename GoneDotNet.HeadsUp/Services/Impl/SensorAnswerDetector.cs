namespace GoneDotNet.HeadsUp.Services.Impl;


[Singleton]
public class SensorAnswerDetector(ILogger<SensorAnswerDetector> logger) : IAnswerDetector
{
    readonly Lock sync = new();
    readonly TiltDetector tilt = new();
    bool isMonitoring;

    public event EventHandler<AnswerType>? AnswerDetected;

    // in a car the phone sits in a mount or a cup holder - every bump would be a flip
    public bool IsHandheldOnly => true;


    public Task Start()
    {
        lock (this.sync)
        {
            if (this.isMonitoring)
                return Task.CompletedTask;

            var accelerometer = Accelerometer.Default;
            if (!accelerometer.IsSupported)
            {
                logger.LogWarning("Accelerometer not supported on this device");
                return Task.CompletedTask;
            }

            this.tilt.Reset();
            accelerometer.ReadingChanged += this.OnReadingChanged;

            try
            {
                if (!accelerometer.IsMonitoring)
                    accelerometer.Start(SensorSpeed.Game);

                this.isMonitoring = true;
                logger.LogInformation("Tilt detection started");
            }
            catch (Exception ex)
            {
                accelerometer.ReadingChanged -= this.OnReadingChanged;
                logger.LogWarning(ex, "Failed to start the accelerometer");
            }
        }

        return Task.CompletedTask;
    }


    public Task Stop()
    {
        lock (this.sync)
        {
            if (!this.isMonitoring)
                return Task.CompletedTask;

            this.isMonitoring = false;

            var accelerometer = Accelerometer.Default;
            accelerometer.ReadingChanged -= this.OnReadingChanged;

            try
            {
                if (accelerometer.IsMonitoring)
                    accelerometer.Stop();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to stop the accelerometer");
            }

            logger.LogInformation("Tilt detection stopped");
        }

        return Task.CompletedTask;
    }


    void OnReadingChanged(object? sender, AccelerometerChangedEventArgs e)
    {
        var a = e.Reading.Acceleration;
        AnswerType? detected;

        lock (this.sync)
            detected = this.tilt.Process(a.X, a.Y, a.Z);

        if (detected == null)
            return;

        logger.LogInformation("Flip detected: {Answer} at {Pitch:F0}°", detected, this.tilt.Pitch);
        this.AnswerDetected?.Invoke(this, detected.Value);
    }
}
