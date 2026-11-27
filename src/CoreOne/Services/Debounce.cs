namespace CoreOne.Services;

public class Debounce(Action callback, TimeSpan delay) : Debounce<object?>(p => callback(), delay), IDebounce
{
    public Debounce(Action callback, int delayMS) : this(callback, TimeSpan.FromMilliseconds(delayMS)) { }

    public void Invoke() => Invoke(null, false);

    public void Invoke(bool skipDelay) => Invoke(null, skipDelay);
}

public class Debounce<TModel>(Action<TModel> callback, TimeSpan delay) : IDebounce<TModel>, IDisposable
{
    private readonly SafeLock Lock = new();
    private readonly Action<TModel> Callback = callback;
    private readonly TimeSpan Delay = delay;
    private bool IsDisposed;
    private CancellationTokenSource? Token = new();

    public Debounce(Action<TModel> callback, int delayMS) : this(callback, TimeSpan.FromMilliseconds(delayMS)) { }

    public void Dispose()
    {
        using (Lock.EnterScope())
        {
            IsDisposed = true;
            Token?.Cancel();
            Token?.Dispose();
            Token = null;
        }
        GC.SuppressFinalize(this);
    }

    public void Invoke(TModel model) => Invoke(model, false);

    public void Invoke(TModel model, bool skipDelay)
    {
        if (IsDisposed)
            return;

        if (Delay == TimeSpan.Zero || skipDelay)
        {
            Callback.Invoke(model);
            return;
        }

        CancellationToken refToken;
        using (Lock.EnterScope())
        {
            if (IsDisposed)
                return;

            Token?.Cancel();
            Token?.Dispose();
            Token = new CancellationTokenSource();
            refToken = Token.Token;
        }

        Task.Delay(Delay, refToken)
            .ContinueWith(t => {
                try
                {
                    if (t.Status == TaskStatus.RanToCompletion && !refToken.IsCancellationRequested)
                        Callback.Invoke(model);
                }
                catch { }
            });
    }
}