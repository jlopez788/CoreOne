using CoreOne;

namespace Tests;

public class ATokenTests
{
    [Test]
    public async Task DisposeAsync_CalledConcurrently_InvokesCallbacksOnce()
    {
        var token = AToken.Create();
        var count = 0;
        token.Register(() => Interlocked.Increment(ref count));

        await Task.WhenAll(
            Task.Run(async () => await token.DisposeAsync()),
            Task.Run(async () => await token.DisposeAsync()));

        Assert.That(count, Is.EqualTo(1));
    }

    [Test]
    public async Task DisposeAsync_CalledTwice_InvokesCallbacksOnce()
    {
        var token = AToken.Create();
        var count = 0;
        token.Register(() => count++);

        await token.DisposeAsync();
        await token.DisposeAsync();

        Assert.That(count, Is.EqualTo(1));
    }

    [Test]
    public async Task DisposeAsync_CancelsPreviouslyIssuedCancellationToken()
    {
        var token = AToken.Create();
        CancellationToken ct = token;

        await token.DisposeAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ct.IsCancellationRequested, Is.True);
            Assert.That(token.IsCancellationRequested, Is.True);
        }
    }

    [Test]
    public async Task ImplicitCancellationToken_AfterDispose_IsCancelled()
    {
        var token = AToken.Create();
        await token.DisposeAsync();

        CancellationToken ct = token;

        Assert.That(ct.IsCancellationRequested, Is.True);
    }

    [Test]
    public void ImplicitCancellationToken_Empty_IsNone()
    {
        CancellationToken ct = AToken.Empty;

        Assert.That(ct, Is.EqualTo(CancellationToken.None));
    }

    [Test]
    public async Task Register_AfterDispose_InvokesCallbackImmediately()
    {
        var token = AToken.Create();
        await token.DisposeAsync();

        var invoked = false;
        token.Register(() => invoked = true);

        Assert.That(invoked, Is.True);
    }

    [Test]
    public async Task RegisterAsync_DisposalCompletesBeforeDisposeAsyncReturns()
    {
        var token = AToken.Create();
        var disposable = new AsyncDisposableImpl();
        token.RegisterAsync(disposable);

        await token.DisposeAsync();

        Assert.That(disposable.Disposed, Is.True);
    }

    private sealed class AsyncDisposableImpl : IAsyncDisposable
    {
        public bool Disposed { get; private set; }

        public async ValueTask DisposeAsync()
        {
            await Task.Delay(50);
            Disposed = true;
        }
    }
}
