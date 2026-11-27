using CoreOne;
using NUnit.Framework;

namespace Tests;

public class AsyncTaskQueueTests
{
    [Test]
    public async Task Enqueue_ExecutesAction()
    {
        var queue = new AsyncTaskQueue();
        var executed = false;

        await queue.Enqueue(() => executed = true);

        Assert.That(executed, Is.True);
    }

    [Test]
    public async Task Enqueue_ExecutesAsyncAction()
    {
        var queue = new AsyncTaskQueue();
        var executed = false;

        await queue.Enqueue(async () => {
            await Task.Delay(10);
            executed = true;
        });

        Assert.That(executed, Is.True);
    }

    [Test]
    public async Task Enqueue_ReturnsResult()
    {
        var queue = new AsyncTaskQueue();

        var result = await queue.Enqueue(async () => {
            await Task.Delay(10);
            return 42;
        });

        Assert.That(result, Is.EqualTo(42));
    }

    [Test]
    public async Task Enqueue_ExecutesInOrder()
    {
        var queue = new AsyncTaskQueue(concurrency: 1);
        var results = new List<int>();

        var task1 = queue.Enqueue(async () => {
            await Task.Delay(50);
            results.Add(1);
        });

        var task2 = queue.Enqueue(async () => {
            await Task.Delay(10);
            results.Add(2);
        });

        var task3 = queue.Enqueue(async () => {
            results.Add(3);
        });

        await Task.WhenAll(task1, task2, task3);

        var data = new[] { 1, 2, 3 };
        Assert.That(results, Is.EqualTo(data));
    }

    [Test]
    public async Task Enqueue_MultipleWorkers_ExecuteConcurrently()
    {
        var queue = new AsyncTaskQueue(concurrency: 3);
        var startTimes = new List<DateTime>();
        var sync = new object();

        var tasks = Enumerable.Range(0, 3).Select(i => queue.Enqueue(async () => {
            lock (sync)
            {
                startTimes.Add(DateTime.Now);
            }
            await Task.Delay(100);
        })).ToList();

        await Task.WhenAll(tasks);

        // All 3 should start roughly at the same time (within reasonable margin)
        var timeSpan = startTimes.Max() - startTimes.Min();
        Assert.That(timeSpan.TotalMilliseconds, Is.LessThan(500));
    }

    [Test]
    public async Task Enqueue_CancellationToken_CancelsTask()
    {
        var queue = new AsyncTaskQueue();
        var cts = new CancellationTokenSource();
        var executed = false;

        var task = queue.Enqueue(async () => {
            await Task.Delay(1000);
            executed = true;
        }, cts.Token);

        cts.Cancel();

        Assert.ThrowsAsync<TaskCanceledException>(async () => await task);
        Assert.That(executed, Is.False);
    }

    [Test]
    public async Task Enqueue_Exception_PropagatesException()
    {
        var queue = new AsyncTaskQueue();

        var task = queue.Enqueue(async () => {
            await Task.Delay(10);
            throw new InvalidOperationException("Test exception");
        });

        var ex = Assert.ThrowsAsync<InvalidOperationException>(async () => await task);
        Assert.That(ex!.Message, Is.EqualTo("Test exception"));
    }

    [Test]
    public async Task Enqueue_MultipleExceptions_IsolatesFailures()
    {
        var queue = new AsyncTaskQueue(concurrency: 2);

        var task1 = queue.Enqueue(async () => {
            await Task.Delay(10);
            throw new InvalidOperationException("Error 1");
        });

        var task2 = queue.Enqueue(async () => {
            await Task.Delay(10);
            return 42;
        });

        Assert.ThrowsAsync<InvalidOperationException>(async () => await task1);
        var result = await task2;
        Assert.That(result, Is.EqualTo(42));
    }

    [Test]
    public async Task Enqueue_EmptyQueue_CompletesImmediately()
    {
        var queue = new AsyncTaskQueue();
        var executed = false;

        await queue.Enqueue(() => executed = true);

        Assert.That(executed, Is.True);
    }

    
    [TestCase(1, 2)]
    public async Task Enqueue_MultipleQueues_Independent(int one, int two)
    {
        var queue1 = new AsyncTaskQueue();
        var queue2 = new AsyncTaskQueue();
        var results1 = new List<int>();
        var results2 = new List<int>();

        var task1 = queue1.Enqueue(() => results1.Add(1));
        var task2 = queue2.Enqueue(() => results2.Add(2));

        await Task.WhenAll(task1, task2);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(results1, Is.EqualTo(new[] { one }));
            Assert.That(results2, Is.EqualTo(new[] { two }));
        }
    }

    [Test]
    public async Task Enqueue_HighConcurrency_HandlesLoad()
    {
        var queue = new AsyncTaskQueue(concurrency: 10);
        var counter = 0;
        var sync = new object();

        var tasks = Enumerable.Range(0, 100).Select(i => queue.Enqueue(() => {
            lock (sync)
            {
                counter++;
            }
        })).ToList();

        await Task.WhenAll(tasks);

        Assert.That(counter, Is.EqualTo(100));
    }

    [Test]
    public async Task Constructor_InvalidConcurrency_ClampsToOne()
    {
        var queue = new AsyncTaskQueue(0);
        var result = await queue.Enqueue(() => Task.FromResult(7));
        await queue.WhenAll();
        Assert.That(result, Is.EqualTo(7));
    }

    [Test]
    public async Task Enqueue_BoundedConcurrency_RunsUpToMaxAndNeverExceedsLimit()
    {
        const int maxConcurrency = 3;
        var queue = new AsyncTaskQueue(concurrency: maxConcurrency);
        var current = 0;
        var peak = 0;
        var allStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, 6).Select(_ => queue.Enqueue(async () => {
            var active = Interlocked.Increment(ref current);
            int observedPeak;
            do
            {
                observedPeak = Volatile.Read(ref peak);
            } while (active > observedPeak && Interlocked.CompareExchange(ref peak, active, observedPeak) != observedPeak);

            if (active == maxConcurrency)
                allStarted.TrySetResult(true);

            await gate.Task;
            Interlocked.Decrement(ref current);
        })).ToList();

        var startedInTime = await Task.WhenAny(allStarted.Task, Task.Delay(TimeSpan.FromSeconds(2)));
        gate.TrySetResult(true);
        await Task.WhenAll(tasks);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(startedInTime, Is.EqualTo(allStarted.Task));
            Assert.That(peak, Is.EqualTo(maxConcurrency));
        }
    }

    [Test]
    public async Task WhenAll_MultipleQueuedItems_CompletesWhenAllFinish()
    {
        var queue = new AsyncTaskQueue(concurrency: 1);
        var completed = 0;

        for (var i = 0; i < 5; i++)
        {
            _ = queue.Enqueue(async () => {
                await Task.Delay(10);
                Interlocked.Increment(ref completed);
            });
        }

        var whenAll = queue.WhenAll();
        var finished = await Task.WhenAny(whenAll, Task.Delay(TimeSpan.FromSeconds(2)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(finished, Is.EqualTo(whenAll));
            Assert.That(completed, Is.EqualTo(5));
            Assert.That(queue.WhenAll().IsCompleted, Is.True);
        }
    }

    [Test]
    public void Enqueue_AlreadyCanceledToken_DoesNotInvokeCallback()
    {
        var queue = new AsyncTaskQueue();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var invoked = false;

        var task = queue.Enqueue(() => invoked = true, cts.Token);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(task.IsCanceled, Is.True);
            Assert.That(invoked, Is.False);
            Assert.That(queue.WhenAll().IsCompleted, Is.True);
        }
    }

    [Test]
    public async Task Enqueue_CanceledWhileQueued_CancelsImmediatelyWithoutInvokingCallback()
    {
        var queue = new AsyncTaskQueue(concurrency: 1);
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cts = new CancellationTokenSource();
        var secondInvoked = false;

        var first = queue.Enqueue(() => gate.Task);
        var second = queue.Enqueue(() => secondInvoked = true, cts.Token);

        cts.Cancel();

        var completed = await Task.WhenAny(second, Task.Delay(TimeSpan.FromSeconds(2)));
        gate.TrySetResult(true);
        await first;
        await queue.WhenAll();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(completed, Is.EqualTo(second));
            Assert.That(second.IsCanceled, Is.True);
            Assert.That(secondInvoked, Is.False);
        }
    }

    [Test]
    public async Task SubscribeOnIdle_PublishesOnEachIdleTransition()
    {
        var queue = new AsyncTaskQueue(concurrency: 2);
        var syncIdleCount = 0;
        var asyncIdleCount = 0;
        var asyncIdleSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        queue.SubscribeOnIdle(() => Interlocked.Increment(ref syncIdleCount));
        queue.SubscribeOnIdle(async () => {
            await Task.Yield();
            if (Interlocked.Increment(ref asyncIdleCount) == 2)
                asyncIdleSignal.TrySetResult(true);
        });

        // Batch 1
        _ = queue.Enqueue(() => Task.Delay(15));
        _ = queue.Enqueue(() => Task.Delay(15));
        await queue.WhenAll();
        Assert.That(syncIdleCount, Is.EqualTo(1));

        // Batch 2
        _ = queue.Enqueue(() => Task.Delay(15));
        await queue.WhenAll();
        var asyncDone = await Task.WhenAny(asyncIdleSignal.Task, Task.Delay(TimeSpan.FromSeconds(2)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(syncIdleCount, Is.EqualTo(2));
            Assert.That(asyncDone, Is.EqualTo(asyncIdleSignal.Task));
            Assert.That(asyncIdleCount, Is.EqualTo(2));
        }
    }

    [Test]
    public async Task SubscribeOnIdle_RespectsCancellationToken()
    {
        var queue = new AsyncTaskQueue();
        using var cts = new CancellationTokenSource();
        var idleCount = 0;

        queue.SubscribeOnIdle(() => Interlocked.Increment(ref idleCount), cts.Token);

        await queue.Enqueue(() => { });
        await queue.WhenAll();
        Assert.That(idleCount, Is.EqualTo(1));

        cts.Cancel();

        await queue.Enqueue(() => { });
        await queue.WhenAll();
        Assert.That(idleCount, Is.EqualTo(1));
    }

    [Test]
    public async Task SubscribeOnIdle_SubscriberException_DoesNotBreakQueueOrWhenAll()
    {
        var queue = new AsyncTaskQueue();
        queue.SubscribeOnIdle(() => throw new InvalidOperationException("Subscriber failure"));

        await queue.Enqueue(() => { });
        await queue.WhenAll();

        var result = await queue.Enqueue(() => Task.FromResult(99));
        await queue.WhenAll();

        Assert.That(result, Is.EqualTo(99));
    }
}
