namespace GoneDotNet.HeadsUp.Services;


/// <summary>
/// Whether CarPlay / Android Auto is showing the app - the phone's own screen going to the background
/// does not mean the app has been put away then, it is still on the car's display
/// </summary>
public static class CarConnection
{
    static volatile bool connected;

    public static bool IsConnected
    {
        get => connected;
        set => connected = value;
    }
}
