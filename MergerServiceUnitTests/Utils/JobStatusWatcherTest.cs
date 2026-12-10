using MergerService.Models.Jobs;
using MergerService.Models.Tasks;
using MergerService.Utils;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System;
using System.Net;
using System.Net.Http;

namespace MergerServiceUnitTests.Utils
{
    [TestClass]
    [TestCategory("unit")]
    [TestCategory("jobStatusWatcher")]
    public class JobStatusWatcherTest
    {
        private const string JobId = "testJobId";

        private Mock<IJobUtils> _jobUtilsMock;
        private Mock<ILogger<JobStatusWatcher>> _loggerMock;
        private Mock<MergerLogic.Utils.IConfigurationManager> _configurationManagerMock;

        [TestInitialize]
        public void BeforeEach()
        {
            var repository = new MockRepository(MockBehavior.Loose);
            this._jobUtilsMock = repository.Create<IJobUtils>();
            this._loggerMock = repository.Create<ILogger<JobStatusWatcher>>();
            this._configurationManagerMock = repository.Create<MergerLogic.Utils.IConfigurationManager>();
            this._configurationManagerMock.Setup(config => config.GetConfiguration<int>("TASK", "abortPollIntervalSec")).Returns(10);
        }

        private JobStatusWatcher CreateWatcher()
        {
            return new JobStatusWatcher(this._jobUtilsMock.Object, this._loggerMock.Object, this._configurationManagerMock.Object);
        }

        private static MergeJob CreateJob(Status status)
        {
            return new MergeJob(JobId, "resourceId", "1.0", "Ingestion_Update", "0.1", "description", null!,
                DateTime.UtcNow, DateTime.UtcNow, status, 0, "", false, 0, "", "", "", "", 1, 0, 0, 0, 0, 1, 0, "", "",
                Array.Empty<MergeTask>());
        }

        [TestMethod]
        [DataRow(Status.ABORTED, AbortReason.JobAborted)]
        [DataRow(Status.EXPIRED, AbortReason.JobExpired)]
        public void WhenJobIsNotActive_ShouldCancelWithItsReason(Status jobStatus, AbortReason expectedReason)
        {
            this._jobUtilsMock.Setup(jobUtils => jobUtils.GetJob(JobId)).Returns(CreateJob(jobStatus));
            using var cancellation = new TaskCancellation();

            this.CreateWatcher().CheckOnce(JobId, cancellation);

            Assert.IsTrue(cancellation.IsCancellationRequested);
            Assert.AreEqual(expectedReason, cancellation.Reason);
        }

        [TestMethod]
        [DataRow(Status.IN_PROGRESS)]
        [DataRow(Status.PENDING)]
        [DataRow(Status.COMPLETED)]
        [DataRow(Status.FAILED)]
        public void WhenJobIsActiveOrFinishedNormally_ShouldNotCancel(Status jobStatus)
        {
            this._jobUtilsMock.Setup(jobUtils => jobUtils.GetJob(JobId)).Returns(CreateJob(jobStatus));
            using var cancellation = new TaskCancellation();

            this.CreateWatcher().CheckOnce(JobId, cancellation);

            Assert.IsFalse(cancellation.IsCancellationRequested);
        }

        [TestMethod]
        public void WhenJobNoLongerExists_ShouldCancelAsJobNotFound()
        {
            this._jobUtilsMock.Setup(jobUtils => jobUtils.GetJob(JobId))
                .Throws(new HttpRequestException("not found", null, HttpStatusCode.NotFound));
            using var cancellation = new TaskCancellation();

            this.CreateWatcher().CheckOnce(JobId, cancellation);

            Assert.IsTrue(cancellation.IsCancellationRequested);
            Assert.AreEqual(AbortReason.JobNotFound, cancellation.Reason);
        }

        [TestMethod]
        [DataRow(HttpStatusCode.InternalServerError)]
        [DataRow(HttpStatusCode.BadGateway)]
        [DataRow(HttpStatusCode.Conflict)]
        public void WhenJobManagerAnswersWithAnError_ShouldNotCancel(HttpStatusCode statusCode)
        {
            this._jobUtilsMock.Setup(jobUtils => jobUtils.GetJob(JobId))
                .Throws(new HttpRequestException("error", null, statusCode));
            using var cancellation = new TaskCancellation();

            this.CreateWatcher().CheckOnce(JobId, cancellation);

            Assert.IsFalse(cancellation.IsCancellationRequested);
        }

        [TestMethod]
        public void WhenJobManagerIsUnreachable_ShouldNotCancel()
        {
            this._jobUtilsMock.Setup(jobUtils => jobUtils.GetJob(JobId)).Throws(new HttpRequestException("connection refused"));
            using var cancellation = new TaskCancellation();

            this.CreateWatcher().CheckOnce(JobId, cancellation);

            Assert.IsFalse(cancellation.IsCancellationRequested);
        }

        [TestMethod]
        public void WhenJobResponseCannotBeRead_ShouldNotCancel()
        {
            this._jobUtilsMock.Setup(jobUtils => jobUtils.GetJob(JobId)).Returns((MergeJob?)null);
            using var cancellation = new TaskCancellation();

            this.CreateWatcher().CheckOnce(JobId, cancellation);

            Assert.IsFalse(cancellation.IsCancellationRequested);
        }

        [TestMethod]
        public void WhenCancelledTwice_ShouldKeepTheFirstReason()
        {
            using var cancellation = new TaskCancellation();

            cancellation.Cancel(AbortReason.JobAborted);
            cancellation.Cancel(AbortReason.JobNotFound);

            Assert.AreEqual(AbortReason.JobAborted, cancellation.Reason);
        }
    }
}
