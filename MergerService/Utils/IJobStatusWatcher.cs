namespace MergerService.Utils
{
    /// <summary>
    /// Polls the status of the running task's job and cancels the task when the job is aborted.
    /// </summary>
    public interface IJobStatusWatcher
    {
        void Start(string jobId, TaskCancellation cancellation);

        void Stop();
    }
}
