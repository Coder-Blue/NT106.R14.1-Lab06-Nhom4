namespace NT106.R14._1_Lab06_Nhom4.Client;

public sealed partial class SyncEngine
{
    private void SetOnline(bool online)
    {
        if (_isOnline == online)
        {
            return;
        }

        _isOnline = online;
        DispatchEvent(OnConnectionStatusChanged, online, nameof(OnConnectionStatusChanged));
    }

    private void DispatchProductsSnapshot()
    {
        IReadOnlyList<Product> snapshot;
        lock (_stateGate)
        {
            snapshot = _store.GetProducts();
        }

        DispatchEvent(OnProductsUpdated, snapshot, nameof(OnProductsUpdated));
    }

    private void Signal()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
        }
    }

    private void CompletePendingAck(string txId, AckOutcome outcome)
    {
        TaskCompletionSource<AckOutcome>? waiter = null;
        lock (_ackGate)
        {
            if (_pendingAcks.Remove(txId, out waiter))
            {
                waiter.TrySetResult(outcome);
            }
        }
    }

    private void FailPendingAcks(AckOutcome outcome)
    {
        TaskCompletionSource<AckOutcome>[] waiters;
        lock (_ackGate)
        {
            waiters = [.. _pendingAcks.Values];
            _pendingAcks.Clear();
        }

        foreach (TaskCompletionSource<AckOutcome> waiter in waiters)
        {
            waiter.TrySetResult(outcome);
        }
    }

    private void DispatchEvent<T>(Action<T>? handlers, T argument, string eventName)
    {
        if (handlers is null)
        {
            return;
        }

        Dispatch(() => Publish(handlers, argument, eventName));
    }

    private void RaiseLog(string message) => Dispatch(() => Publish(OnSyncLog, message, nameof(OnSyncLog)));

    private void Publish<T>(Action<T>? handlers, T argument, string eventName)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (Action<T> handler in handlers.GetInvocationList().Cast<Action<T>>())
        {
            try
            {
                handler(argument);
            }
            catch (Exception ex)
            {
                if (eventName != nameof(OnSyncLog))
                {
                    RaiseLogDirect($"{eventName} handler failed: {ex.Message}");
                }
            }
        }
    }

    private void RaiseLogDirect(string message)
    {
        Action<string>? handlers = OnSyncLog;
        if (handlers is null)
        {
            return;
        }

        foreach (Action<string> handler in handlers.GetInvocationList().Cast<Action<string>>())
        {
            try
            {
                handler(message);
            }
            catch
            {
            }
        }
    }

    private void Dispatch(Action action)
    {
        lock (_dispatchGate)
        {
            _dispatchTail = _dispatchTail.ContinueWith(
                _ =>
                {
                    try
                    {
                        action();
                    }
                    catch (Exception ex)
                    {
                        RaiseLogDirect($"Event handler failed: {ex.Message}");
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
        }
    }

    private enum AckOutcome
    {
        Acknowledged,
        Conflict,
        Disconnected,
    }
}
