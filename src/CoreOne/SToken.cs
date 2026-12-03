using System.ComponentModel;

namespace CoreOne;

/// <summary>
/// Wrapper around <see cref="CancellationTokenSource"/>
/// </summary>
public class SToken : IComponent, IDisposable
{
    private enum TokenState
    {
        Active,
        Cancelled,
        Disposed
    }

    public event EventHandler? Disposed;
    private TokenState State = TokenState.Active;
    public static readonly SToken Empty = new(Guid.Empty, null);
    private readonly AToken? AToken;
    private readonly SafeLock Sync = new();
    private CancellationTokenSource? TokenSource;
    public string Id { get; }
    public bool IsCancellationRequested => TokenSource?.IsCancellationRequested ?? true;
    public ISite? Site { get; set; }

    internal SToken(AToken token)
    {
        AToken = token;
        Id = token.Id;
        TokenSource = token.TokenSource;
    }

    private SToken(Guid? id, CancellationTokenSource? tokenSource)
    {
        Site = null;
        Disposed = null;
        TokenSource = tokenSource;
        Id = id.GetValueOrDefault(Guid.NewGuid()).ToShortId();
    }

    public static SToken Create() => new(Guid.NewGuid(), new CancellationTokenSource());

    public static SToken CreateLinkedTokens(params CancellationToken[] tokens)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(tokens);
        return new SToken(Guid.NewGuid(), source);
    }

    public static implicit operator CancellationToken(SToken? subscriberToken)
    {
        if (subscriberToken is null)
            return CancellationToken.None;

        var source = subscriberToken.TokenSource;
        if (source is not null)
        {
            try
            {
                return source.Token;
            }
            catch (ObjectDisposedException) { }
        }
        // Once cancelled/disposed, hand out a cancelled token rather than CancellationToken.None
        return subscriberToken.State != TokenState.Active || subscriberToken.AToken is { Cancelled: true }
            ? new CancellationToken(true)
            : CancellationToken.None;
    }

    public static bool operator !=(SToken? left, SToken? right) => !(left == right);

    public static bool operator ==(SToken? left, SToken? right) => left?.Equals(right) ?? right is null;

    public void Cancel()
    {
        CancellationTokenSource? source;
        using (Sync.EnterScope())
        {
            source = TokenSource;
            if (source is not null && State == TokenState.Active)
                State = TokenState.Cancelled;
        }

        try
        {
            source?.Cancel();
        }
        catch (ObjectDisposedException) { }
        catch (AggregateException) { }
    }

    public void Dispose()
    {
        CancellationTokenSource? source;
        using (Sync.EnterScope())
        {
            if (State == TokenState.Disposed)
                return;

            source = TokenSource;
            TokenSource = null;
            // Sourceless tokens (e.g. the shared Empty) never transition, so disposing
            // them cannot flip their implicit CancellationToken to a cancelled one
            if (source is not null || AToken is not null)
                State = TokenState.Disposed;
        }

        if (AToken is not null)
        {
            // AToken owns the shared token source; it cancels and disposes it
            _ = ObserveAsync(AToken.DisposeAsync());
        }
        else if (source is not null)
        {
            try
            {
                source.Cancel();
            }
            catch (ObjectDisposedException) { }
            catch (AggregateException) { }
            source.Dispose();
        }

        Disposed?.Invoke(this, EventArgs.Empty);
        Disposed = null;
        GC.SuppressFinalize(this);
    }

    public override bool Equals(object? obj) => obj is SToken sb && Id == sb.Id;

    public override int GetHashCode() => Id.GetHashCode();

    public void Register(IDisposable disposable) => Register(disposable.Dispose);

    public void Register(Action? callback = null)
    {
        if (callback is null)
            return;

        var source = TokenSource;
        if (source is not null)
        {
            try
            {
                // Registering on an already-cancelled token invokes the callback synchronously
                source.Token.Register(callback);
                return;
            }
            catch (ObjectDisposedException) { }
        }
        callback();
    }

    public void Register(Action<object?> callback, object state)
    {
        if (callback is null)
            return;

        var source = TokenSource;
        if (source is not null)
        {
            try
            {
                source.Token.Register(callback, state);
                return;
            }
            catch (ObjectDisposedException) { }
        }
        callback(state);
    }

    public void ThrowIfCancellationRequested() => ((CancellationToken)this).ThrowIfCancellationRequested();

    public override string ToString() => $"Token: {Id}. Cancelled? {(IsCancellationRequested ? "YES" : "")}";

    public void Wait()
    {
        CancellationToken token = this;
        if (!token.CanBeCanceled)
            return;

        try
        {
            token.WaitHandle.WaitOne();
        }
        catch (ObjectDisposedException) { }
    }

    private static async Task ObserveAsync(ValueTask task)
    {
        try
        {
            await task;
        }
        catch { }
    }
}