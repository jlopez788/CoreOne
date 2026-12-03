using CoreOne;

namespace Tests;

public class STokenTests
{
    [Test]
    public void ATokenBackedSToken_Dispose_CancelsAToken()
    {
        var atoken = AToken.Create();
        SToken stoken = atoken;

        stoken.Dispose();

        CancellationToken ct = atoken;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ct.IsCancellationRequested, Is.True);
            Assert.That(atoken.IsCancellationRequested, Is.True);
        }
    }

    [Test]
    public void Cancel_CancelsPreviouslyIssuedCancellationToken()
    {
        var token = SToken.Create();
        CancellationToken ct = token;

        token.Cancel();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ct.IsCancellationRequested, Is.True);
            Assert.That(token.IsCancellationRequested, Is.True);
        }
    }

    [Test]
    public void Dispose_CalledTwice_FiresDisposedEventOnce()
    {
        var token = SToken.Create();
        var count = 0;
        token.Disposed += (_, _) => count++;

        token.Dispose();
        token.Dispose();

        Assert.That(count, Is.EqualTo(1));
    }

    [Test]
    public void EqualityOperators_NullOperands_DoNotThrow()
    {
        var token = SToken.Create();
        SToken? nullToken = null;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(nullToken == null, Is.True);
            Assert.That(token == nullToken, Is.False);
            Assert.That(nullToken == token, Is.False);
            Assert.That(token != nullToken, Is.True);
        }

        token.Dispose();
    }

    [Test]
    public void ImplicitCancellationToken_AfterCancel_IsCancelled()
    {
        var token = SToken.Create();
        token.Cancel();

        CancellationToken ct = token;

        Assert.That(ct.IsCancellationRequested, Is.True);
    }

    [Test]
    public void ImplicitCancellationToken_AfterDispose_IsCancelled()
    {
        var token = SToken.Create();
        token.Dispose();

        CancellationToken ct = token;

        Assert.That(ct.IsCancellationRequested, Is.True);
    }

    [Test]
    public void ImplicitCancellationToken_Empty_IsNone()
    {
        CancellationToken ct = SToken.Empty;

        Assert.That(ct, Is.EqualTo(CancellationToken.None));
    }

    [Test]
    public void Register_Action_AfterCancel_InvokesCallbackImmediately()
    {
        var token = SToken.Create();
        token.Cancel();

        var invoked = false;
        token.Register(() => invoked = true);

        Assert.That(invoked, Is.True);
        token.Dispose();
    }

    [Test]
    public void Register_IDisposable_AfterDispose_DisposesImmediately()
    {
        var token = SToken.Create();
        token.Dispose();

        var disposable = new DisposableImpl();
        token.Register(disposable);

        Assert.That(disposable.Disposed, Is.True);
    }

    [Test]
    public void Register_IDisposable_DisposesOnCancel()
    {
        var token = SToken.Create();
        var disposable = new DisposableImpl();
        token.Register(disposable);

        token.Cancel();

        Assert.That(disposable.Disposed, Is.True);
        token.Dispose();
    }

    [Test]
    public void ThrowIfCancellationRequested_AfterCancel_Throws()
    {
        var token = SToken.Create();
        token.Cancel();

        Assert.Throws<OperationCanceledException>(token.ThrowIfCancellationRequested);
        token.Dispose();
    }

    private sealed class DisposableImpl : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
