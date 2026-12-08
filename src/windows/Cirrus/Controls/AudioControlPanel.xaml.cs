using System.Numerics;
using Windows.Foundation;
using Cirrus.Extensions;
using Cirrus.ViewModels;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace Cirrus.Controls;

public sealed partial class AudioControlPanel
{
    private static readonly DependencyProperty AttachedFlyoutCacheProperty =
        DependencyProperty.RegisterAttached(
            "AttachedFlyoutCache",
            typeof(Flyout),
            typeof(AudioControlPanel),
            new PropertyMetadata(null)
        );

    private FrameworkElement? _currentAnchor;

    public AudioControlPanelViewModel ViewModel => AudioControlPanelViewModel.Current;

    public AudioControlPanel()
    {
        InitializeComponent();
        ElementCompositionPreview.SetIsTranslationEnabled(UpperSectionPanel, true);
    }

    /// <summary>
    /// Opens (or reuses) a bottom-right anchored <see cref="Flyout"/> containing an
    /// <see cref="AudioControlPanel"/> whose bottom-right mute button aligns pixel-for-pixel
    /// with <paramref name="anchor"/> and smoothly expands upward and leftward from it.
    /// </summary>
    public static void ShowExpandingFrom(FrameworkElement anchor)
    {
        Flyout flyout;
        AudioControlPanel panel;

        if (anchor.GetValue(AttachedFlyoutCacheProperty) is Flyout cachedFlyout &&
            cachedFlyout.Content is AudioControlPanel cachedPanel)
        {
            flyout = cachedFlyout;
            panel = cachedPanel;
        }
        else
        {
            panel = new AudioControlPanel();
            flyout = new Flyout
            {
                AreOpenCloseAnimationsEnabled = false,
                ShouldConstrainToRootBounds = true,
                Content = panel
            };

            if (Application.Current.Resources.TryGetValue("TransparentFlyoutPresenterStyle", out var styleObj) &&
                styleObj is Style presenterStyle)
            {
                flyout.FlyoutPresenterStyle = presenterStyle;
            }

            flyout.Opening += (_, _) => panel.OnFlyoutOpening();
            flyout.Opened += (_, _) => panel.OnFlyoutOpened();
            anchor.SetValue(AttachedFlyoutCacheProperty, flyout);
        }

        panel.ConfigureForAnchor(anchor);

        var rightInset = panel.RootBorder.Padding.Right + panel.RootBorder.BorderThickness.Right;
        var bottomInset = panel.RootBorder.Padding.Bottom + panel.RootBorder.BorderThickness.Bottom;

        flyout.ShowAt(anchor, new FlyoutShowOptions
        {
            Placement = FlyoutPlacementMode.TopEdgeAlignedRight,
            Position = new Point(anchor.ActualWidth + rightInset, anchor.ActualHeight + bottomInset),
            ShowMode = FlyoutShowMode.Standard
        });
    }

    private void ConfigureForAnchor(FrameworkElement anchor)
    {
        _currentAnchor = anchor;

        if (anchor.ActualWidth > 0 && anchor.ActualHeight > 0)
        {
            MuteButton.Width = anchor.ActualWidth;
            MuteButton.Height = anchor.ActualHeight;
        }

        var iconSize = anchor.ActualHeight >= 40d ? 20d : 16d;
        SpeakerMuteIcon.FontSize = iconSize;
        Speaker0Icon.FontSize = iconSize;
        Speaker1Icon.FontSize = iconSize;
        Speaker2Icon.FontSize = iconSize;
    }

    private void OnFlyoutOpening()
    {
        ViewModel.RefreshAudioOutputDevices();
        // Keep invisible until Opened aligns the popup pixel-perfectly over the anchor button.
        RootBorder.GetVisual().Opacity = 0f;
    }

    private void OnFlyoutOpened()
    {
        AlignPopupToAnchor();
        PlayExpandAnimation();
    }

    private void AlignPopupToAnchor()
    {
        if (_currentAnchor is not { XamlRoot: { } xamlRoot } anchor) return;

        UpdateLayout();

        var hostPopup = VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot)
            .FirstOrDefault(p => p.Child is FlyoutPresenter presenter && ReferenceEquals(presenter.Content, this));
        if (hostPopup is null) return;

        var anchorTopLeft = anchor.TransformToVisual(null).TransformPoint(new Point(0, 0));
        var innerTopLeft = MuteButton.TransformToVisual(null).TransformPoint(new Point(0, 0));

        var dx = anchorTopLeft.X - innerTopLeft.X;
        var dy = anchorTopLeft.Y - innerTopLeft.Y;

        var rootSize = xamlRoot.Size;
        var panelWidth = RootBorder.ActualWidth;
        var panelHeight = RootBorder.ActualHeight;

        var targetX = hostPopup.HorizontalOffset + dx;
        var targetY = hostPopup.VerticalOffset + dy;

        const double topLeftMargin = 8d;
        const double bottomRightMargin = 2d;
        if (panelWidth > 0 && rootSize.Width > panelWidth + topLeftMargin + bottomRightMargin)
        {
            targetX = Math.Clamp(targetX, topLeftMargin, rootSize.Width - panelWidth - bottomRightMargin);
        }

        if (panelHeight > 0 && rootSize.Height > panelHeight + topLeftMargin + bottomRightMargin)
        {
            targetY = Math.Clamp(targetY, topLeftMargin, rootSize.Height - panelHeight - bottomRightMargin);
        }

        hostPopup.HorizontalOffset = targetX;
        hostPopup.VerticalOffset = targetY;
    }

    private void PlayExpandAnimation()
    {
        var width = (float)RootBorder.ActualWidth;
        var height = (float)RootBorder.ActualHeight;
        if (width <= 0f || height <= 0f) return;

        var rootVisual = RootBorder.GetVisual();
        var upperVisual = UpperSectionPanel.GetVisual();
        var compositor = rootVisual.Compositor;

        // Anchor scale origin at the exact center of MuteButton so the panel blooms straight out of it.
        var buttonCenter = MuteButton.TransformToVisual(RootBorder)
            .TransformPoint(new Point(MuteButton.ActualWidth / 2d, MuteButton.ActualHeight / 2d));
        rootVisual.CenterPoint = new Vector3((float)buttonCenter.X, (float)buttonCenter.Y, 0f);

        rootVisual.StartAnimationGroup(compositor.BuildAnimationGroupWith(
            compositor.BuildSpringVector3Animation(
                initialValue: new Vector3(0.14f, 0.14f, 1f),
                finalValue: Vector3.One,
                period: TimeSpan.FromMilliseconds(46),
                dampingRatio: 0.84f,
                target: nameof(rootVisual.Scale)
            ),
            compositor.BuildScalarKeyFrameAnimation(
                initialValue: 0f,
                finalValue: 1f,
                duration: TimeSpan.FromMilliseconds(140),
                target: nameof(rootVisual.Opacity)
            )
        ));

        // Gently unfold the upper equalizer + device section as the card expands.
        upperVisual.StartAnimationGroup(compositor.BuildAnimationGroupWith(
            compositor.BuildScalarKeyFrameAnimation(
                initialValue: 0f,
                finalValue: 1f,
                duration: TimeSpan.FromMilliseconds(190),
                delay: TimeSpan.FromMilliseconds(50),
                target: nameof(upperVisual.Opacity)
            ),
            compositor.BuildScalarKeyFrameAnimation(
                initialValue: 12f,
                finalValue: 0f,
                duration: TimeSpan.FromMilliseconds(220),
                delay: TimeSpan.FromMilliseconds(35),
                target: "Translation.Y"
            )
        ));
    }
}
