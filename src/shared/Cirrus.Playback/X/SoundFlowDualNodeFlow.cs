namespace Cirrus.Playback.X;

/// <summary>
/// Thread-safe dual-slot audio node pipeline supporting preloading and crossfading
/// between a <c>Current</c> and <c>Next</c> audio node.
/// </summary>
/// <typeparam name="TTrackIdentifier">Non-nullable type of the track identifier.</typeparam>
internal sealed class SoundFlowDualNodeFlow<TTrackIdentifier>(
    Action<SoundFlowAudioNode<TTrackIdentifier>> attachAction,
    Action<SoundFlowAudioNode<TTrackIdentifier>> detachAction) : IDisposable
    where TTrackIdentifier : notnull
{
    private readonly SoundFlowAudioNode<TTrackIdentifier>?[] _nodes = new SoundFlowAudioNode<TTrackIdentifier>?[2];
    private readonly SemaphoreSlim _flowSemaphore = new(1, 1);
    private int _validNodeCount;
    private int _currentIndex;

    public (SoundFlowAudioNode<TTrackIdentifier>? Current, SoundFlowAudioNode<TTrackIdentifier>? Next) Nodes
    {
        get
        {
            _flowSemaphore.Wait();
            try
            {
                return (_nodes[_currentIndex], _nodes[1 - _currentIndex]);
            }
            finally
            {
                _flowSemaphore.Release();
            }
        }
    }

    public async Task EnterAsync(SoundFlowAudioNode<TTrackIdentifier> node, CancellationToken cancellationToken = default)
    {
        await _flowSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            switch (_validNodeCount)
            {
                case 0:
                    _nodes[_currentIndex] = node;
                    attachAction.Invoke(node);
                    _validNodeCount = 1;
                    break;
                case 1:
                    _nodes[1 - _currentIndex] = node;
                    attachAction.Invoke(node);
                    _validNodeCount = 2;
                    break;
                case 2:
                    if (_nodes[1 - _currentIndex] is { } existingNext)
                    {
                        detachAction.Invoke(existingNext);
                    }
                    _nodes[1 - _currentIndex] = node;
                    attachAction.Invoke(node);
                    break;
            }
        }
        finally
        {
            _flowSemaphore.Release();
        }
    }

    public async Task FlowAsync(CancellationToken cancellationToken = default)
    {
        await _flowSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            switch (_validNodeCount)
            {
                case 1:
                    if (_nodes[_currentIndex] is { } single)
                    {
                        detachAction.Invoke(single);
                    }
                    _nodes[_currentIndex] = null;
                    _validNodeCount = 0;
                    break;
                case 2:
                    if (_nodes[_currentIndex] is { } current)
                    {
                        detachAction.Invoke(current);
                    }
                    _nodes[_currentIndex] = null;
                    _currentIndex = 1 - _currentIndex;
                    _validNodeCount = 1;
                    break;
            }
        }
        finally
        {
            _flowSemaphore.Release();
        }
    }

    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        await _flowSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ResetCore();
        }
        finally
        {
            _flowSemaphore.Release();
        }
    }

    public void Reset()
    {
        _flowSemaphore.Wait();
        try
        {
            ResetCore();
        }
        finally
        {
            _flowSemaphore.Release();
        }
    }

    private void ResetCore()
    {
        if (_nodes[0] is { } node0) detachAction.Invoke(node0);
        if (_nodes[1] is { } node1) detachAction.Invoke(node1);
        _nodes[0] = _nodes[1] = null;
        _validNodeCount = 0;
        _currentIndex = 0;
    }

    public void Dispose()
    {
        try
        {
            Reset();
        }
        catch
        {
            // Ignored during disposal.
        }
        finally
        {
            _flowSemaphore.Dispose();
        }
    }
}
