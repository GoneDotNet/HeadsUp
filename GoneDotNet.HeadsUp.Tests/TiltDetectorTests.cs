using GoneDotNet.HeadsUp.Services;

namespace GoneDotNet.HeadsUp.Tests;


public class TiltDetectorTests
{
    /// <summary>
    /// Phone in landscape on the forehead, screen facing out, pitched by degrees -
    /// positive tips the screen up to the ceiling, negative down to the floor.
    /// Z is +1 G screen up (MAUI's convention on both platforms)
    /// </summary>
    static AnswerType? Hold(TiltDetector tilt, double pitchDegrees, int readings = 20, bool landscapeLeft = true)
    {
        var rad = pitchDegrees * Math.PI / 180.0;
        var x = Math.Cos(rad) * (landscapeLeft ? 1 : -1);
        var z = Math.Sin(rad);

        AnswerType? result = null;
        for (var i = 0; i < readings; i++)
            result ??= tilt.Process(x, 0, z);

        return result;
    }


    [Fact]
    public void Tip_Down_Is_Correct()
    {
        var tilt = new TiltDetector();
        Assert.Null(Hold(tilt, 0));
        Assert.Equal(AnswerType.Success, Hold(tilt, -80));
    }


    [Fact]
    public void Tip_Up_Is_Pass()
    {
        var tilt = new TiltDetector();
        Assert.Null(Hold(tilt, 0));
        Assert.Equal(AnswerType.Pass, Hold(tilt, 80));
    }


    [Fact]
    public void Same_Either_Way_Round()
    {
        var tilt = new TiltDetector();
        Assert.Null(Hold(tilt, 0, landscapeLeft: false));
        Assert.Equal(AnswerType.Success, Hold(tilt, -80, landscapeLeft: false));
    }


    [Fact]
    public void One_Flip_Per_Tip()
    {
        var tilt = new TiltDetector();
        Hold(tilt, 0);
        Assert.Equal(AnswerType.Success, Hold(tilt, -80));

        // still pointing at the floor - must not score again
        Assert.Null(Hold(tilt, -80, readings: 200));
    }


    [Fact]
    public void Coming_Back_Upright_Is_Not_A_Flip()
    {
        // the old detector re-baselined while tipped and read the return as a flip the other way
        var tilt = new TiltDetector();
        Hold(tilt, 0);
        Assert.Equal(AnswerType.Success, Hold(tilt, -80));
        Assert.Null(Hold(tilt, 0));
        Assert.Null(Hold(tilt, 10));
    }


    [Fact]
    public void Back_Upright_Arms_The_Next_Flip()
    {
        var tilt = new TiltDetector();
        Hold(tilt, 0);
        Assert.Equal(AnswerType.Success, Hold(tilt, -80));
        Assert.Null(Hold(tilt, 0));
        Assert.Equal(AnswerType.Pass, Hold(tilt, 80));
    }


    [Fact]
    public void Halfway_Back_Does_Not_Arm()
    {
        var tilt = new TiltDetector();
        Hold(tilt, 0);
        Assert.Equal(AnswerType.Success, Hold(tilt, -80));
        Assert.Null(Hold(tilt, -40));
        Assert.Null(Hold(tilt, -80));
    }


    [Fact]
    public void Small_Head_Movements_Are_Ignored()
    {
        var tilt = new TiltDetector();
        Hold(tilt, 0);
        Assert.Null(Hold(tilt, 30));
        Assert.Null(Hold(tilt, -30));
        Assert.Null(Hold(tilt, 20));
    }


    [Theory]
    [InlineData(90)]
    [InlineData(-90)]
    public void Lying_Flat_At_The_Start_Is_Not_A_Flip(double pitch)
    {
        var tilt = new TiltDetector();
        Assert.Null(Hold(tilt, pitch, readings: 200));
        Assert.False(tilt.IsArmed);
    }


    [Fact]
    public void A_Single_Jolt_Is_Smoothed_Out()
    {
        var tilt = new TiltDetector();
        Hold(tilt, 0);
        Assert.Null(Hold(tilt, -80, readings: 1));
        Assert.Null(Hold(tilt, 0));
    }


    [Fact]
    public void Shaking_Is_Ignored()
    {
        var tilt = new TiltDetector();
        Hold(tilt, 0);
        // 2.5 G - swung, not tipped
        Assert.Null(tilt.Process(0, 0, -2.5));
        Assert.True(tilt.IsArmed);
    }


    [Fact]
    public void Reset_Disarms()
    {
        var tilt = new TiltDetector();
        Hold(tilt, 0);
        tilt.Reset();
        Assert.False(tilt.IsArmed);
        Assert.Null(Hold(tilt, -80));
    }
}
