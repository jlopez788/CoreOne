namespace CoreOne;

public class AToken : IAsyncDisposable
{
    public static readonly AToken Empty = new(Guid.Empty, null);
    internal CancellationTokenSource? TokenSource;
    private readonly SafeLock Sync = new();
    private ImmutableList<Func<Task>> Tasks;
    public string Id { get; }
    public bool IsCancellationRequested => TokenSource?.IsCancellationRequested ?? true;
    internal bool Cancelled { get; private set; }
    protected SToken SToken { get; }

    private AToken(Guid? id, CancellationTokenSource? tokenSource)
    {
        TokenSource = tokenSource;
        Tasks = [];
        Id = ID.CreateFromGuid(id).ToShortId();
        SToken = new SToken(this);
    }

    public static AToken Create() => new(Guid.NewGuid(), new CancellationTokenSource());

    public static implicit operator CancellationToken(AToken? subscriberToken)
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
        return subscriberToken.Cancelled ? new CancellationToken(true) : CancellationToken.None;
    }

    public static implicit operator SToken(AToken? token) => token?.SToken ?? SToken.Empty;

    public async ValueTask DisposeAsync()
    {
        CancellationTokenSource? source = null;
        var tasks = Array.Empty<Func<Task>>();
        using (Sync.EnterScope())
        {
            // Only the caller that transitions TokenSource to null runs the callbacks,
            // so concurrent disposals cannot invoke them twice.
            if (TokenSource is not null)
            {
                source = TokenSource;
                TokenSource = null;
                Cancelled = true;
                tasks = [.. Tasks];
                Tasks = [];
            }
        }

        if (source is not null)
        {
            try
            {
                source.Cancel();
            }
            catch (ObjectDisposedException) { }
            catch (AggregateException) { }
            source.Dispose();

            await tasks.EachAsync(p => p.Invoke());
        }

        GC.SuppressFinalize(this);
    }

    public override bool Equals(object? obj) => obj is AToken sb && Id == sb.Id;

    public override int GetHashCode() => Id.GetHashCode();

    public void Register(IDisposable disposable) => Register(() => disposable.Dispose());

    public void Register(Action callback) => Register(callback.AsTask());

    public void Register(Func<Task> callback)
    {
        using (Sync.EnterScope())
        {
            if (TokenSource is not null)
            {
                Tasks = Tasks.Add(callback);
                return;
            }
        }

        // Already disposed (or Empty): invoke immediately instead of silently dropping the callback
        _ = InvokeSafely(callback);
    }

    public void RegisterAsync(IAsyncDisposable asyncDisposable) => Register(() => asyncDisposable.DisposeAsync().AsTask());

    public override string ToString() => $"Token: {Id}. Cancelled? {(IsCancellationRequested ? "YES" : "")}";

    private static async Task InvokeSafely(Func<Task> callback)
    {
        try
        {
            await callback();
        }
        catch { }
    }
}