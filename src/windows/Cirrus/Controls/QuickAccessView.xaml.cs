using Cirrus.Commanding;
using Cirrus.ViewModels;
using CommunityToolkit.WinUI;

namespace Cirrus.Controls;

public sealed partial class QuickAccessView
{
    public AccountViewModel Account { get; } = (WinApp.Current as App)!.Account;

    public QuickAccessViewModel QuickAccess { get; } = (WinApp.Current as App)!.QuickAccess;

    public CreatePlaylistCommand CreatePlaylistCommand => CreatePlaylistCommand.Instance;

    public string? CreatePlaylistToolTip { get; } = "Controls/QuickAccessView/PlaylistsHeader/CreateButton/ToolTip".GetLocalized();

    public QuickAccessView()
    {
        InitializeComponent();
    }
}
