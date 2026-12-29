using Cirrus.Behaviors;
using Cirrus.Primitives;
using Cirrus.ViewModels;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace Cirrus.Dialogs;

public abstract class ProxyLoginDialogContentBase : View<ProxyLoginDialogContentViewModel>;

public sealed partial class ProxyLoginDialogContent
{
    private readonly ContentDialog _parentDialog;

    public string CopyTooltip { get; } =
        "Dialogs/ProxyLoginDialog/CopyTooltip".GetLocalized() ?? "Copy";

    public string RevealCertificateTooltip { get; } =
        "Dialogs/ProxyLoginDialog/RevealCertificateTooltip".GetLocalized() ?? "Reveal CA Certificate in File Explorer";

    public ProxyLoginDialogContent(ContentDialog parentDialog)
    {
        _parentDialog = parentDialog;
        InitializeComponent();
        this.AttachEventTriggerBehaviorToCommand<FrameworkElement, LoadedEventTriggerBehavior>(ViewModel.StartProxyCommand);
        Unloaded += OnUnloaded;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Unloaded -= OnUnloaded;
        ViewModel.Cleanup();
    }

    private void CopyHostButton_Click(object sender, RoutedEventArgs e)
    {
        CopyWithFeedback(ViewModel.Host, CopyHostIcon);
    }

    private void CopyPortButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.HasPort) return;
        CopyWithFeedback(ViewModel.PortDisplay, CopyPortIcon);
    }

    private async void CopyWithFeedback(string text, FontIcon icon)
    {
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);

        var originalGlyph = icon.Glyph;
        var originalForeground = icon.Foreground;

        icon.Glyph = "\uE73E";
        var successColor = ActualTheme == ElementTheme.Dark
            ? Windows.UI.Color.FromArgb(255, 108, 203, 95)
            : Windows.UI.Color.FromArgb(255, 15, 123, 15);
        icon.Foreground = new SolidColorBrush(successColor);

        await Task.Delay(1500);

        icon.Glyph = originalGlyph;
        icon.Foreground = originalForeground;
    }

    [RelayCommand]
    private async Task Finish()
    {
        await ViewModel.Complete();
        _parentDialog.Hide();
    }

    [RelayCommand]
    private async Task Cancel()
    {
        await ViewModel.Cancel();
        _parentDialog.Hide();
    }
}
