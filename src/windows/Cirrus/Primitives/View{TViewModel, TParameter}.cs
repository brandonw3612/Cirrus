using Cirrus.Application.Exceptions;
using Cirrus.Base.Primitives;
using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;
using Cirrus.Behaviors;
using Cirrus.ViewModels;
using Cirrus.Views;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Cirrus.Primitives;

public abstract class View<TViewModel, TParameter> : Page
    where TViewModel : ViewModel<TParameter>, new()
{
    public TViewModel ViewModel
    {
        get => (TViewModel)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }
    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(nameof(ViewModel), typeof(TViewModel), typeof(View<TViewModel, TParameter>),
            new PropertyMetadata(new TViewModel()));

    /// <summary>
    /// Whether <typeparamref name="TViewModel"/> is backed by an application-layer session,
    /// which changes how the page loads, reports errors and refreshes.
    /// </summary>
    private static readonly bool IsSessionViewModel = typeof(ISessionViewModel).IsAssignableFrom(typeof(TViewModel));

    /// <summary>
    /// Whether this page is the frame's current page, between <see cref="OnNavigatedTo"/> and
    /// <see cref="OnNavigatedFrom"/>.
    /// </summary>
    private bool _isNavigatedTo;

    protected View()
    {
        ViewModel = new();
        NavigationCacheMode = NavigationCacheMode.Disabled;
        this.AttachEventTriggerBehaviorToCommand<FrameworkElement, UnloadedEventTriggerBehavior>(new RelayCommand(() =>
        {
            ViewModel.TryRecycleDisposable();
        }));
        if (IsSessionViewModel)
        {
            // Unloaded also fires when the page only leaves the visual tree for a moment:
            // follow the session again once it is back.
            Loaded += (_, _) =>
            {
                if (_isNavigatedTo) ViewModel.TryAllocateDisposable();
            };
        }
    }
    
    protected virtual Task LoadVisualContentAsync()
    {
        // Do nothing.
        return Task.CompletedTask;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        _isNavigatedTo = true;
        if (IsSessionViewModel)
        {
            await NavigateToSessionViewModelAsync(e);
            base.OnNavigatedTo(e);
            return;
        }

        // LEGACY(session-migration): navigation for view models that load themselves. Once every page using this
        // base class is session-backed, delete this path and constrain TViewModel to ISessionViewModel.
        var window = MainWindow.Current!;
        try
        {
            switch (e.Parameter)
            {
                case TViewModel viewModel:
                    ViewModel = viewModel;
                    window.SetCurrentViewIdentifier(ViewModel.ViewIdentifier);
                    break;
                case TParameter parameter:
                    ViewModel = new()
                    {
                        Parameter = parameter
                    };
                    window.SetCurrentViewIdentifier(ViewModel.ViewIdentifier);
                    // When the passed-in parameter is not a ViewModel instance can we say we're on a new page,
                    // and thus we should push the current page onto the navigation stack.
                    if (e.Parameter is not TViewModel) window.NavigationStack.Push(GetType(), ViewModel);
                    // Otherwise we are doing a backward navigation and we simply just do nothing.
                    ViewModel.IsLoading = true;
                    await ViewModel.LoadDataAsync();
                    break;
                default:
#if DEBUG
                    throw new Exception(
                        $"Navigation parameter type: <{e.Parameter.GetType()}>. " +
                        $"Expected: <{typeof(TViewModel)}> or <null>.");
#else
                    return;
#endif
            }
            ViewModel.TryAllocateDisposable();
            await LoadVisualContentAsync();
        }
        catch (Exception exception)
        {
            switch (exception)
            {
                case ILoggableException loggableException:
                {
                    await LogExceptionAsync(loggableException);
                    await window.DialogController.ShowMessageBoxAsync(
                        "MessageBoxes/Error/Title".GetLocalized() ?? "{InvalidResource}",
                        "MessageBoxes/PageLoadUnsolvableIssue/Content".GetLocalized() ?? "{InvalidResource}",
                        "Controls/Buttons/NavigateBack/Content".GetLocalized() ?? "{InvalidResource}"
                    );
                    MainWindowViewModel.NavigateBack();
                    break;
                }
                default:
                {
                    switch (await window.DialogController.ShowMessageBoxAsync(
                                "MessageBoxes/Error/Title".GetLocalized() ?? "{InvalidResource}",
                                string.Format("MessageBoxes/PageLoadNetworkIssue/Content/Format".GetLocalized() ?? "{InvalidResource}", exception.Message),
                                "Controls/Buttons/Reload/Content".GetLocalized() ?? "{InvalidResource}",
                                "Controls/Buttons/NavigateBack/Content".GetLocalized() ?? "{InvalidResource}"
                            ))
                    {
                        case ContentDialogResult.Primary: await RefreshViewAsync(); break;
                        default: MainWindowViewModel.NavigateBack(); break;
                    }
                    break;
                }
            }
        }
        finally
        {
            ViewModel.IsLoading = false;
        }
        
        base.OnNavigatedTo(e);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        _isNavigatedTo = false;
        ViewModel.TryRecycleDisposable();
        base.OnNavigatedFrom(e);
    }

    public async Task RefreshViewAsync()
    {
        if (IsSessionViewModel)
        {
            // The session supersedes the running load, so the same view model (and the navigation stack's
            // reference to it) stays valid.
            await LoadSessionViewModelAsync();
            return;
        }

        // LEGACY(session-migration): delete with the legacy navigation path.
        var parameter = ViewModel.Parameter;
        ViewModel = new() { Parameter = parameter };
        await ViewModel.LoadDataAsync();
        await LoadVisualContentAsync();
    }

    /// <summary>
    /// Navigation for session-backed view models. The view model follows its session before loading,
    /// so content appears as the session publishes it; <see cref="LoadVisualContentAsync"/> therefore
    /// runs before the load instead of after it.
    /// </summary>
    private async Task NavigateToSessionViewModelAsync(NavigationEventArgs e)
    {
        var window = MainWindow.Current!;
        switch (e.Parameter)
        {
            case TViewModel viewModel:
                // Backward navigation: the view model keeps its state and resumes a load cut short by leaving.
                ViewModel = viewModel;
                window.SetCurrentViewIdentifier(ViewModel.ViewIdentifier);
                ViewModel.TryAllocateDisposable();
                await LoadVisualContentAsync();
                break;
            case TParameter parameter:
                ViewModel = new()
                {
                    Parameter = parameter
                };
                window.SetCurrentViewIdentifier(ViewModel.ViewIdentifier);
                window.NavigationStack.Push(GetType(), ViewModel);
                ViewModel.TryAllocateDisposable();
                await LoadVisualContentAsync();
                await LoadSessionViewModelAsync();
                break;
            default:
#if DEBUG
                throw new Exception(
                    $"Navigation parameter type: <{e.Parameter.GetType()}>. " +
                    $"Expected: <{typeof(TViewModel)}> or <{typeof(TParameter)}>.");
#else
                return;
#endif
        }
    }

    /// <summary>
    /// Loads the current session-backed view model and reports a failure, unless the user has left the page.
    /// </summary>
    private async Task LoadSessionViewModelAsync()
    {
        var viewModel = ViewModel;
        try
        {
            await viewModel.LoadDataAsync();
        }
        catch (Exception exception)
        {
            if (!_isNavigatedTo || !ReferenceEquals(viewModel, ViewModel)) return;
            await ReportSessionLoadFailureAsync(exception, ((ISessionViewModel)viewModel).HasContent);
        }
    }

    /// <summary>
    /// Reports a failed load of a session-backed page. If the page already shows content the user can stay on it;
    /// otherwise dismissing the message navigates back.
    /// </summary>
    private async Task ReportSessionLoadFailureAsync(Exception exception, bool hasContent)
    {
        var window = MainWindow.Current!;
        var title = "MessageBoxes/Error/Title".GetLocalized() ?? "{InvalidResource}";
        var dismissText = (hasContent ? "Controls/Buttons/OK/Content" : "Controls/Buttons/NavigateBack/Content")
            .GetLocalized() ?? "{InvalidResource}";

        switch (exception)
        {
            case PageContentNotFoundException:
            {
                await window.DialogController.ShowMessageBoxAsync(
                    title,
                    "MessageBoxes/PageContentNotFound/Content".GetLocalized() ?? "{InvalidResource}",
                    dismissText
                );
                break;
            }
            case ILoggableException loggableException:
            {
                await LogExceptionAsync(loggableException);
                await window.DialogController.ShowMessageBoxAsync(
                    title,
                    "MessageBoxes/PageLoadUnsolvableIssue/Content".GetLocalized() ?? "{InvalidResource}",
                    dismissText
                );
                break;
            }
            default:
            {
                var result = await window.DialogController.ShowMessageBoxAsync(
                    title,
                    string.Format(
                        "MessageBoxes/PageLoadNetworkIssue/Content/Format".GetLocalized() ?? "{InvalidResource}",
                        exception.Message
                    ),
                    "Controls/Buttons/Reload/Content".GetLocalized() ?? "{InvalidResource}",
                    dismissText
                );
                if (result is ContentDialogResult.Primary)
                {
                    await LoadSessionViewModelAsync();
                    return;
                }
                break;
            }
        }

        if (!hasContent && _isNavigatedTo)
        {
            MainWindowViewModel.NavigateBack();
        }
    }

    private static async Task LogExceptionAsync(ILoggableException loggableException)
    {
        if (UserPreferenceService.GetService() is { General.SendDiagnosticsData: true } &&
            IEventLogService.GetService() is { } eventLogService)
        {
            var log = loggableException.GenerateLog();
            await eventLogService.LogErrorAsync(log.Exception, log.Properties);
        }
    }
}
