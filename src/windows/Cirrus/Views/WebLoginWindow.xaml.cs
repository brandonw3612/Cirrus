using Cirrus.Application.Controllers;
using Cirrus.Primitives;
using Cirrus.Utilities;
using Microsoft.UI.Xaml;
using Microsoft.Web.WebView2.Core;

namespace Cirrus.Views;

public abstract class WebLoginWindowBase : AsyncChildWindow<bool>;

public sealed partial class WebLoginWindow
{
    private readonly LastFmController _lastFmController = LastFmController.Current;
    private bool _isAuthenticating;

    public WebLoginWindow()
    {
        InitializeComponent();
        Closed += OnWindowClosed;
    }

    protected override async Task OnInitializeAsync()
    {
        if (_lastFmController.GetAuthenticationUrl() is not { } authenticationUrl)
        {
            ReturnWith(false);
            return;
        }

        var env = await CoreWebView2Environment.CreateWithOptionsAsync(
            null,
            AppEnvironment.WebView2UserDataFolder,
            null);
        await WebView.EnsureCoreWebView2Async(env);
        WebView.CoreWebView2.NavigationStarting += OnNavigationStarting;
        WebView.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
        WebView.Source = new Uri(authenticationUrl);
    }

    private async void OnNavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    {
        if (!LastFmController.IsCallbackUrl(args.Uri))
        {
            LoadingProgressBar.Visibility = Visibility.Visible;
            return;
        }

        args.Cancel = true;
        if (_isAuthenticating) return;
        _isAuthenticating = true;
        LoadingProgressBar.Visibility = Visibility.Visible;

        var succeeded = await _lastFmController.CompleteAuthenticationFromCallbackAsync(args.Uri);
        ReturnWith(succeeded);
    }

    private void OnNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        if (!_isAuthenticating)
        {
            LoadingProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        Closed -= OnWindowClosed;
        if (WebView.CoreWebView2 is { } coreWebView)
        {
            coreWebView.NavigationStarting -= OnNavigationStarting;
            coreWebView.NavigationCompleted -= OnNavigationCompleted;
        }
    }
}
