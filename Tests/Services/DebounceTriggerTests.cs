using CoreOne.Services;

namespace Tests.Services;

public class DebounceTriggerTests
{
    [Test]
    public async Task DebounceTrigger_FirstInvoke_ExecutesImmediately()
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var trigger = new DebounceTrigger(_ => {
            tcs.TrySetResult(true);
            return Task.CompletedTask;
        }, TimeSpan.FromMilliseconds(500));

        trigger.Invoke();

        var completed = await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromMilliseconds(250)));
        Assert.That(completed, Is.EqualTo(tcs.Task));
        trigger.Dispose();
    }

    [Test]
    public async Task DebounceTrigger_Invoke_AfterDispose_IsNoOp()
    {
        var executed = false;
        var trigger = new DebounceTrigger(_ => {
            executed = true;
            return Task.CompletedTask;
        }, TimeSpan.FromMilliseconds(50));

        trigger.Dispose();

        Assert.DoesNotThrow(() => trigger.Invoke());
        await Task.Delay(200);
        Assert.That(executed, Is.False);
    }

    [Test]
    public async Task DebounceTrigger_CallbackException_DoesNotPropagate()
    {
        var trigger = new DebounceTrigger(_ => throw new InvalidOperationException("boom"), TimeSpan.FromMilliseconds(10));

        trigger.Invoke(); // First fire, immediate
        trigger.Invoke(); // Debounced fire
        await Task.Delay(150);

        Assert.DoesNotThrow(() => trigger.Dispose());
    }
}
