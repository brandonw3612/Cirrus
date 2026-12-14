using System.Text.Json.Nodes;
using Cirrus.Application.Snapshots;
using Cirrus.Base.Services.Abstract;
using Cirrus.Models.Shared.User;
using Cirrus.Network;

namespace Cirrus.Application.Controllers;

/// <summary>
/// Manages the active user's credentials, authentication state and membership capabilities.
/// </summary>
/// <remarks>
/// State is published as immutable <see cref="AccountSnapshot"/> instances through <see cref="SnapshotChanged"/>,
/// which may be raised on any thread. UI layers are expected to marshal to their own UI thread.
/// </remarks>
public sealed class AccountController
{
    public static AccountController Current => field ??= new();

    private readonly Lock _stateLock;
    private AccountSnapshot _snapshot;
    private CancellationTokenSource? _reloadCts;

    /// <summary>
    /// Incremented by every operation that replaces the account state, so that results of
    /// superseded operations (for example a reload overtaken by a logout) are discarded.
    /// </summary>
    private int _generation;

    private AccountController()
    {
        _stateLock = new Lock();
        _snapshot = AccountSnapshot.Create(null, MembershipType.None, isLoading: false);
    }

    /// <summary>
    /// Gets the latest account snapshot.
    /// </summary>
    public AccountSnapshot Snapshot
    {
        get
        {
            lock (_stateLock)
            {
                return _snapshot;
            }
        }
    }

    /// <summary>
    /// Gets the signed-in user's profile, or <see langword="null"/> when signed out.
    /// </summary>
    public UserProfile? CurrentUser => Snapshot.User;

    public bool IsLoggedIn => CurrentUser is not null;

    /// <summary>
    /// Raised whenever a new account snapshot is published. May be raised on any thread.
    /// </summary>
    public event EventHandler<AccountSnapshot>? SnapshotChanged;

    /// <summary>
    /// Restores the last cached account snapshot from local storage if credentials are present
    /// and no account operation has run yet.
    /// </summary>
    public async Task<AccountSnapshot> RestoreCachedSessionAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        int generation;
        lock (_stateLock)
        {
            if (_generation != 0 || _snapshot.User is not null)
            {
                return _snapshot;
            }
            generation = _generation;
        }

        if (!HasLocalCredentials() || ICacheService.GetService() is not { } cacheService)
        {
            return Snapshot;
        }

        try
        {
            var cachedProfile = await cacheService.GetPersonalProfileAsync(cancellationToken).ConfigureAwait(false);
            if (cachedProfile is null)
            {
                return Snapshot;
            }

            var cachedMembership = await cacheService
                .GetPersonalMembershipAsync(cancellationToken)
                .ConfigureAwait(false) ?? MembershipType.None;

            TryPublish(generation, AccountSnapshot.Create(cachedProfile, cachedMembership, isLoading: false));
            return Snapshot;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Cache failure should never block startup; the subsequent ReloadAsync will fetch fresh state.
            return Snapshot;
        }
    }

    public void ClearCredentials()
    {
        var generation = BeginExclusiveOperation();
        Client.Cookies = new();
        Client.UserCredentials = new();
        TryPublish(generation, AccountSnapshot.Create(null, MembershipType.None, isLoading: false));
        _ = TryClearCachedAccountAsync(generation, CancellationToken.None);
    }

    /// <summary>
    /// Applies the given credentials to the client and returns the profile they authenticate as.
    /// </summary>
    /// <remarks>
    /// This does not change <see cref="Snapshot"/>: call <see cref="ReloadAsync"/> to commit the login,
    /// or <see cref="LogOutAsync"/> to discard it.
    /// </remarks>
    public async Task<UserProfile?> VerifyCredentialsAsync(
        JsonObject credentials,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(credentials);
        cancellationToken.ThrowIfCancellationRequested();

        Client.UserCredentials = credentials;
        var response = await Client.Account.GetCurrentUserAsync().ConfigureAwait(false);
        return response.Profile;
    }

    /// <inheritdoc cref="VerifyCredentialsAsync"/>
    public Task<UserProfile?> VerifyCredentialsJsonAsync(
        string credentialsJson,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(credentialsJson) ||
            JsonNode.Parse(credentialsJson) is not JsonObject jsonObj)
        {
            return Task.FromResult<UserProfile?>(null);
        }
        return VerifyCredentialsAsync(jsonObj, cancellationToken);
    }

    /// <summary>
    /// Refreshes the login status and membership of the current credentials, superseding any in-flight reload.
    /// </summary>
    public async Task<AccountSnapshot> ReloadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        CancellationTokenSource? previousCts;
        var reloadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        int generation;
        AccountSnapshot initial;
        lock (_stateLock)
        {
            previousCts = _reloadCts;
            _reloadCts = reloadCts;
            generation = ++_generation;
            initial = _snapshot;
        }
        CancelSafely(previousCts);
        TryPublish(generation, initial with { IsLoading = true });

        var token = reloadCts.Token;
        try
        {
            var loginStatus = await Client.Authentication.GetLoginStatusAsync().ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            if (loginStatus is not { IsLoggedIn: true, Profile: { } user })
            {
                await TryClearCachedAccountAsync(generation, token).ConfigureAwait(false);
                TryPublish(generation, AccountSnapshot.Create(null, MembershipType.None, isLoading: false));
                return Snapshot;
            }

            // Keep the known membership while refreshing the same user, so capabilities don't flicker.
            var knownMembership = initial.User?.UserId == user.UserId
                ? initial.MembershipType
                : MembershipType.None;
            TryPublish(generation, AccountSnapshot.Create(user, knownMembership, isLoading: true));
            await TrySaveCachedProfileAsync(generation, user, token).ConfigureAwait(false);

            var membership = await FetchMembershipAsync(user.UserId, knownMembership).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            await TrySaveCachedMembershipAsync(generation, membership, token).ConfigureAwait(false);
            TryPublish(generation, AccountSnapshot.Create(user, membership, isLoading: false));
            return Snapshot;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Cancelled by the caller: settle the loading flag. Superseded: the newer operation owns the state.
            TryPublishCurrent(generation, isLoading: false);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            return Snapshot;
        }
        catch
        {
            TryPublishCurrent(generation, isLoading: false);
            throw;
        }
        finally
        {
            lock (_stateLock)
            {
                if (ReferenceEquals(_reloadCts, reloadCts))
                {
                    _reloadCts = null;
                }
            }
            reloadCts.Dispose();
        }
    }

    public async Task LogOutAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        BeginExclusiveOperation();
        try
        {
            await Client.Authentication.LogOutAsync().ConfigureAwait(false);
        }
        catch
        {
            // Ignore remote logout errors.
        }
        Client.Cookies = new();
        Client.UserCredentials = new();
        // Claim a fresh generation so logging out also wins over reloads started in the meantime.
        var generation = BeginExclusiveOperation();
        await TryClearCachedAccountAsync(generation, CancellationToken.None).ConfigureAwait(false);
        TryPublish(generation, AccountSnapshot.Create(null, MembershipType.None, isLoading: false));
    }

    private static bool HasLocalCredentials()
    {
        try
        {
            return Client.Cookies.Count > 0 || Client.UserCredentials.Count > 0;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static async Task<MembershipType> FetchMembershipAsync(ulong userId, MembershipType fallback)
    {
        try
        {
            var response = await Client.User.GetMembershipStatusAsync(userId).ConfigureAwait(false);
            return response.MembershipType;
        }
        catch
        {
            // Membership only gates optional features; keep what we knew rather than failing the reload.
            return fallback;
        }
    }

    private async Task TrySaveCachedProfileAsync(int generation, UserProfile profile, CancellationToken cancellationToken)
    {
        if (!IsCurrentGeneration(generation) || ICacheService.GetService() is not { } cacheService)
        {
            return;
        }
        try
        {
            await cacheService.SavePersonalProfileAsync(profile, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Ignore local cache write errors.
        }
    }

    private async Task TrySaveCachedMembershipAsync(int generation, MembershipType membershipType, CancellationToken cancellationToken)
    {
        if (!IsCurrentGeneration(generation) || ICacheService.GetService() is not { } cacheService)
        {
            return;
        }
        try
        {
            await cacheService.SavePersonalMembershipAsync(membershipType, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Ignore local cache write errors.
        }
    }

    private async Task TryClearCachedAccountAsync(int generation, CancellationToken cancellationToken)
    {
        if (!IsCurrentGeneration(generation) || ICacheService.GetService() is not { } cacheService)
        {
            return;
        }
        try
        {
            await cacheService.ClearPersonalAccountAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Ignore local cache clear errors.
        }
    }

    private bool IsCurrentGeneration(int generation)
    {
        lock (_stateLock)
        {
            return generation == _generation;
        }
    }

    /// <summary>
    /// Cancels any in-flight reload and claims a new generation.
    /// </summary>
    private int BeginExclusiveOperation()
    {
        CancellationTokenSource? previousCts;
        int generation;
        lock (_stateLock)
        {
            previousCts = _reloadCts;
            _reloadCts = null;
            generation = ++_generation;
        }
        CancelSafely(previousCts);
        return generation;
    }

    private void TryPublishCurrent(int generation, bool isLoading)
    {
        AccountSnapshot current;
        lock (_stateLock)
        {
            current = _snapshot;
        }
        TryPublish(generation, current with { IsLoading = isLoading });
    }

    /// <summary>
    /// Publishes <paramref name="snapshot"/> if <paramref name="generation"/> is still current and the state changed.
    /// </summary>
    private void TryPublish(int generation, AccountSnapshot snapshot)
    {
        lock (_stateLock)
        {
            if (generation != _generation || _snapshot.Equals(snapshot))
            {
                return;
            }
            _snapshot = snapshot;
        }
        SnapshotChanged?.Invoke(this, snapshot);
    }

    private static void CancelSafely(CancellationTokenSource? cts)
    {
        if (cts is null)
        {
            return;
        }
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The operation already completed and disposed its token source.
        }
    }
}
