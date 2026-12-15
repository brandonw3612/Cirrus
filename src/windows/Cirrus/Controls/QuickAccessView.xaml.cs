using Cirrus.ViewModels;

namespace Cirrus.Controls;

public sealed partial class QuickAccessView
{
    public AccountViewModel Account { get; } = (WinApp.Current as App)!.Account;

    public QuickAccessViewModel QuickAccess { get; } = (WinApp.Current as App)!.QuickAccess;

    public QuickAccessView()
    {
        InitializeComponent();
    }
}
