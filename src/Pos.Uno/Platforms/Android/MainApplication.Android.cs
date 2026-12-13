using Android.App;
using Android.Runtime;
using Uno.UI.Hosting;

namespace Pos.Uno;

[Application(Label = "ORKOI")]
public class MainApplication : global::Uno.UI.Runtime.Android.NativeApplication
{
    public MainApplication(IntPtr javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }

    protected override UnoPlatformHost CreateHost() =>
        UnoPlatformHostBuilder.Create()
            .App(() => new App())
            .UseAndroid()
            .Build();
}
