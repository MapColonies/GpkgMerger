using MergerService.Models.Tasks;
using System.Net;
using System.Reflection;

namespace MergerService.Utils
{
    public class JobStatusWatcher : IJobStatusWatcher, IDisposable
    {
        private const int DEFAULT_POLL_INTERVAL_SEC = 10;

        private readonly IJobUtils _jobUtils;
        private readonly ILogger _logger;
        private readonly System.Timers.Timer _timer;
        private readonly object _lock = new object();
        private string? _jobId;
        private TaskCancellation? _cancellation;
        private bool _running;

        public JobStatusWatcher(IJobUtils jobUtils, ILogger<JobStatusWatcher> logger, MergerLogic.Utils.IConfigurationManager configurationManager)
        {
            this._jobUtils = jobUtils;
            this._logger = logger;
            int intervalSec = configurationManager.GetConfiguration<int>("TASK", "abortPollIntervalSec");
            this._timer = new System.Timers.Timer(TimeSpan.FromSeconds(intervalSec > 0 ? intervalSec : DEFAULT_POLL_INTERVAL_SEC).TotalMilliseconds);
            // One poll at a time: the handler re-arms the timer when it finishes, so slow calls never pile up.
            this._timer.AutoReset = false;
            this._timer.Elapsed += this.OnElapsed;
        }

        public void Start(string jobId, TaskCancellation cancellation)
        {
            lock (this._lock)
            {
                this._jobId = jobId;
                this._cancellation = cancellation;
                this._running = true;
                this._timer.Start();
            }
            this._logger.LogDebug($"[{MethodBase.GetCurrentMethod()!.Name}] Watching status of job {jobId}");
        }

        public void Stop()
        {
            lock (this._lock)
            {
                this._running = false;
                this._timer.Stop();
                this._jobId = null;
                this._cancellation = null;
            }
        }

        /// <summary>
        /// Checks the job once. Cancels only on a definite answer: the job is Aborted or Expired, or it no longer exists.
        /// Any other outcome (job-manager unreachable, 5xx, unreadable response) is logged and the task keeps going.
        /// </summary>
        public void CheckOnce(string jobId, TaskCancellation cancellation)
        {
            string methodName = MethodBase.GetCurrentMethod()!.Name;
            try
            {
                var job = this._jobUtils.GetJob(jobId);
                if (job is null)
                {
                    this._logger.LogWarning($"[{methodName}] Could not read job {jobId}; the task keeps going");
                    return;
                }

                AbortReason reason = job.Status switch
                {
                    Status.ABORTED => AbortReason.JobAborted,
                    Status.EXPIRED => AbortReason.JobExpired,
                    _ => AbortReason.None
                };
                if (reason != AbortReason.None)
                {
                    this._logger.LogWarning($"[{methodName}] Job {jobId} is {job.Status}; stopping its task at the next checkpoint");
                    cancellation.Cancel(reason);
                }
            }
            catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound)
            {
                this._logger.LogWarning($"[{methodName}] Job {jobId} no longer exists; stopping its task at the next checkpoint");
                cancellation.Cancel(AbortReason.JobNotFound);
            }
            catch (Exception e)
            {
                this._logger.LogError($"[{methodName}] Could not check status of job {jobId}, the task keeps going: {e.Message}");
            }
        }

        private void OnElapsed(object? sender, System.Timers.ElapsedEventArgs args)
        {
            string? jobId;
            TaskCancellation? cancellation;
            lock (this._lock)
            {
                if (!this._running)
                {
                    return;
                }
                jobId = this._jobId;
                cancellation = this._cancellation;
            }

            if (jobId is not null && cancellation is not null)
            {
                this.CheckOnce(jobId, cancellation);
            }

            lock (this._lock)
            {
                // Re-arm only for the same task, and stop polling once it is cancelled.
                if (this._running && this._jobId == jobId && cancellation is { IsCancellationRequested: false })
                {
                    this._timer.Start();
                }
            }
        }

        public void Dispose()
        {
            this._timer.Elapsed -= this.OnElapsed;
            this._timer.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
