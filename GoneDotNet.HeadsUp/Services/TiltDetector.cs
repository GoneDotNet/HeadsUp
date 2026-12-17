namespace GoneDotNet.HeadsUp.Services;


/// <summary>
/// The heads up flip. The phone is held on the forehead with the screen facing the other players -
/// upright, so the screen's own axis (Z) is level. Tipping the screen down to the floor is a correct
/// answer, tipping it up to the ceiling is a pass, and the phone has to come back upright before the
/// next flip counts.
/// </summary>
/// <remarks>
/// Only Z is used - it is the screen normal in every orientation, so landscape left, landscape right
/// and portrait all flip the same way. MAUI reports Z as +1 G with the screen facing up on both iOS
/// and Android (iOS readings are negated to match Android).
/// </remarks>
public sealed class TiltDetector
{
    /// <summary>Screen pitched this far toward the floor or ceiling is a flip</summary>
    public const double TriggerDegrees = 50;

    /// <summary>Back within this of upright re-arms for the next flip</summary>
    public const double NeutralDegrees = 25;

    // exponential smoothing on the pitch - head movement and hand shake are fast, a flip is not
    const double Smoothing = 0.3;

    double? pitch;
    bool armed;


    /// <summary>The smoothed pitch of the screen in degrees - positive is up toward the ceiling</summary>
    public double? Pitch => this.pitch;

    /// <summary>Whether the phone has been upright since the last flip and will take another</summary>
    public bool IsArmed => this.armed;


    /// <summary>
    /// Forget everything - the phone has to be seen upright again before it will flip
    /// </summary>
    public void Reset()
    {
        this.pitch = null;
        this.armed = false;
    }


    /// <summary>
    /// Feeds one accelerometer reading (in G)
    /// </summary>
    /// <returns>The answer when this reading completes a flip</returns>
    public AnswerType? Process(double x, double y, double z)
    {
        var magnitude = Math.Sqrt(x * x + y * y + z * z);

        // well off 1 G the phone is being swung or bumped and gravity cannot be read from it
        if (magnitude < 0.6 || magnitude > 1.4)
            return null;

        var raw = Math.Asin(Math.Clamp(z / magnitude, -1, 1)) * 180.0 / Math.PI;
        var smoothed = this.pitch is { } previous
            ? previous + Smoothing * (raw - previous)
            : raw;
        this.pitch = smoothed;

        if (!this.armed)
        {
            // starts disarmed too - a phone lying on the table at the start of a game is not a flip
            if (Math.Abs(smoothed) <= NeutralDegrees)
                this.armed = true;

            return null;
        }

        if (smoothed >= TriggerDegrees)
        {
            this.armed = false;
            return AnswerType.Pass;
        }

        if (smoothed <= -TriggerDegrees)
        {
            this.armed = false;
            return AnswerType.Success;
        }

        return null;
    }
}
