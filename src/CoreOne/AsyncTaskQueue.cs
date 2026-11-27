using CoreOne.Reactive;

namespace CoreOne;

public class AsyncTaskQueue(int concurrency = 1)
{
    private interface IAsyncWorker
    {
        Task Execute();
    }

    private sealed class AsyncWorker<T> : IAsyncWorker
    {
        private readonly CancellationToken CancellationToken;
        private readonly TaskCompletionSource<T> Promise;
        private readonly Func<Task<T>> Worker;
        private CancellationTokenRegistration QueueRegistration;

        public AsyncWorker(Func<Task<T>> worker, TaskCompletionSource<T> promise, CancellationToken cancellationToken)
        {
            Worker = worker;
            Promise = promise;
            CancellationToken = cancellationToken;
            if (cancellationToken.CanBeCanceled)
            {
                QueueRegistration = cancellationToken.Register(
                    static state => {
                        var self = (AsyncWorker<T>)state!;
                        self.Promise.TrySetCanceled(self.CancellationToken);
                    },
                    this);
            }
        }

        public async Task Execute()
        {
            QueueRegistration.Dispose();

            if (CancellationToken.IsCancellationRequested)
            {
                Promise.TrySetCanceled(CancellationToken);
                return;
            }

            Task<T> workerTask;
            try
            {
                workerTask = Worker();
            }
            catch (OperationCanceledException ex)
            {
                SetCanceled(ex);
                return;
            }
            catch (Exception ex)
            {
                Promise.TrySetException(ex);
                return;
            }

            if (workerTask is null)
            {
                Promise.TrySetResult(default!);
                return;
            }

            if (!CancellationToken.CanBeCanceled)
            {
                await AwaitWorkerAsync(workerTask).ConfigureAwait(false);
                return;
            }

            var cancelTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (CancellationToken.Register(static state => ((TaskCompletionSource<bool>)state!).TrySetResult(true), cancelTcs))
            {
                var completed = await Task.WhenAny(workerTask, cancelTcs.Task).ConfigureAwait(false);
                if (completed == cancelTcs.Task)
                {
                    Promise.TrySetCanceled(CancellationToken);
                    ObserveFault(workerTask);
                    return;
                }
            }

            await AwaitWorkerAsync(workerTask).ConfigureAwait(false);
        }

        private static void ObserveFault(Task task)
        {
            _ = task.ContinueWith(
                static t => _ = t.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        private async Task AwaitWorkerAsync(Task<T> workerTask)
        {
            try
            {
                var result = await workerTask.ConfigureAwait(false);
                Promise.TrySetResult(result);
            }
            catch (OperationCanceledException ex)
            {
                SetCanceled(ex);
            }
            catch (Exception ex)
            {
                Promise.TrySetException(ex);
            }
        }

        private void SetCanceled(OperationCanceledException ex)
        {
            if (CancellationToken.IsCancellationRequested)
                Promise.TrySetCanceled(CancellationToken);
            else if (ex.CancellationToken.CanBeCanceled)
                Promise.TrySetCanceled(ex.CancellationToken);
            else
                Promise.TrySetCanceled();
        }
    }

    private readonly Subject IdleSubject = new();
    private readonly int MaxConcurrency = concurrency < 1 ? 1 : concurrency;
    private readonly SafeLock Sync = new();
    private readonly Queue<IAsyncWorker> Workers = new();
    private int ActiveWorkers;
    private TaskCompletionSource<int>? IdleSignal;
    private int PendingCount;

    public Task Enqueue(Action callback, CancellationToken cancellationToken = default) => Enqueue(() => {
        callback?.Invoke();
        return Task.FromResult(true);
    }, cancellationToken);

    public Task Enqueue(Func<Task> callback, CancellationToken cancellationToken = default) => Enqueue(async () => {
        if (callback is not null)
            await callback.Invoke().ConfigureAwait(false);
        return true;
    }, cancellationToken);

    public Task<T> Enqueue<T>(Func<Task<T>> callback, CancellationToken cancellationToken = default)
    {
        if (callback is null)
            throw new ArgumentNullException(nameof(callback));

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<T>(cancellationToken);

        var promise = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new AsyncWorker<T>(callback, promise, cancellationToken);
        var shouldStartWorker = false;

        using (Sync.EnterScope())
        {
            if (++PendingCount == 1)
                IdleSignal = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

            Workers.Enqueue(worker);
            if (ActiveWorkers < MaxConcurrency)
            {
                ActiveWorkers++;
                shouldStartWorker = true;
            }
        }

        if (shouldStartWorker)
            _ = Task.Run(ProcessQueueAsync);

        return promise.Task;
    }

    public void SubscribeOnIdle(Action callback, CancellationToken cancellationToken = default) =>
        IdleSubject.Subscribe(callback, cancellationToken);

    public void SubscribeOnIdle(Func<Task> callback, CancellationToken cancellationToken = default) =>
        IdleSubject.Subscribe(callback, cancellationToken);

    public Task WhenAll()
    {
        using (Sync.EnterScope())
            return IdleSignal?.Task ?? Task.CompletedTask;
    }

    private async Task ProcessQueueAsync()
    {
        while (true)
        {
            IAsyncWorker worker;
            using (Sync.EnterScope())
            {
                if (Workers.Count == 0)
                {
                    ActiveWorkers--;
                    return;
                }

                worker = Workers.Dequeue();
            }

            try
            {
                await worker.Execute().ConfigureAwait(false);
            }
            finally
            {
                TaskCompletionSource<int>? completedSignal = null;
                using (Sync.EnterScope())
                {
                    if (--PendingCount == 0)
                        completedSignal = IdleSignal;
                }

                if (completedSignal is not null)
                {
                    try
                    {
                        IdleSubject.Publish();
                    }
                    catch
                    {
                        // Prevent subscriber errors from terminating the worker loop or stalling WhenAll
                    }

                    completedSignal.TrySetResult(0);
                }
            }
        }
    }
}