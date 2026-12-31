namespace UKPS.Api.Application.InternalServices.Outbox;

/// <summary>
/// Wakes the drain in this process. Signals sent before the drain next waits count as one, as every
/// drain handles all waiting messages.
/// </summary>
internal sealed class OutboxDrainSignal : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(0, 1);

    public void Notify()
    {
        try
        {
            _semaphore.Release();
        }
        catch (SemaphoreFullException)
        {
            // A drain has already been asked for.
        }
    }

    /// <summary>Returns true when signalled, or false when the timeout passes first.</summary>
    public Task<bool> Wait(TimeSpan timeout, CancellationToken cancellationToken) =>
        _semaphore.WaitAsync(timeout, cancellationToken);

    public void Dispose() => _semaphore.Dispose();
}
