using System.Globalization;
using Cirrus.Behaviors;
using Cirrus.Commanding;
using Cirrus.Commanding.Primitives;
using Cirrus.Composition;
using Cirrus.Extensions;
using Cirrus.Primitives;
using Cirrus.ViewModels;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using CommunityToolkit.WinUI.Animations.Expressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Xaml.Interactivity;

namespace Cirrus.Views;

public abstract class ArtistDetailViewBase : View<ArtistDetailViewModel, ulong>;

public sealed partial class ArtistDetailView
{
    private bool _isHeaderCompact;
    private readonly DualStateBorderComposition _headerBorderComposition;
    
    public ArtistDetailView()
    {
        InitializeComponent();
        var compositor = this.GetVisual().Compositor;
        _headerBorderComposition = DualStateBorderComposition.CreateHeaderBar(compositor);
        HeaderBackgroundBorder.SetChildElementVisual(_headerBorderComposition.Visual);
        HeaderAvatarImage.Dimensions.AnimateDimensions(
            0f, 0f, ExpandedAvatarSize, ExpandedAvatarSize,
            1f, ExpandedAvatarSize / 2f,
            TimeSpan.FromMilliseconds(1), TimeSpan.Zero
        );
    }

    /// <summary>
    /// The avatar's size in the expanded header. It leaves room for the subtitle line under the artist's name.
    /// </summary>
    private const float ExpandedAvatarSize = 176f;

    /// <summary>
    /// Formats an album card's subtitle: the release year, or nothing when it is unknown.
    /// </summary>
    public static string FormatPublishYear(int publishYear) =>
        publishYear > 0 ? publishYear.ToString(CultureInfo.CurrentCulture) : string.Empty;

    protected override Task LoadVisualContentAsync()
    {
        (Resources["ShowTrackContextFlyoutCommand"] as ShowTrackContextFlyoutCommand)!.TrackList = ViewModel.TrackList;
        (Resources["PlayFromTrackListCommand"] as PlayFromTrackListCommand)!.TrackList = ViewModel.TrackList;
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void OnLoaded()
    {
        _headerBorderComposition.ForceApplyTheme(ActualTheme);

        var scrollViewerManipulationProps = RootScrollViewer.GetManipulationPropertySet();
        var scrollingProperties = scrollViewerManipulationProps.GetSpecializedReference<ManipulationPropertySetReferenceNode>();
        var progressNode = ExpressionFunctions.Clamp(scrollingProperties.Translation.Y, -264, 0);

        var headerVisual = ViewHeader.GetVisual();
        headerVisual.StartAnimation("Translation.Y", progressNode);

        Interaction.SetBehaviors(RootScrollViewer, [
            new ViewChangedEventTriggerBehavior
            {
                Actions =
                {
                    new InvokeCommandActionEx
                    {
                        Command = new RelayCommandEx<ScrollViewer, ScrollViewerViewChangedEventArgs>((sender, _) =>
                        {
                            if (sender is null) return;
                            UpdateHeaders(sender.VerticalOffset);
                        }) 
                    }
                }
            }
        ]);
        UpdateHeaders(0);
    }
    
    [RelayCommand]
    private void OnSizeChanged(SizeChangedEventArgs args)
    {
        if (args.NewSize.Width <= 0) return;
        _headerBorderComposition.CompactDimensions = new(
            8f, 8f,
            Math.Min(args.NewSize._width, 1000f) - 64f, 76f,
            1f, 8f
        );
        _headerBorderComposition.ExpandedDimensions = new(
            0f, 0f,
            args.NewSize._width - 32f, 272f,
            1f, 8f
        );
        ViewHeader.Width = _isHeaderCompact ? Math.Min(args.NewSize.Width, 1000d) - 64d : args.NewSize.Width - 32d;
    }
    
    private void UpdateHeaders(double offset)
    {
        var collapseHeader = offset >= 264;
        if (collapseHeader == _isHeaderCompact) return;
        VisualStateManager.GoToState(this, collapseHeader ? "Compact" : "Expanded", true);
        var coverImageSize = collapseHeader ? 50f : ExpandedAvatarSize;
        HeaderAvatarImage.Dimensions.AnimateDimensions(
            0f, 0f, coverImageSize, coverImageSize,
            1f, coverImageSize / 2f,
            TimeSpan.FromMilliseconds(400), TimeSpan.Zero
        );
        ViewHeader.Width = collapseHeader ? Math.Min(ActualWidth, 1000d) - 64d : ActualWidth - 32d;
        _headerBorderComposition.ToggleCompact(collapseHeader);
        _isHeaderCompact = collapseHeader;
    }
}
