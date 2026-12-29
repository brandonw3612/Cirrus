using System.ComponentModel;
using Cirrus.Behaviors;
using Cirrus.Primitives;
using Cirrus.ViewModels;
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
    private CancellationTokenSource? _copyHostFeedbackCts;
    private CancellationTokenSource? _copyPortFeedbackCts;

    public string CopyTooltip { get; } =
        "Dialogs/ProxyLoginDialog/CopyTooltip".GetLocalized() ?? "Copy";

    public string RevealCertificateTooltip { get; } =
        "Dialogs/ProxyLoginDialog/RevealCertificateTooltip".GetLocalized() ?? "Reveal CA Certificate in File Explorer";

    public ProxyLoginDialogContent(ContentDialog parentDialog)
    {
        _parentDialog = parentDialog;
        InitializeComponent();
        this.AttachEventTriggerBehaviorToCommand<FrameworkElement, LoadedEventTriggerBehavior>(ViewModel.StartProxyCommand);

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        _parentDialog.IsPrimaryButtonEnabled = ViewModel.CanFinish;
        _parentDialog.PrimaryButtonClick += OnParentDialogPrimaryButtonClick;
        _parentDialog.CloseButtonClick += OnParentDialogCloseButtonClick;

        // Clean up on ContentDialog.Closed instead of FrameworkElement.Unloaded:
        // WinUI 3 ContentDialog fires a spurious Unloaded event on its content during ShowAsync layout/reparenting,
        // which would otherwise terminate the Copycat sidecar mid-startup.
        _parentDialog.Closed += OnParentDialogClosed;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ProxyLoginDialogContentViewModel.CanFinish) or null)
        {
            _parentDialog.IsPrimaryButtonEnabled = ViewModel.CanFinish;
        }
    }

    private async void OnParentDialogPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var deferral = args.GetDeferral();
        try
        {
            await ViewModel.Complete();
        }
        finally
        {
            deferral.Complete();
        }
    }

    private async void OnParentDialogCloseButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (ViewModel.IsWorkingOnAction)
        {
            args.Cancel = true;
            return;
        }

        var deferral = args.GetDeferral();
        try
        {
            await ViewModel.Cancel();
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void OnParentDialogClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _parentDialog.PrimaryButtonClick -= OnParentDialogPrimaryButtonClick;
        _parentDialog.CloseButtonClick -= OnParentDialogCloseButtonClick;
        _parentDialog.Closed -= OnParentDialogClosed;

        _copyHostFeedbackCts?.Cancel();
        _copyHostFeedbackCts?.Dispose();
        _copyHostFeedbackCts = null;

        _copyPortFeedbackCts?.Cancel();
        _copyPortFeedbackCts?.Dispose();
        _copyPortFeedbackCts = null;

        ViewModel.Cleanup();
    }

    private void CopyHostButton_Click(object sender, RoutedEventArgs e)
    {
        StartCopyFeedback(ViewModel.Host, CopyHostIcon, ref _copyHostFeedbackCts);
    }

    private void CopyPortButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.HasPort) return;
        StartCopyFeedback(ViewModel.PortDisplay, CopyPortIcon, ref _copyPortFeedbackCts);
    }

    private static void StartCopyFeedback(string text, FontIcon icon, ref CancellationTokenSource? cts)
    {
        cts?.Cancel();
        cts?.Dispose();
        cts = new CancellationTokenSource();
        _ = RunCopyFeedbackAsync(text, icon, cts.Token);
    }

    private static async Task RunCopyFeedbackAsync(string text, FontIcon icon, CancellationToken cancellationToken)
    {
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);

        icon.Glyph = "\uE73E";
        if (WinApp.Current.Resources.TryGetValue("SystemFillColorSuccessBrush", out var brushObj)
            && brushObj is Brush successBrush)
        {
            icon.Foreground = successBrush;
        }

        try
        {
            await Task.Delay(1500, cancellationToken);
            icon.Glyph = "\uE8C8";
            icon.ClearValue(IconElement.ForegroundProperty);
        }
        catch (TaskCanceledException)
        {
            // Superseded by a newer copy action or dialog close.
        }
    }
}
