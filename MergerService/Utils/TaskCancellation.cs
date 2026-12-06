namespace MergerService.Utils
{
    public enum AbortReason
    {
        None,
        JobAborted,
        JobExpired,
        JobNotFound
    }

    /// <summary>
    /// Per-task cancellation. The job-status watcher cancels it; the task loop stops at its next checkpoint.
    /// </summary>
    public sealed class TaskCancellation : IDisposable
    {
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private int _reason = (int)AbortReason.None;

        public CancellationToken Token => this._cts.Token;

        public bool IsCancellationRequested => this._cts.IsCancellationRequested;

        public AbortReason Reason => (AbortReason)Volatile.Read(ref this._reason);

        public void Cancel(AbortReason reason)
        {
            // The first reason wins.
            Interlocked.CompareExchange(ref this._reason, (int)reason, (int)AbortReason.None);
            try
            {
                this._cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // A poll that was still in flight when the task ended; nothing left to cancel.
            }
        }

        public void Dispose()
        {
            this._cts.Dispose();
        }
    }
}
