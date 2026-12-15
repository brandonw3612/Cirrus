using Cirrus.Application.Controllers;
using Cirrus.LiveModels;
using Cirrus.Models.Business.Network;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Cirrus.ViewModels;

public partial class NetworkProxyConfigDialogContentViewModel : ObservableObject
{
    private readonly SettingsController _settingsController = SettingsController.Current;

    public NetworkProxyConfigDialogContentViewModel()
    {
        AvailableProxyModes =
        [
            new("Dialogs/NetworkProxyConfigDialogContent/ProxyModes/Off")
                { Attachment = ProxyMode.NoProxy },

            new("Dialogs/NetworkProxyConfigDialogContent/ProxyModes/System")
                { Attachment = ProxyMode.SystemProxy },

            new("Dialogs/NetworkProxyConfigDialogContent/ProxyModes/Custom")
                { Attachment = ProxyMode.CustomProxy }
        ];

        var state = _settingsController.State;
        PreferredProxyMode = AvailableProxyModes.Find(m => m.Attachment == state.ProxyMode) ??
                             AvailableProxyModes[0];
        CustomProxyHost = state.CustomProxyHost;
        CustomProxyPort = state.CustomProxyPort?.ToString() ?? string.Empty;
    }

    public List<LocalizedText<ProxyMode>> AvailableProxyModes { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomProxyMode))]
    public partial LocalizedText<ProxyMode> PreferredProxyMode { get; set; }

    [ObservableProperty] public partial string CustomProxyHost { get; set; }

    [ObservableProperty] public partial string CustomProxyPort { get; set; }

    public bool IsCustomProxyMode => PreferredProxyMode.Attachment == ProxyMode.CustomProxy;

    partial void OnPreferredProxyModeChanged(LocalizedText<ProxyMode> value)
    {
        if (value.Attachment == ProxyMode.CustomProxy && string.IsNullOrEmpty(CustomProxyHost))
        {
            var state = _settingsController.State;
            CustomProxyHost = state.CustomProxyHost;
            CustomProxyPort = state.CustomProxyPort?.ToString() ?? string.Empty;
        }
    }

    public void UpdateSettings()
    {
        int? parsedPort = int.TryParse(CustomProxyPort, out var port) ? port : null;
        _settingsController.TryApplyNetworkProxy(
            PreferredProxyMode.Attachment,
            CustomProxyHost,
            parsedPort
        );
    }
}
