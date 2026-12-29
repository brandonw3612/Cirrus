using System.Diagnostics;
using Cirrus.Application.Controllers;
using Cirrus.Primitives;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.WinUI;
using Copycat;

namespace Cirrus.ViewModels;

public partial class ProxyLoginDialogContentViewModel : ViewModel
{
    public string Host => "127.0.0.1";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PortDisplay))]
    [NotifyPropertyChangedFor(nameof(HasPort))]
    public partial int? Port { get; set; }

    public string PortDisplay => Port?.ToString() ?? "—";

    public bool HasPort => Port is > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    [NotifyPropertyChangedFor(nameof(CanFinish))]
    public partial string State { get; set; } = "Preparing";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFinish))]
    [NotifyPropertyChangedFor(nameof(CanCancel))]
    public partial bool IsWorkingOnAction { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTrustButton))]
    public partial bool IsCertificateTrusted { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTrustButton))]
    public partial bool IsTrustingCertificate { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCertificateHint))]
    public partial string? CertificateHintMessage { get; set; }

    [ObservableProperty]
    public partial string UserNickname { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? UserAvatarUrl { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasErrorDetail))]
    public partial string? ErrorMessage { get; set; }

    public bool IsReady => State == "Ready";
    public bool CanFinish => IsReady && !IsWorkingOnAction;
    public bool CanCancel => !IsWorkingOnAction;
    public bool ShowTrustButton => !IsCertificateTrusted && !IsTrustingCertificate;
    public bool HasCertificateHint => !string.IsNullOrEmpty(CertificateHintMessage);
    public bool HasErrorDetail => !string.IsNullOrEmpty(ErrorMessage);

    private CopycatProxy? _proxy;
    private readonly SemaphoreSlim _verificationSemaphore = new(1, 1);
    private bool _hasStarted;
    private bool _isFinalizing;

    public override string ViewIdentifier => string.Empty;

    [RelayCommand]
    private async Task StartProxyAsync()
    {
        if (_hasStarted || _isFinalizing) return;
        _hasStarted = true;

        State = "Preparing";
        Port = null;
        ErrorMessage = null;
        CertificateHintMessage = null;

        try
        {
            AccountController.Current.ClearCredentials();
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            State = "Error";
            return;
        }

        var proxy = new CopycatProxy();
        _proxy = proxy;
        proxy.HeadersCaptured += ProxyOnHeadersCaptured;
        proxy.Error += ProxyOnError;

        try
        {
            var startedPort = await Task.Run(() => proxy.Start(preferredPort: 3612, autoTrustCertificate: false));

            if (_isFinalizing)
            {
                StopProxy();
                return;
            }

            Port = startedPort;
            IsCertificateTrusted = proxy.IsCertificateTrusted;
            State = "Capturing";
        }
        catch (Exception ex)
        {
            StopProxy();
            if (!_isFinalizing)
            {
                ErrorMessage = GetErrorMessage(ex);
                State = "Error";
            }
        }
    }

    [RelayCommand]
    private async Task TrustCertificateAsync()
    {
        if (_proxy is not { } proxy || IsTrustingCertificate) return;
        IsTrustingCertificate = true;
        CertificateHintMessage = null;
        try
        {
            await Task.Run(() => proxy.TrustRootCertificate());
            if (_isFinalizing) return;
            IsCertificateTrusted = true;
            CertificateHintMessage = null;
        }
        catch (Exception ex)
        {
            if (_isFinalizing) return;
            var certPath = proxy.CaCertificatePath;
            if (File.Exists(certPath))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = certPath,
                        UseShellExecute = true
                    });
                }
                catch
                {
                    RevealCertificateInExplorer();
                }

                CertificateHintMessage = "Dialogs/ProxyLoginDialog/CertificateHint".GetLocalized()
                    ?? "Opened CA certificate. Install it into Trusted Root Certification Authorities.";
            }
            else
            {
                CertificateHintMessage = GetErrorMessage(ex);
            }
        }
        finally
        {
            IsTrustingCertificate = false;
        }
    }

    [RelayCommand]
    private void RevealCertificateInExplorer()
    {
        var certPath = _proxy?.CaCertificatePath;
        if (string.IsNullOrEmpty(certPath) || !File.Exists(certPath)) return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{certPath}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore shell launch errors.
        }
    }

    private void ProxyOnError(object? sender, Exception ex)
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (IsReady || _isFinalizing) return;
            ErrorMessage = GetErrorMessage(ex);
            State = "Error";
        });
        if (_proxy is null) return;
        _proxy.Error -= ProxyOnError;
    }

    private async void ProxyOnHeadersCaptured(object? sender, HeadersCapturedEventArgs e)
    {
        if (_proxy is null || IsReady || _isFinalizing) return;
        if (!await _verificationSemaphore.WaitAsync(0)) return;
        try
        {
            if (IsReady || _isFinalizing) return;

            DispatcherQueue?.TryEnqueue(() =>
            {
                if (!IsReady && !_isFinalizing)
                {
                    State = "Verifying";
                }
            });

            if (await AccountController.Current.VerifyCredentialsAsync(e.Headers) is not { } profile)
            {
                DispatcherQueue?.TryEnqueue(() =>
                {
                    if (!IsReady && !_isFinalizing)
                    {
                        State = "Capturing";
                    }
                });
                return;
            }

            if (_proxy is { } activeProxy)
            {
                activeProxy.HeadersCaptured -= ProxyOnHeadersCaptured;
                activeProxy.Error -= ProxyOnError;
            }

            DispatcherQueue?.TryEnqueue(() =>
            {
                UserNickname = profile.Nickname;
                UserAvatarUrl = profile.AvatarImageUrl;
                State = "Ready";
            });
        }
        catch (Exception ex)
        {
            if (_proxy is { } activeProxy)
            {
                activeProxy.HeadersCaptured -= ProxyOnHeadersCaptured;
                activeProxy.Error -= ProxyOnError;
            }

            DispatcherQueue?.TryEnqueue(() =>
            {
                if (!_isFinalizing)
                {
                    ErrorMessage = ex.Message;
                    State = "Error";
                }
            });
        }
        finally
        {
            _verificationSemaphore.Release();
        }
    }

    public async Task Complete()
    {
        if (_isFinalizing) return;
        _isFinalizing = true;
        IsWorkingOnAction = true;
        try
        {
            StopProxy();
            await AccountController.Current.ReloadAsync();
        }
        finally
        {
            IsWorkingOnAction = false;
        }
    }

    public async Task Cancel()
    {
        if (_isFinalizing) return;
        _isFinalizing = true;
        IsWorkingOnAction = true;
        try
        {
            StopProxy();
            await AccountController.Current.LogOutAsync();
        }
        finally
        {
            IsWorkingOnAction = false;
        }
    }

    public void Cleanup()
    {
        _isFinalizing = true;
        StopProxy();
    }

    public override Task LoadDataAsync()
    {
        return Task.CompletedTask;
    }

    private void StopProxy()
    {
        var proxy = _proxy;
        _proxy = null;
        if (proxy is null) return;

        proxy.HeadersCaptured -= ProxyOnHeadersCaptured;
        proxy.Error -= ProxyOnError;
        proxy.Dispose();
    }

    private static string GetErrorMessage(Exception ex)
    {
        return ex is AggregateException aggregate
            ? aggregate.Flatten().InnerException?.Message ?? aggregate.Message
            : ex.Message;
    }
}
