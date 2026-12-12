using System.Text.Json;
using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Network.Track;
using LiteFM;
using LiteFM.Abstractions;
using LiteFM.Abstractions.ApiContracts;
using LiteFM.Api;

namespace Cirrus.Application.Services;

/// <summary>
/// Cross-platform Last.fm scrobbling and session service.
/// </summary>
internal sealed class LastFmService : IScrobbleService
{
    private const string AuthBaseUrl = "https://www.last.fm/api/auth/";
    private const string ApiKeyConfigKey = "LastFm:ApiKey";
    private const string ApiSecretConfigKey = "LastFm:ApiSecret";

    private readonly Lock _stateLock = new();
    private readonly UserPreferenceService _userPreferenceService;
    private readonly LastFMOptions _options;
    private readonly LastFMClient? _client;

    private LastFMSession? _session;
    private LastFMUser? _currentUser;

    public LastFMSession? Session
    {
        get
        {
            lock (_stateLock)
            {
                return _session;
            }
        }
    }

    public LastFMUser? CurrentUser
    {
        get
        {
            lock (_stateLock)
            {
                return _currentUser;
            }
        }
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_options.ApiKey) && !string.IsNullOrWhiteSpace(_options.ApiSecret);

    public bool IsAuthenticated => Session is { HasLogined: true };

    public event EventHandler? SessionChanged;

    public LastFmService(
        UserPreferenceService userPreferenceService,
        IConfigurationService? configurationService = null
    )
    {
        _userPreferenceService = userPreferenceService;

        var configuration = configurationService?.GetConfiguration();
        _options = new LastFMOptions
        {
            ApiKey = configuration?[ApiKeyConfigKey] ?? string.Empty,
            ApiSecret = configuration?[ApiSecretConfigKey] ?? string.Empty
        };
        _client = IsConfigured ? new LastFMClient(_options) : null;

        RestoreSession();
    }

    public Uri? GetAuthenticationUri(string? callbackUrl = null)
    {
        if (!IsConfigured) return null;

        var url = $"{AuthBaseUrl}?api_key={Uri.EscapeDataString(_options.ApiKey)}";
        if (!string.IsNullOrWhiteSpace(callbackUrl))
        {
            url += $"&cb={Uri.EscapeDataString(callbackUrl)}";
        }
        return new Uri(url);
    }

    public async Task<bool> AuthenticateAsync(string token, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_client is null || string.IsNullOrWhiteSpace(token)) return false;

        var request = new GetSessionRequest
        {
            Token = token
        };
        var result = await _client.RequestAsync(LastFMApi.GetSessionApi, request).ConfigureAwait(false);
        if (!result.IsSuccess || result.Response?.Session is not { HasLogined: true } session)
        {
            return false;
        }

        lock (_stateLock)
        {
            _session = session;
            _currentUser = null;
        }

        _userPreferenceService.Account.LastFmSessionJson =
            JsonSerializer.Serialize(session, LastFMJsonDefaultContext.Default.LastFMSession);
        SessionChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public async Task<LastFMUser?> GetUserInfoAsync(string? username = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_client is null) return null;

        var session = Session;
        var targetUser = string.IsNullOrWhiteSpace(username) ? session?.Name : username;
        if (string.IsNullOrWhiteSpace(targetUser)) return null;

        var request = new GetUserInfoRequest
        {
            User = targetUser
        };
        var result = session is { HasLogined: true }
            ? await _client.RequestAsync(LastFMApi.GetUserInfoApi, request, session).ConfigureAwait(false)
            : await _client.RequestAsync(LastFMApi.GetUserInfoApi, request).ConfigureAwait(false);

        if (!result.IsSuccess || result.Response?.User is not { } user)
        {
            return null;
        }

        var updatedCurrentUser = false;
        lock (_stateLock)
        {
            if (_session is { HasLogined: true } activeSession &&
                (string.IsNullOrWhiteSpace(username) ||
                 string.Equals(username, activeSession.Name, StringComparison.OrdinalIgnoreCase)))
            {
                _currentUser = user;
                updatedCurrentUser = true;
            }
        }

        if (updatedCurrentUser)
        {
            SessionChanged?.Invoke(this, EventArgs.Empty);
        }

        return user;
    }

    public void LogOut()
    {
        bool hadState;
        lock (_stateLock)
        {
            hadState = _session is not null || _currentUser is not null;
            _session = null;
            _currentUser = null;
        }

        _userPreferenceService.Account.LastFmSessionJson = null;
        if (hadState)
        {
            SessionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task RefreshStatusAsync(TrackBrief track, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_client is null || Session is not { HasLogined: true } session) return;

        var request = new UpdateNowPlayingRequest
        {
            Track = track.Title,
            Artist = track.Artist,
            Album = track.Album
        };
        await _client.RequestAsync(LastFMApi.UpdateNowPlayingApi, request, session).ConfigureAwait(false);
    }

    public async Task ScrobbleAsync(TrackBrief track, DateTimeOffset startedAt, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_client is null || Session is not { HasLogined: true } session) return;

        var request = new ScrobbleRequest
        {
            Track = track.Title,
            Artist = track.Artist,
            Album = track.Album,
            TimeStamp = (uint)Math.Max(0, startedAt.ToUnixTimeSeconds())
        };
        await _client.RequestAsync(LastFMApi.ScrobbleApi, request, session).ConfigureAwait(false);
    }

    private void RestoreSession()
    {
        var sessionJson = _userPreferenceService.Account.LastFmSessionJson;
        if (string.IsNullOrWhiteSpace(sessionJson)) return;

        try
        {
            var session = JsonSerializer.Deserialize(sessionJson, LastFMJsonDefaultContext.Default.LastFMSession);
            if (session is { HasLogined: true })
            {
                lock (_stateLock)
                {
                    _session = session;
                }
            }
        }
        catch (JsonException)
        {
            _userPreferenceService.Account.LastFmSessionJson = null;
        }
    }
}
