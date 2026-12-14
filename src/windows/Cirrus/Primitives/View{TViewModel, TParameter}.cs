using Cirrus.Behaviors;
using Cirrus.ViewModels;
using Cirrus.Views;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Cirrus.Primitives;

public abstract class View<TViewModel, TParameter> : Page
    where TViewModel : ViewModel<TParameter>, ISessionViewModel, new()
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
        // Unloaded also fires when the page only leaves the visual tree for a moment:
        // follow the session again once it is back.
        Loaded += (_, _) =>
        {
            if (_isNavigatedTo) ViewModel.TryAllocateDisposable();
        };
    }

    protected virtual Task LoadVisualContentAsync()
    {
        // Do nothing.
        return Task.CompletedTask;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        _isNavigatedTo = true;
        await NavigateToSessionViewModelAsync(e);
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
        // The session supersedes the running load, so the same view model (and the navigation stack's
        // reference to it) stays valid.
        await LoadSessionViewModelAsync();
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
    /// If the page shows no content, dismissing the report navigates back.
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
            var hasContent = viewModel.HasContent;
            if (await PageLoadFailure.ReportSessionLoadAsync(exception, hasContent))
            {
                await LoadSessionViewModelAsync();
                return;
            }
            if (!hasContent && _isNavigatedTo)
            {
                MainWindowViewModel.NavigateBack();
            }
        }
    }
}
