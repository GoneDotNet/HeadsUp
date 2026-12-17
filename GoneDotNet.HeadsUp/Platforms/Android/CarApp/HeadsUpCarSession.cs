using Android.Content;
using AndroidX.Car.App;
using AndroidX.Lifecycle;

namespace GoneDotNet.HeadsUp;

public class HeadsUpCarSession : Session
{
    public HeadsUpCarSession()
        => this.Lifecycle.AddObserver(new ConnectionObserver());


    public override Screen OnCreateScreen(Intent? intent)
    {
        return new CarMainScreen(CarContext);
    }


    // the session lives for as long as Android Auto shows the app
    class ConnectionObserver : Java.Lang.Object, ILifecycleEventObserver
    {
        public void OnStateChanged(ILifecycleOwner source, Lifecycle.Event e)
        {
            if (e == Lifecycle.Event.OnCreate)
                CarConnection.IsConnected = true;
            else if (e == Lifecycle.Event.OnDestroy)
                CarConnection.IsConnected = false;
        }
    }
}
