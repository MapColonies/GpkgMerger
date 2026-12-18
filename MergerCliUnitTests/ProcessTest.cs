using ImageMagick;
using MergerCli;
using MergerCli.Utils;
using MergerLogic.Batching;
using MergerLogic.DataTypes;
using MergerLogic.ImageProcessing;
using MergerLogic.Utils;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using static MergerLogic.ImageProcessing.TileFormatStrategy;

namespace MergerCliUnitTests
{
    [TestClass]
    [TestCategory("unit")]
    [TestCategory("process")]
    public class ProcessTest
    {
        private static readonly byte[] _png = new MagickImage(MagickColors.Red, 256, 256) { Format = MagickFormat.Png }.ToByteArray();

        private FakeLayer _base = null!;
        private Mock<ITileMerger> _tileMergerMock = null!;
        private Func<Coord, Tile?> _merge = null!;
        private bool _readsTarget;

        [TestInitialize]
        public void BeforeEach()
        {
            this._base = new FakeLayer("base");
            this._merge = coord => new Tile(coord, _png);
            this._readsTarget = true;
            this._tileMergerMock = new Mock<ITileMerger>(MockBehavior.Strict);
            this._tileMergerMock
                .Setup(m => m.MergeTiles(It.IsAny<List<CorrespondingTileBuilder>>(), It.IsAny<Coord>(), It.IsAny<TileFormatStrategy>(), It.IsAny<bool>()))
                .Returns((List<CorrespondingTileBuilder> builders, Coord coord, TileFormatStrategy _, bool _) =>
                {
                    if (this._readsTarget) builders[0]();
                    return this._merge(coord);
                });
        }

        [TestMethod]
        public void Start_BatchesReadTheTargetOnlyAfterEarlierBatchesWereWritten()
        {
            var source = new FakeLayer("source", Batch(0, 4), Batch(1, 4), Batch(2, 4));
            this._merge = coord =>
            {
                // A slow first batch gives other threads time to read ahead if batches overlap.
                if (coord.Z == 0) Thread.Sleep(100);
                return new Tile(coord, _png);
            };

            Start(source, numOfThreads: 4);

            int writes = 0;
            foreach (var entry in this._base.Log)
            {
                if (entry.Kind == "write") writes++;
                else Assert.AreEqual(entry.Zoom, writes, $"zoom {entry.Zoom} tile read the target after {writes} batch writes");
            }
            Assert.AreEqual(3, writes);
        }

        [TestMethod]
        public void Start_MergesTheTilesOfOneBatchInParallel()
        {
            var source = new FakeLayer("source", Batch(0, 4));
            int active = 0;
            bool overlapped = false;
            this._merge = coord =>
            {
                Interlocked.Increment(ref active);
                if (SpinWait.SpinUntil(() => Volatile.Read(ref active) >= 2 || Volatile.Read(ref overlapped), TimeSpan.FromSeconds(10)))
                {
                    Volatile.Write(ref overlapped, true);
                }
                var tile = new Tile(coord, _png);
                Interlocked.Decrement(ref active);
                return tile;
            };

            Start(source, numOfThreads: 4);

            Assert.IsTrue(overlapped, "no two tiles of the batch were merged at the same time");
        }

        [DataTestMethod]
        [DataRow(0)]
        [DataRow(-1)]
        public void Start_NonPositiveThreadCountStillMergesEveryTile(int numOfThreads)
        {
            var source = new FakeLayer("source", Batch(0, 3), Batch(1, 3));

            Start(source, numOfThreads);

            Assert.AreEqual(6, this._base.Written.Count);
        }

        [TestMethod]
        public void Start_TilesTheMergerSkipsAreNotWritten()
        {
            var source = new FakeLayer("source", Batch(0, 4));
            this._merge = coord => coord.X % 2 == 0 ? new Tile(coord, _png) : null;

            Start(source, numOfThreads: 2);

            CollectionAssert.AreEquivalent(new[] { 0, 2 }, this._base.Written.Select(t => t.X).ToArray());
        }

        [TestMethod]
        public void Start_FailedTileLeavesItsBatchUnwrittenAndIncomplete()
        {
            var source = new FakeLayer("source", Batch(0, 4));
            this._merge = coord => coord.X == 2 ? throw new InvalidOperationException("broken tile") : new Tile(coord, _png);
            var status = new BatchStatusManager(Array.Empty<string>(), TileFormat.Jpeg);

            Assert.ThrowsException<AggregateException>(() => Start(source, numOfThreads: 4, status));

            Assert.AreEqual(0, this._base.Written.Count);
            CollectionAssert.Contains(status.GetBatches("source")!.Keys.ToList(), "1");
        }

        [TestMethod]
        public void Start_TilesThatDoNotReadTheTargetMergeWhileThePreviousBatchIsWritten()
        {
            var source = new FakeLayer("source", Batch(0, 2), Batch(1, 2));
            this._readsTarget = false;
            using var release = new ManualResetEventSlim();
            bool overlapped = false;
            this._base.BeforeWrite = () =>
            {
                if (this._base.Written.Count == 0) overlapped = release.Wait(TimeSpan.FromSeconds(10));
            };
            this._merge = coord =>
            {
                if (coord.Z == 1) release.Set();
                return new Tile(coord, _png);
            };

            Start(source, numOfThreads: 2);

            Assert.IsTrue(overlapped, "the next batch did not merge while the first batch was written");
            CollectionAssert.AreEqual(new[] { 0, 0, 1, 1 }, this._base.Written.Select(t => t.Z).ToArray());
        }

        [TestMethod]
        public void Start_FailedWriteStopsLaterBatchesAndLeavesItsBatchIncomplete()
        {
            var source = new FakeLayer("source", Batch(0, 2), Batch(1, 2));
            this._base.BeforeWrite = () => throw new IOException("disk full");
            var status = new BatchStatusManager(Array.Empty<string>(), TileFormat.Jpeg);

            Assert.ThrowsException<AggregateException>(() => Start(source, numOfThreads: 2, status));

            Assert.AreEqual(0, this._base.Written.Count);
            CollectionAssert.Contains(status.GetBatches("source")!.Keys.ToList(), "2");
        }

        [TestMethod]
        public void Start_FailedMergeReturnsOnlyAfterThePreviousBatchWriteFinished()
        {
            var source = new FakeLayer("source", Batch(0, 2), Batch(1, 2));
            this._readsTarget = false;
            this._base.BeforeWrite = () => Thread.Sleep(300);
            this._merge = coord => coord.Z == 1 ? throw new InvalidOperationException("broken tile") : new Tile(coord, _png);

            Assert.ThrowsException<AggregateException>(() => Start(source, numOfThreads: 2));

            Assert.AreEqual(2, this._base.Written.Count);
        }

        [TestMethod]
        public void Start_ReadsTheNextBatchWhileTheCurrentOneMerges()
        {
            var source = new FakeLayer("source", Batch(0, 1), Batch(1, 1));
            bool readAhead = false;
            this._merge = coord =>
            {
                if (coord.Z == 0) readAhead = SpinWait.SpinUntil(() => source.ReadCount >= 2, TimeSpan.FromSeconds(10));
                return new Tile(coord, _png);
            };

            Start(source, numOfThreads: 1);

            Assert.IsTrue(readAhead, "the next batch was not read while the first one merged");
            Assert.AreEqual(2, this._base.Written.Count);
        }

        [TestMethod]
        public void Start_ResumeReadsTheNextBatchOnlyAfterThePreviousBatchWasWritten()
        {
            var source = new FakeLayer("source", Batch(0, 1), Batch(1, 1)) { Target = this._base };
            var status = new BatchStatusManager(Array.Empty<string>(), TileFormat.Jpeg);
            status.InitializeLayer("source");
            status.SetCurrentBatch("source", "0");
            status.AssignBatch("source", "2");
            status.AssignBatch("source", "1");

            Start(source, numOfThreads: 1, status);

            CollectionAssert.AreEqual(new[] { 0, 1 }, source.WritesBeforeEachRead.Take(2).ToArray());
            Assert.AreEqual(2, this._base.Written.Count);
        }

        private void Start(FakeLayer source, int numOfThreads, BatchStatusManager? status = null)
        {
            var config = new Mock<IConfigurationManager>();
            config.Setup(c => c.GetConfiguration<FormatStrategy>("TILE", "outputFormatStrategy")).Returns(FormatStrategy.Fixed);
            config.Setup(c => c.GetConfiguration<TileFormat>("TILE", "outputFormat")).Returns(TileFormat.Jpeg);
            config.Setup(c => c.GetConfiguration<bool>("GENERAL", "uploadOnly")).Returns(false);
            config.Setup(c => c.GetConfiguration<int>("GENERAL", "parallel", "numOfThreads")).Returns(numOfThreads);

            var process = new Process(config.Object, this._tileMergerMock.Object, NullLogger<Process>.Instance);
            process.Start(this._base, source, status ?? new BatchStatusManager(Array.Empty<string>(), TileFormat.Jpeg));
        }

        private static List<Tile> Batch(int zoom, int count)
        {
            return Enumerable.Range(0, count).Select(x => new Tile(zoom, x, 0, _png)).ToList();
        }

        private record LogEntry(string Kind, int Zoom);

        private sealed class FakeLayer : IData
        {
            private readonly Queue<List<Tile>> _batches;
            private readonly long _tileCount;
            private readonly object _lock = new object();
            private int _writes;

            public FakeLayer(string path, params List<Tile>[] batches)
            {
                this.Path = path;
                this._batches = new Queue<List<Tile>>(batches);
                this._tileCount = batches.Sum(b => b.Count);
            }

            public List<LogEntry> Log { get; } = new List<LogEntry>();
            public List<Tile> Written { get; } = new List<Tile>();
            public Action? BeforeWrite { get; set; }
            public List<int> WritesBeforeEachRead { get; } = new List<int>();
            public int ReadCount { get { lock (this._lock) return this.WritesBeforeEachRead.Count; } }
            public FakeLayer? Target { get; set; }
            public int Writes => Volatile.Read(ref this._writes);
            public DataType Type => DataType.GPKG;
            public string Path { get; }
            public bool IsNew { get; set; }

            public Tile? GetCorrespondingTile(Coord coords, bool upscale)
            {
                lock (this._lock) this.Log.Add(new LogEntry("read", coords.Z));
                return null;
            }

            public List<Tile> GetNextBatch(out string batchIdentifier, out string? nextBatchIdentifier, long? totalTilesCount)
            {
                lock (this._lock)
                {
                    this.WritesBeforeEachRead.Add(this.Target?.Writes ?? 0);
                    batchIdentifier = this._batches.Count.ToString();
                    nextBatchIdentifier = null;
                    return this._batches.Count > 0 ? this._batches.Dequeue() : new List<Tile>();
                }
            }

            public void UpdateTiles(IEnumerable<Tile> tiles)
            {
                this.BeforeWrite?.Invoke();
                lock (this._lock)
                {
                    this.Written.AddRange(tiles);
                    this.Log.Add(new LogEntry("write", -1));
                    Interlocked.Increment(ref this._writes);
                }
            }

            public long TileCount() => this._tileCount;
            public bool Exists() => true;
            public void Reset() { }
            public void setBatchIdentifier(string batchIdentifier) { }
            public bool TileExists(Coord coord) => false;
            public bool TileExists(Tile tile) => false;
            public void Wrapup() { }
            public void Dispose() { }
        }
    }
}
