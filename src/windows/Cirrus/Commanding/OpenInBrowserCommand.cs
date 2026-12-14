using Windows.System;
using Cirrus.Commanding.Primitives;
using Cirrus.Models.Abstract.Primitives;
using CommunityToolkit.Mvvm.Input;

namespace Cirrus.Commanding;

/// <summary>
/// Opens the web page of an <see cref="ISharable"/> in the default browser.
/// </summary>
public sealed partial class OpenInBrowserCommand : CommandWrapper
{
    private static OpenInBrowserCommand? _instance;
    public static OpenInBrowserCommand Instance => _instance ??= new();

    public OpenInBrowserCommand()
    {
        InnerCommand = new AsyncRelayCommand<ISharable>(static async sharable =>
        {
            if (sharable is null) return;
            await Launcher.LaunchUriAsync(new Uri(CopyLinkCommand.GetLink(sharable)));
        });
    }
}
