using Cirrus.Application.Services;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;

namespace Cirrus.Application.Controllers;

/// <summary>
/// Application-layer controller that observes <see cref="LastFmService"/>
/// and exposes an FFI-friendly Last.fm connection state and authentication workflow.
/// </summary>
public sealed class LastFmController
{
    private static readonly Lock InstanceLock = new();

    public static string DefaultCallbackUrl => "http://localhost/lastfm-callback";

    public static LastFmController Current
    {
        get
        {
            lock (InstanceLock)
            {
                field ??= new LastFmController();
                field.EnsureAttached();
                return field;
            }
        }
    }

    private readonly Lock _stateLock = new();

    private LastFmService? _lastFmService;
    private LastFmStateSnapshot _state;
    private bool _isAuthenticating;

    private LastFmController()
    {
        _state = BuildEmptyState();
        EnsureAttached();
    }

    /// <summary>
    /// Gets the latest Last.fm connection state snapshot.
    /// </summary>
    public LastFmStateSnapshot State
    {
        get
        {
            EnsureAttached();
            lock (_stateLock)
            {
                return _state;
            }
        }
    }

    /// <summary>
    /// Raised when the Last.fm configuration, authentication, or account state changes.
    /// </summary>
    public event EventHandler<LastFmStateSnapshot>? StateChanged;

    /// <summary>
    /// Returns the Last.fm OAuth authorization URL for the given callback URL,
    /// or <see langword="null"/> if the service is unavailable or unconfigured.
    /// </summary>
    public string? GetAuthenticationUrl(string? callbackUrl = null)
    {
        var service = GetLastFmService();
        var effectiveCallback = string.IsNullOrWhiteSpace(callbackUrl) ? DefaultCallbackUrl : callbackUrl;
        return service?.GetAuthenticationUri(effectiveCallback)?.AbsoluteUri;
    }

    /// <summary>
    /// Checks whether the given navigation URL matches the expected OAuth callback URL prefix.
    /// </summary>
    public static bool IsCallbackUrl(string? url, string? expectedCallbackUrl = null)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        var prefix = string.IsNullOrWhiteSpace(expectedCallbackUrl) ? DefaultCallbackUrl : expectedCallbackUrl;
        return url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Extracts the Last.fm OAuth <c>token</c> query parameter from a callback URL.
    /// </summary>
    public static string? ExtractTokenFromCallbackUrl(string? callbackUrl)
    {
        if (string.IsNullOrWhiteSpace(callbackUrl)) return null;
        if (!Uri.TryCreate(callbackUrl, UriKind.Absolute, out var uri)) return null;

        var query = uri.Query.TrimStart('?');
        if (string.IsNullOrWhiteSpace(query)) return null;

        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length == 2 && string.Equals(kv[0], "token", StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(kv[1]);
            }
        }

        return null;
    }

    /// <summary>
    /// Completes Last.fm authentication using the redirected callback URL containing a <c>token</c> query parameter.
    /// </summary>
    public Task<bool> CompleteAuthenticationFromCallbackAsync(
        string callbackUrl,
        CancellationToken cancellationToken = default
    )
    {
        var token = ExtractTokenFromCallbackUrl(callbackUrl);
        if (string.IsNullOrWhiteSpace(token))
        {
            return Task.FromResult(false);
        }

        return AuthenticateWithTokenAsync(token, cancellationToken);
    }

    /// <summary>
    /// Exchanges a Last.fm OAuth token for a persistent session and fetches the connected user's profile.
    /// </summary>
    public async Task<bool> AuthenticateWithTokenAsync(
        string token,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var service = GetLastFmService();
        if (service is null || !service.IsConfigured || string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        lock (_stateLock)
        {
            if (_isAuthenticating) return false;
            _isAuthenticating = true;
        }

        PublishState();

        try
        {
            var succeeded = await service.AuthenticateAsync(token, cancellationToken).ConfigureAwait(false);
            if (succeeded)
            {
                try
                {
                    await service.GetUserInfoAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    // Non-critical user profile lookup: keep the established session.
                }
            }

            return succeeded;
        }
        finally
        {
            lock (_stateLock)
            {
                _isAuthenticating = false;
            }

            PublishState();
        }
    }

    /// <summary>
    /// Refreshes profile information for the currently connected Last.fm account.
    /// </summary>
    public async Task<bool> RefreshUserInfoAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var service = GetLastFmService();
        if (service is null || !service.IsAuthenticated)
        {
            return false;
        }

        var user = await service.GetUserInfoAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        return user is not null;
    }

    /// <summary>
    /// Disconnects the current Last.fm account and clears the stored session.
    /// </summary>
    public void LogOut()
    {
        var service = GetLastFmService();
        if (service is null) return;

        service.LogOut();
        PublishState();
    }

    private LastFmService? GetLastFmService()
    {
        EnsureAttached();
        lock (_stateLock)
        {
            return _lastFmService;
        }
    }

    private void EnsureAttached()
    {
        bool newlyAttached;
        lock (_stateLock)
        {
            if (_lastFmService is not null) return;

            var service = ServicesProvider.GetService<LastFmService>() ??
                          ServicesProvider.GetServices<IScrobbleService>()
                              .OfType<LastFmService>()
                              .SingleOrDefault();
            if (service is null) return;

            _lastFmService = service;
            service.SessionChanged += OnSessionChanged;
            newlyAttached = true;
        }

        if (newlyAttached)
        {
            PublishState();
        }
    }

    private void OnSessionChanged(object? sender, EventArgs e) => PublishState();

    private void PublishState()
    {
        LastFmStateSnapshot snapshot;
        bool changed;
        lock (_stateLock)
        {
            snapshot = BuildStateLocked();
            changed = !EqualityComparer<LastFmStateSnapshot>.Default.Equals(_state, snapshot);
            _state = snapshot;
        }

        if (changed)
        {
            StateChanged?.Invoke(this, snapshot);
        }
    }

    private LastFmStateSnapshot BuildStateLocked()
    {
        var service = _lastFmService;
        return new LastFmStateSnapshot(
            IsAvailable: service is not null,
            IsConfigured: service?.IsConfigured ?? false,
            IsAuthenticated: service?.IsAuthenticated ?? false,
            IsAuthenticating: _isAuthenticating,
            Username: service?.Session?.Name
        );
    }

    private static LastFmStateSnapshot BuildEmptyState() => new(
        IsAvailable: false,
        IsConfigured: false,
        IsAuthenticated: false,
        IsAuthenticating: false,
        Username: null
    );
}
