using Cirrus.Utilities;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Velopack;

namespace Cirrus;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build()
            .SetArgs(args)
            .SetAppUserModelId(AppEnvironment.AppUserModelId)
            .OnBeforeUninstallFastCallback(_ => AppIdentityRegistrar.Unregister())
            .Run();

        AppIdentityRegistrar.InitializeProcessIdentity();

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Microsoft.UI.Xaml.Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(
                DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
    }
}
