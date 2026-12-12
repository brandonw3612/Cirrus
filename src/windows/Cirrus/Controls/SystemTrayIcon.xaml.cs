namespace Cirrus.Controls;

public sealed partial class SystemTrayIcon
{
    public App App { get; }

    public SystemTrayIcon()
    {
        App = (WinApp.Current as App)!;
        InitializeComponent();
    }
}
