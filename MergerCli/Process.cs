using MergerCli.Utils;
using MergerLogic.Batching;
using MergerLogic.DataTypes;
using MergerLogic.ImageProcessing;
using MergerLogic.Utils;
using Microsoft.Extensions.Logging;
using System.Reflection;
using static MergerLogic.ImageProcessing.TileFormatStrategy;

namespace MergerCli
{
    internal class Process : IProcess
    {
        private readonly IConfigurationManager _configManager;
        private readonly ITileMerger _tileMerger;
        private readonly ILogger _logger;
        private TileFormatStrategy _tileFormatStrategy;
        static readonly object _locker = new object();

        public Process(IConfigurationManager configuration, ITileMerger tileMerger, ILogger<Process> logger)
        {
            this._configManager = configuration;
            this._tileMerger = tileMerger;
            this._logger = logger;

            FormatStrategy outputFormatStrategy = this._configManager.GetConfiguration<FormatStrategy>("TILE", "outputFormatStrategy");
            TileFormat outputFormat = this._configManager.GetConfiguration<TileFormat>("TILE", "outputFormat");
            this._tileFormatStrategy = new TileFormatStrategy(outputFormat, outputFormatStrategy);
        }

        public void Start(IData baseData, IData newData, BatchStatusManager batchStatusManager)
        {
            long totalTileCount = newData.TileCount();
            batchStatusManager.InitializeLayer(newData.Path);
            long tileProgressCount = 0;
            bool resumeMode = false;
            string? resumeBatchIdentifier = batchStatusManager.GetLayerBatchIdentifier(newData.Path);
            if (resumeBatchIdentifier != null)
            {
                resumeMode = true;
                this._logger.LogDebug($"[{MethodBase.GetCurrentMethod()?.Name}] Resume mode activated, resume batchId: {resumeBatchIdentifier}");

                // Set strategy from status manager
                this._tileFormatStrategy = new TileFormatStrategy(batchStatusManager.Format, batchStatusManager.Strategy);

                // fix resume progress bug for gpkg, fs and web, fixing it for s3 requires storing additional data.
                if (newData.Type != DataType.S3)
                {
                    long totalCompletedTiles = batchStatusManager.GetTotalCompletedTiles(newData.Path);
                    tileProgressCount = totalCompletedTiles;
                }
            }

            this._logger.LogInformation($"[{MethodBase.GetCurrentMethod()?.Name}] Total amount of tiles to merge: {totalTileCount - tileProgressCount}");
            
            Run(baseData, newData, batchStatusManager,
                tileProgressCount, totalTileCount, resumeBatchIdentifier, resumeMode);
            
            batchStatusManager.CompleteLayer(newData.Path);
            newData.Reset();
            // base data wrap up is in program as the same base data object is used in multiple calls 
        }

        private (List<Tile> newTiles, string currentBatchIdentifier) ManageBatchIdentifier(BatchStatusManager batchStatusManager, IData newData, string? resumeBatchIdentifier, long totalTileCount, ref bool resumeMode)
        {
            lock (_locker)
            {
                if (resumeMode)
                {
                    var incompleteBatches = batchStatusManager.GetBatches(newData.Path);
                    if (incompleteBatches != null && incompleteBatches.All(batch => batch.Value == true))
                    {
                        resumeMode = false;

                        if (resumeBatchIdentifier != null)
                        {
                            newData.setBatchIdentifier(resumeBatchIdentifier);
                        }
                    }
                    
                    var incompleteBatch = batchStatusManager.GetFirstIncompleteBatch(newData.Path);
                    if (incompleteBatch is not null)
                    {
                        newData.setBatchIdentifier(incompleteBatch.Value.Key);
                    }
                }

                List<Tile> newTiles = newData.GetNextBatch(out string? currentBatchIdentifier, out string? nextBatchIdentifier, totalTileCount);
                
                if (!resumeMode && newTiles.Count != 0)
                {
                    batchStatusManager.AssignBatch(newData.Path, currentBatchIdentifier);
                    batchStatusManager.SetCurrentBatch(newData.Path, nextBatchIdentifier);
                }
                
                return (newTiles, currentBatchIdentifier);
            }
        }
        
        private List<Tile> MergeBatch(IData baseData, List<Tile> newTiles, Task previousWrite, int numOfThreads)
        {
            bool uploadOnly = baseData.IsNew || this._configManager.GetConfiguration<bool>("GENERAL", "uploadOnly");
            bool shouldUpscale = !uploadOnly;
            var mergedTiles = new Tile?[newTiles.Count];

            // Tiles of one batch only read the target, which is written after the whole batch, so they merge in parallel.
            Parallel.For(0, newTiles.Count, new ParallelOptions { MaxDegreeOfParallelism = numOfThreads }, i =>
            {
                var newTile = newTiles[i];
                var targetCoords = newTile.GetCoord();
                List<CorrespondingTileBuilder> correspondingTileBuilders = new List<CorrespondingTileBuilder>()
                {
                    // Only tiles with transparency read the target, and they must see the previous batch written.
                    () =>
                    {
                        previousWrite.Wait();
                        return baseData.GetCorrespondingTile(targetCoords, shouldUpscale);
                    },
                    () => newTile
                };

                mergedTiles[i] = this._tileMerger.MergeTiles(correspondingTileBuilders, targetCoords, this._tileFormatStrategy, uploadOnly);
            });

            return mergedTiles.OfType<Tile>().ToList();
        }

        // Batches merge in order: a batch can upscale from lower-zoom tiles that earlier batches wrote to the target.
        private void Run(IData baseData, IData newData,
            BatchStatusManager batchStatusManager, long tileProgressCount, long totalTileCount, string? resumeBatchIdentifier, bool resumeMode)
        {
            var numOfThreads = this._configManager.GetConfiguration<int>("GENERAL", "parallel", "numOfThreads");
            // ParallelOptions rejects 0; non-positive means one thread per core, as in MergerService.
            numOfThreads = numOfThreads > 0 ? numOfThreads : Environment.ProcessorCount;
            Task writing = Task.CompletedTask;
            Task<(List<Tile> newTiles, string currentBatchIdentifier)>? reading = null;
            Func<(List<Tile> newTiles, string currentBatchIdentifier)> readBatch = () =>
                ManageBatchIdentifier(batchStatusManager, newData, resumeBatchIdentifier, totalTileCount, ref resumeMode);

            try
            {
                (List<Tile> newTiles, string currentBatchIdentifier) batch = tileProgressCount != totalTileCount ? readBatch() : (new List<Tile>(), "");
                while (batch.newTiles.Count != 0)
                {
                    // Resume picks its next batch from the batches marked complete, so it must wait for this batch's write.
                    reading = resumeMode ? null : Task.Run(readBatch);

                    List<Tile> tiles = this.MergeBatch(baseData, batch.newTiles, writing, numOfThreads);
                    tileProgressCount += tiles.Count;
                    long batchProgress = tileProgressCount;

                    writing.Wait();
                    string batchIdentifier = batch.currentBatchIdentifier;
                    writing = Task.Run(() =>
                    {
                        baseData.UpdateTiles(tiles);
                        this._logger.LogInformation($"[{nameof(Run)}] Tile Count: {batchProgress} / {totalTileCount}");
                        batchStatusManager.CompleteBatch(newData.Path, batchIdentifier, batchProgress);
                    });

                    var next = reading?.Result;
                    reading = null;
                    if (tileProgressCount == totalTileCount)
                    {
                        break;
                    }
                    if (next is null)
                    {
                        writing.Wait();
                        next = readBatch();
                    }
                    batch = next.Value;
                }
                writing.Wait();
            }
            finally
            {
                // On failure the caller saves the status and disposes the layers, so nothing may still be using them.
                Task.WhenAll(writing, reading ?? Task.CompletedTask).ContinueWith(_ => { }).Wait();
            }
        }
        
        public void Validate(IData baseData, IData newData, string? incompleteBatchIdentifier)
        {
            List<Tile> newTiles;
            bool hasSameTiles = true;

            long totalTileCount = newData.TileCount();
            long tilesChecked = 0;
            this._logger.LogInformation($"[{MethodBase.GetCurrentMethod()?.Name}] Base tile Count: {baseData.TileCount()}, New tile count: {totalTileCount}");

            do
            {
                newTiles = newData.GetNextBatch(out _, out _, totalTileCount);

                int baseMatchCount = 0;
                int newTileCount = 0;
                for (int i = 0; i < newTiles.Count; i++)
                {
                    Tile newTile = newTiles[i];
                    bool baseTileExists = baseData.TileExists(newTile.GetCoord());

                    if (baseTileExists)
                    {
                        ++baseMatchCount;
                    }
                    else
                    {
                        this._logger.LogError($"[{MethodBase.GetCurrentMethod()?.Name}] Missing tile: {newTile}");
                    }
                }

                newTileCount += newTiles.Count;
                tilesChecked += newTiles.Count;
                this._logger.LogInformation($"[{MethodBase.GetCurrentMethod()?.Name}] Total tiles checked: {tilesChecked}/{totalTileCount}");
                hasSameTiles = newTileCount == baseMatchCount;
            } while (hasSameTiles && newTiles.Count > 0);

            newData.Reset();

            this._logger.LogInformation($"[{MethodBase.GetCurrentMethod()?.Name}] Target's valid: {hasSameTiles}");
        }
    }
}
