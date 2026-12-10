using MergerLogic.Batching;
using MergerLogic.Clients;
using MergerLogic.ImageProcessing;
using MergerLogic.Monitoring.Metrics;
using MergerService.Controllers;
using MergerService.Models.Jobs;
using MergerService.Models.Tasks;
using MergerService.Runners;
using MergerService.Utils;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MergerLogicUnitTests.Utils
{
  [TestClass]
  [TestCategory("unit")]
  [TestCategory("runners")]
  public class TaskRunnerTest
  {
    #region mocks

    private MockRepository _mockRepository;

    private Mock<IJobUtils> _jobUtilsMock;
    private Mock<ILogger<TaskRunner>> _loggerMock;
    private Mock<ITaskExecutor> _taskExecutorMock;
    private Mock<ITaskUtils> _taskUtilsMock;
    private Mock<IHeartbeatClient> _heartbeatClientMock;
    private Mock<IMetricsProvider> _metricsProviderMock;
    private Mock<MergerLogic.Utils.IConfigurationManager> _configurationManagerMock;
    private Mock<IJobStatusWatcher> _jobStatusWatcherMock;

    #endregion

    [TestInitialize]
    public void BeforeEach()
    {
      this._mockRepository = new MockRepository(MockBehavior.Loose);

      this._jobUtilsMock = this._mockRepository.Create<IJobUtils>();
      this._loggerMock = this._mockRepository.Create<ILogger<TaskRunner>>();
      this._taskExecutorMock = this._mockRepository.Create<ITaskExecutor>();
      this._taskUtilsMock = this._mockRepository.Create<ITaskUtils>();
      this._heartbeatClientMock = this._mockRepository.Create<IHeartbeatClient>();
      this._metricsProviderMock = this._mockRepository.Create<IMetricsProvider>();
      this._configurationManagerMock = this._mockRepository.Create<MergerLogic.Utils.IConfigurationManager>();
      this._jobStatusWatcherMock = this._mockRepository.Create<IJobStatusWatcher>();

      this._configurationManagerMock.Setup(configManager => configManager.GetConfiguration<int>("TASK", "maxAttempts")).Returns(1);
    }

    [TestMethod]
    public void WhenTaskRunnerGetsNullTask_ShouldReturnFalseWithoutFailing()
    {
      this._taskUtilsMock.Setup(taskUtils => taskUtils.GetTask(It.IsAny<string>(), It.IsAny<string>())).Returns((MergeTask?)null);

      var testTaskRunner = new TaskRunner(_taskExecutorMock.Object, _jobUtilsMock.Object, _loggerMock.Object,
        _taskUtilsMock.Object, _heartbeatClientMock.Object, _metricsProviderMock.Object,
        _configurationManagerMock.Object, _jobStatusWatcherMock.Object);

      var testFetchResult = testTaskRunner.FetchTask(new KeyValuePair<string, string>("testJobType", "testTaskType"));
      var testRunResult = testTaskRunner.RunTask(testFetchResult);

      Assert.IsNull(testFetchResult);
      Assert.IsFalse(testRunResult);
    }

    [TestMethod]
    public void WhenTaskExecutedSuccessfully_ShouldUpdateTaskCompletion()
    {
      var testTask = new MergeTask("testTaskId", "type", "description",
        new MergeMetadata(TileFormat.Jpeg, true, new TileBounds[0], new Source[0]),
        Status.PENDING, 0, "reason", 0, "testJobId", true, new DateTime(), new DateTime());

      this._taskUtilsMock.Setup(taskUtils => taskUtils.GetTask(It.IsAny<string>(), It.IsAny<string>())).Returns(testTask);
      this._taskExecutorMock.Setup(taskExecutor => taskExecutor.ExecuteTask(testTask, _taskUtilsMock.Object, It.IsAny<string?>(), It.IsAny<CancellationToken>()));

      var testTaskRunner = new TaskRunner(_taskExecutorMock.Object, _jobUtilsMock.Object, _loggerMock.Object,
        _taskUtilsMock.Object, _heartbeatClientMock.Object, _metricsProviderMock.Object,
        _configurationManagerMock.Object, _jobStatusWatcherMock.Object);

      var testResultTask = testTaskRunner.FetchTask(new KeyValuePair<string, string>("testJobType", "testTaskType"));
      testTaskRunner.RunTask(testResultTask);

      Assert.AreEqual(testTask, testResultTask);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateCompletion(testTask.JobId, testTask.Id, It.IsAny<string?>()), Times.Once);
    }

    [TestMethod]
    public void WhenTaskExecutionFailed_ShouldUpdateTaskFailed()
    {
      var testFailureMessage = "failed message";
      var testTask = new MergeTask("testTaskId", "type", "description",
        new MergeMetadata(TileFormat.Jpeg, true, new TileBounds[0], new Source[0]),
        Status.PENDING, 0, "reason", 0, "testJobId", true, new DateTime(), new DateTime());

      this._taskUtilsMock.Setup(taskUtils => taskUtils.GetTask(It.IsAny<string>(), It.IsAny<string>())).Returns(testTask);
      this._taskExecutorMock.Setup(taskExecutor => taskExecutor.ExecuteTask(testTask, _taskUtilsMock.Object, It.IsAny<string?>(), It.IsAny<CancellationToken>())).Throws(new Exception(testFailureMessage));

      var testTaskRunner = new TaskRunner(_taskExecutorMock.Object, _jobUtilsMock.Object, _loggerMock.Object,
        _taskUtilsMock.Object, _heartbeatClientMock.Object, _metricsProviderMock.Object,
        _configurationManagerMock.Object, _jobStatusWatcherMock.Object);


      var testResultTask = testTaskRunner.FetchTask(new KeyValuePair<string, string>("testJobType", "testTaskType"));
      testTaskRunner.RunTask(testResultTask);

      Assert.AreEqual(testTask, testResultTask);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateReject(testTask.JobId, testTask.Id, testTask.Attempts, testFailureMessage, testTask.Resettable, It.IsAny<string?>()), Times.Once);
    }

    [TestMethod]
    public void WhenTryingToRunTaskWithMoreThenMaxAttempts_ShouldUpdateTaskFailed()
    {
      int maxAttempts = 10;
      var testTask = new MergeTask("testTaskId", "type", "description",
        new MergeMetadata(TileFormat.Jpeg, true, new TileBounds[0], new Source[0]),
        Status.PENDING, 0, "reason", maxAttempts, "testJobId", true, new DateTime(), new DateTime());

      this._configurationManagerMock.Setup(configManager => configManager.GetConfiguration<int>("TASK", "maxAttempts")).Returns(maxAttempts);
      this._taskUtilsMock.Setup(taskUtils => taskUtils.GetTask(It.IsAny<string>(), It.IsAny<string>())).Returns(testTask);

      var testTaskRunner = new TaskRunner(_taskExecutorMock.Object, _jobUtilsMock.Object, _loggerMock.Object,
        _taskUtilsMock.Object, _heartbeatClientMock.Object, _metricsProviderMock.Object,
        _configurationManagerMock.Object, _jobStatusWatcherMock.Object);

      var testResultTask = testTaskRunner.FetchTask(new KeyValuePair<string, string>("testJobType", "testTaskType"));
      testTaskRunner.RunTask(testResultTask);

      Assert.AreEqual(testTask, testResultTask);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateReject(testTask.JobId, testTask.Id, testTask.Attempts, It.IsAny<string>(), testTask.Resettable, It.IsAny<string?>()), Times.Once);
    }

    private static MergeTask CreateTestTask()
    {
      return new MergeTask("testTaskId", "type", "description",
        new MergeMetadata(TileFormat.Jpeg, true, new TileBounds[0], new Source[0]),
        Status.PENDING, 0, "reason", 0, "testJobId", true, new DateTime(), new DateTime());
    }

    // The watcher cancels the task's cancellation while the executor runs; the executor then stops at a checkpoint.
    private void SetupAbortDuringExecution(MergeTask testTask, AbortReason reason)
    {
      TaskCancellation? captured = null;
      this._jobStatusWatcherMock.Setup(watcher => watcher.Start(testTask.JobId, It.IsAny<TaskCancellation>()))
        .Callback<string, TaskCancellation>((_, cancellation) => captured = cancellation);
      this._taskExecutorMock.Setup(taskExecutor => taskExecutor.ExecuteTask(testTask, _taskUtilsMock.Object, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
        .Callback<MergeTask, ITaskUtils, string?, CancellationToken>((_, _, _, token) =>
        {
          captured!.Cancel(reason);
          token.ThrowIfCancellationRequested();
        });
    }

    [TestMethod]
    public void WhenTaskRuns_ShouldWatchItsJobAndStopWatchingAtTheEnd()
    {
      var testTask = CreateTestTask();
      var testTaskRunner = new TaskRunner(_taskExecutorMock.Object, _jobUtilsMock.Object, _loggerMock.Object,
        _taskUtilsMock.Object, _heartbeatClientMock.Object, _metricsProviderMock.Object,
        _configurationManagerMock.Object, _jobStatusWatcherMock.Object);

      testTaskRunner.RunTask(testTask);

      _jobStatusWatcherMock.Verify(watcher => watcher.Start(testTask.JobId, It.IsAny<TaskCancellation>()), Times.Once);
      _jobStatusWatcherMock.Verify(watcher => watcher.Stop(), Times.Once);
    }

    [TestMethod]
    [DataRow(AbortReason.JobAborted)]
    [DataRow(AbortReason.JobExpired)]
    public void WhenJobIsAbortedDuringExecution_ShouldReportAbortedAndNotRejectOrComplete(AbortReason reason)
    {
      var testTask = CreateTestTask();
      this.SetupAbortDuringExecution(testTask, reason);
      var testTaskRunner = new TaskRunner(_taskExecutorMock.Object, _jobUtilsMock.Object, _loggerMock.Object,
        _taskUtilsMock.Object, _heartbeatClientMock.Object, _metricsProviderMock.Object,
        _configurationManagerMock.Object, _jobStatusWatcherMock.Object);

      var result = testTaskRunner.RunTask(testTask);

      Assert.IsFalse(result);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateAborted(testTask.JobId, testTask.Id), Times.Once);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateReject(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string?>()), Times.Never);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateCompletion(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
      _jobStatusWatcherMock.Verify(watcher => watcher.Stop(), Times.Once);
    }

    [TestMethod]
    public void WhenJobNoLongerExistsDuringExecution_ShouldStopWithoutReportingAnything()
    {
      var testTask = CreateTestTask();
      this.SetupAbortDuringExecution(testTask, AbortReason.JobNotFound);
      var testTaskRunner = new TaskRunner(_taskExecutorMock.Object, _jobUtilsMock.Object, _loggerMock.Object,
        _taskUtilsMock.Object, _heartbeatClientMock.Object, _metricsProviderMock.Object,
        _configurationManagerMock.Object, _jobStatusWatcherMock.Object);

      var result = testTaskRunner.RunTask(testTask);

      Assert.IsFalse(result);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateAborted(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateReject(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string?>()), Times.Never);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateCompletion(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
    }

    [TestMethod]
    public void WhenOperationIsCancelledWithoutAnAbort_ShouldRejectAsBefore()
    {
      // A cancellation that did not come from the watcher (e.g. an HTTP timeout) is a normal failure.
      var testTask = CreateTestTask();
      this._taskExecutorMock.Setup(taskExecutor => taskExecutor.ExecuteTask(testTask, _taskUtilsMock.Object, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
        .Throws(new TaskCanceledException("timeout"));
      var testTaskRunner = new TaskRunner(_taskExecutorMock.Object, _jobUtilsMock.Object, _loggerMock.Object,
        _taskUtilsMock.Object, _heartbeatClientMock.Object, _metricsProviderMock.Object,
        _configurationManagerMock.Object, _jobStatusWatcherMock.Object);

      testTaskRunner.RunTask(testTask);

      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateReject(testTask.JobId, testTask.Id, testTask.Attempts, "timeout", true, It.IsAny<string?>()), Times.Once);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateAborted(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void WhenJobIsAbortedAndAMergeErrorHappensTogether_ShouldReportAbortedAndNotReject()
    {
      // Parallel.ForEach throws AggregateException, not OperationCanceledException, when a body also failed.
      var testTask = CreateTestTask();
      TaskCancellation? captured = null;
      this._jobStatusWatcherMock.Setup(watcher => watcher.Start(testTask.JobId, It.IsAny<TaskCancellation>()))
        .Callback<string, TaskCancellation>((_, cancellation) => captured = cancellation);
      this._taskExecutorMock.Setup(taskExecutor => taskExecutor.ExecuteTask(testTask, _taskUtilsMock.Object, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
        .Callback(() =>
        {
          captured!.Cancel(AbortReason.JobAborted);
          throw new AggregateException(new OperationCanceledException(), new IOException("tile read failed"));
        });
      var testTaskRunner = new TaskRunner(_taskExecutorMock.Object, _jobUtilsMock.Object, _loggerMock.Object,
        _taskUtilsMock.Object, _heartbeatClientMock.Object, _metricsProviderMock.Object,
        _configurationManagerMock.Object, _jobStatusWatcherMock.Object);

      var result = testTaskRunner.RunTask(testTask);

      Assert.IsFalse(result);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateAborted(testTask.JobId, testTask.Id), Times.Once);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateReject(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string?>()), Times.Never);
    }

    [TestMethod]
    public void WhenTheJobCannotBeRead_ShouldRejectTheTaskForRetryWithoutThrowing()
    {
      var testTask = CreateTestTask();
      this._jobUtilsMock.Setup(jobUtils => jobUtils.GetJob(testTask.JobId)).Throws(new HttpRequestException("job-manager unreachable"));
      var testTaskRunner = new TaskRunner(_taskExecutorMock.Object, _jobUtilsMock.Object, _loggerMock.Object,
        _taskUtilsMock.Object, _heartbeatClientMock.Object, _metricsProviderMock.Object,
        _configurationManagerMock.Object, _jobStatusWatcherMock.Object);

      var result = testTaskRunner.RunTask(testTask);

      Assert.IsFalse(result);
      _taskExecutorMock.Verify(taskExecutor => taskExecutor.ExecuteTask(It.IsAny<MergeTask>(), It.IsAny<ITaskUtils>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateReject(testTask.JobId, testTask.Id, testTask.Attempts, It.IsAny<string>(), true, null), Times.Once);
    }

    private static MergeJob CreateTestJob(string jobId, Status status)
    {
      return new MergeJob(jobId, "resourceId", "1.0", "Ingestion_Update", "0.1", "description",
        new JobMergeMetadata(null!, Array.Empty<string>(), "", "", null!),
        DateTime.UtcNow, DateTime.UtcNow, status, 0, "", false, 0, "", "", "", "", 1, 0, 0, 0, 0, 1, 0, "", "",
        Array.Empty<MergeTask>());
    }

    [TestMethod]
    [DataRow(Status.ABORTED, 0)]
    [DataRow(Status.EXPIRED, 0)]
    [DataRow(Status.ABORTED, 1)] // at max attempts: still Aborted, not rejected
    public void WhenJobIsAlreadyStoppedBeforeTheTaskStarts_ShouldReportAbortedWithoutRunning(Status jobStatus, int attempts)
    {
      var testTask = new MergeTask("testTaskId", "type", "description",
        new MergeMetadata(TileFormat.Jpeg, true, new TileBounds[0], new Source[0]),
        Status.PENDING, 0, "reason", attempts, "testJobId", true, new DateTime(), new DateTime());
      this._jobUtilsMock.Setup(jobUtils => jobUtils.GetJob(testTask.JobId)).Returns(CreateTestJob(testTask.JobId, jobStatus));
      var testTaskRunner = new TaskRunner(_taskExecutorMock.Object, _jobUtilsMock.Object, _loggerMock.Object,
        _taskUtilsMock.Object, _heartbeatClientMock.Object, _metricsProviderMock.Object,
        _configurationManagerMock.Object, _jobStatusWatcherMock.Object);

      var result = testTaskRunner.RunTask(testTask);

      Assert.IsFalse(result);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateAborted(testTask.JobId, testTask.Id), Times.Once);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateReject(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string?>()), Times.Never);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateCompletion(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
      _taskExecutorMock.Verify(taskExecutor => taskExecutor.ExecuteTask(It.IsAny<MergeTask>(), It.IsAny<ITaskUtils>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
      _heartbeatClientMock.Verify(heartbeat => heartbeat.Start(It.IsAny<string>()), Times.Never);
      _jobStatusWatcherMock.Verify(watcher => watcher.Start(It.IsAny<string>(), It.IsAny<TaskCancellation>()), Times.Never);
    }

    [TestMethod]
    public void WhenStoppingTheHeartbeatOrTheWatcherFails_ShouldStillCompleteTheTask()
    {
      var testTask = CreateTestTask();
      this._heartbeatClientMock.Setup(heartbeat => heartbeat.Stop()).Throws(new Exception("heartbeat-manager unreachable"));
      this._jobStatusWatcherMock.Setup(watcher => watcher.Stop()).Throws(new ObjectDisposedException("timer"));
      var testTaskRunner = new TaskRunner(_taskExecutorMock.Object, _jobUtilsMock.Object, _loggerMock.Object,
        _taskUtilsMock.Object, _heartbeatClientMock.Object, _metricsProviderMock.Object,
        _configurationManagerMock.Object, _jobStatusWatcherMock.Object);

      var result = testTaskRunner.RunTask(testTask);

      Assert.IsTrue(result);
      _heartbeatClientMock.Verify(heartbeat => heartbeat.Stop(), Times.Once);
      _taskUtilsMock.Verify(taskUtils => taskUtils.UpdateCompletion(testTask.JobId, testTask.Id, It.IsAny<string?>()), Times.Once);
    }
  }
}
