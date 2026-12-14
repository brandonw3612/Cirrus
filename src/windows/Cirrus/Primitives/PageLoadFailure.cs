using Cirrus.Application.Exceptions;
using Cirrus.Base.Primitives;
using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;
using Cirrus.Views;
using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.Primitives;

/// <summary>
/// Error reporting shared by the view base classes when a page fails to load.
/// </summary>
internal static class PageLoadFailure
{
    /// <summary>
    /// Tells the user that loading a session-backed page failed.
    /// </summary>
    /// <param name="exception">The exception the load threw.</param>
    /// <param name="hasContent">
    /// Whether the page already shows content. If it does the user can stay on it;
    /// otherwise the dismiss button reads "navigate back".
    /// </param>
    /// <returns>Whether the user asked to reload the page.</returns>
    public static async Task<bool> ReportSessionLoadAsync(Exception exception, bool hasContent)
    {
        var window = MainWindow.Current!;
        var title = "MessageBoxes/Error/Title".GetLocalized() ?? "{InvalidResource}";
        var dismissText = (hasContent ? "Controls/Buttons/OK/Content" : "Controls/Buttons/NavigateBack/Content")
            .GetLocalized() ?? "{InvalidResource}";

        switch (exception)
        {
            case PageContentNotFoundException:
                await window.DialogController.ShowMessageBoxAsync(
                    title,
                    "MessageBoxes/PageContentNotFound/Content".GetLocalized() ?? "{InvalidResource}",
                    dismissText
                );
                return false;
            case ILoggableException loggableException:
                await LogAsync(loggableException);
                await window.DialogController.ShowMessageBoxAsync(
                    title,
                    "MessageBoxes/PageLoadUnsolvableIssue/Content".GetLocalized() ?? "{InvalidResource}",
                    dismissText
                );
                return false;
            default:
                var result = await window.DialogController.ShowMessageBoxAsync(
                    title,
                    string.Format(
                        "MessageBoxes/PageLoadNetworkIssue/Content/Format".GetLocalized() ?? "{InvalidResource}",
                        exception.Message
                    ),
                    "Controls/Buttons/Reload/Content".GetLocalized() ?? "{InvalidResource}",
                    dismissText
                );
                return result is ContentDialogResult.Primary;
        }
    }

    /// <summary>
    /// Sends the exception to the event log if the user allows diagnostics data.
    /// </summary>
    public static async Task LogAsync(ILoggableException loggableException)
    {
        if (UserPreferenceService.GetService() is { General.SendDiagnosticsData: true } &&
            IEventLogService.GetService() is { } eventLogService)
        {
            var log = loggableException.GenerateLog();
            await eventLogService.LogErrorAsync(log.Exception, log.Properties);
        }
    }
}
