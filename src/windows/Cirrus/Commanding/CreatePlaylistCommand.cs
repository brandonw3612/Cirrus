using Cirrus.Application.Controllers;
using Cirrus.Application.Models;
using Cirrus.Commanding.Primitives;
using Cirrus.Views;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cirrus.Commanding;

/// <summary>
/// Asks for a title and creates a playlist for the signed-in user.
/// </summary>
/// <remarks>
/// The parameter is the IDs of the tracks to add to the new playlist, from an "Add to playlist" menu,
/// or <see langword="null"/> from the sidebar, which opens the new, empty playlist instead.
/// </remarks>
public sealed partial class CreatePlaylistCommand : CommandWrapper
{
    public static CreatePlaylistCommand Instance => field ??= new();

    public CreatePlaylistCommand()
    {
        InnerCommand = new AsyncRelayCommand<IReadOnlyList<ulong>>(static async trackIds =>
        {
            if (WinApp.Current is not App || MainWindow.Current is not { } window) return;
            if (await ShowDialogAsync(window) is not { } created) return;
            if (trackIds is { Count: > 0 })
            {
                await AddToPlaylistCommand.AddTracksAsync(created, trackIds);
            }
            else
            {
                window.Navigate(typeof(PlaylistDetailView), created.PlaylistId);
            }
        });
    }

    /// <summary>
    /// Shows the dialog, which creates the playlist before it closes so that a failure can be retried in place.
    /// </summary>
    /// <returns>The created playlist, or <see langword="null"/> when the dialog was cancelled.</returns>
    private static async Task<PlaylistReference?> ShowDialogAsync(MainWindow window)
    {
        var titleBox = new TextBox
        {
            PlaceholderText = "Dialogs/CreatePlaylistDialog/TitlePlaceholder".GetLocalized()
        };
        var privateBox = new CheckBox
        {
            Content = "Dialogs/CreatePlaylistDialog/PrivateCheckBox/Content".GetLocalized()
        };
        var errorText = new TextBlock
        {
            Text = "Dialogs/CreatePlaylistDialog/Error/Text".GetLocalized(),
            Foreground = WinApp.Current.Resources.TryGetValue("SystemFillColorCriticalBrush", out var brush)
                ? brush as Brush
                : null,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed
        };
        var dialog = new ContentDialog
        {
            Title = "Dialogs/CreatePlaylistDialog/Title".GetLocalized(),
            Content = new StackPanel
            {
                Width = 320,
                Spacing = 8,
                Children = { titleBox, privateBox, errorText }
            },
            PrimaryButtonText = "Controls/Buttons/Create/Content".GetLocalized(),
            CloseButtonText = "Controls/Buttons/Cancel/Content".GetLocalized(),
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false
        };

        titleBox.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(titleBox.Text);
        dialog.Opened += (_, _) => titleBox.Focus(FocusState.Programmatic);

        PlaylistReference? created = null;
        dialog.PrimaryButtonClick += async (sender, args) =>
        {
            var deferral = args.GetDeferral();
            sender.IsPrimaryButtonEnabled = false;
            titleBox.IsEnabled = false;
            privateBox.IsEnabled = false;
            errorText.Visibility = Visibility.Collapsed;
            try
            {
                created = await LibraryController.Current.CreatePlaylistAsync(titleBox.Text, privateBox.IsChecked is true);
            }
            catch
            {
                created = null;
            }
            if (created is null)
            {
                // Keep the dialog open so the user can try again.
                args.Cancel = true;
                errorText.Visibility = Visibility.Visible;
                titleBox.IsEnabled = true;
                privateBox.IsEnabled = true;
                sender.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(titleBox.Text);
            }
            deferral.Complete();
        };

        await window.DialogController.ShowCustomContentDialogAsync(dialog);
        return created;
    }
}
