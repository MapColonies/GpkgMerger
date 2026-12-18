using ImageMagick;
using MergerLogic.Batching;
using MergerLogic.DataTypes;
using MergerLogic.ImageProcessing;
using MergerLogic.Monitoring.Metrics;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MergerLogicUnitTests.ImageProcessing
{
    [TestClass]
    [TestCategory("unit")]
    [TestCategory("imageProcessing")]
    [DeploymentItem(@"../../../ImageProcessing/TestImages")]
    public class TileMergerTest
    {

        #region mocks

        private MockRepository _mockRepository;

        private TileMerger _testTileMerger;

        #endregion

        [TestInitialize]
        public void BeforeEach()
        {
            this._mockRepository = new MockRepository(MockBehavior.Loose);

            var metricsProviderMock = this._mockRepository.Create<IMetricsProvider>();
            var tileScalerLoggerMock = this._mockRepository.Create<ILogger<TileScaler>>();
            var tileMergerLoggerMock = this._mockRepository.Create<ILogger<TileMerger>>();

            var testTileScaler = new TileScaler(metricsProviderMock.Object, tileScalerLoggerMock.Object);
            this._testTileMerger = new TileMerger(testTileScaler, tileMergerLoggerMock.Object);
        }

        #region MergeTiles

        public static IEnumerable<object[]> GetMergeTilesTestParameters()
        {
            var targetCoordLowZoom = new Coord(5, 0, 0);
            var targetCoordMediumZoom = new Coord(14, 0, 0);
            var targetCoordHighZoom = new Coord(15, 0, 0);

            #region Regular merge test cases
            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, false,
                File.ReadAllBytes("2_1_merged.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, false,
                File.ReadAllBytes("3_1_merged.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, false,
                File.ReadAllBytes("3.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("4.jpeg"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, false,
                File.ReadAllBytes("3_4_merged.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png), TileFormat.Png, false,
                File.ReadAllBytes("2_1_merged.png"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Png, false, File.ReadAllBytes("2_1_merged.png"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Png, false, File.ReadAllBytes("2_1_merged.png"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Jpeg, false, File.ReadAllBytes("3_1_merged.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("4.jpeg"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Jpeg, false, File.ReadAllBytes("3_4_merged.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("5.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("5.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Jpeg, false, File.ReadAllBytes("5.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordLowZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, false,
                File.ReadAllBytes("3_1_merged_upscaled_5_15.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordMediumZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, false,
                File.ReadAllBytes("3_1_merged_upscaled_14_15.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("4.jpeg"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, false,
                File.ReadAllBytes("4.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Jpeg, false, File.ReadAllBytes("3_2_1_merged.jpeg"),
            };
            #endregion

            #region Test cases for grayscale
            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("grayscale_paletted.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("6_rgb.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Jpeg, false, File.ReadAllBytes("grayscale_paletted_6_rgb_merged.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("grayscale_paletted.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("6_paletted.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Jpeg, false, File.ReadAllBytes("grayscale_paletted_6_paletted_merged.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("grayscale_rgb.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("6_rgb.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Jpeg, false, File.ReadAllBytes("grayscale_rgb_6_rgb_merged.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("grayscale_rgb.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("6_paletted.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Jpeg, false, File.ReadAllBytes("grayscale_rgb_6_paletted_merged.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("grayscale.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("6_paletted.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Jpeg, false, File.ReadAllBytes("grayscale_6_paletted_merged.jpeg"),
            };
            #endregion

            #region Test cases for ignoring target
            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, true,
                File.ReadAllBytes("1.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, true,
                File.ReadAllBytes("1.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, true,
                File.ReadAllBytes("3.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("4.jpeg"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, true,
                File.ReadAllBytes("4.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png), TileFormat.Png, true,
                File.ReadAllBytes("1.png"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Png, true, File.ReadAllBytes("1.png"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Png, true, File.ReadAllBytes("1.png"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Png, true, File.ReadAllBytes("1.png"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, true,
                File.ReadAllBytes("2_1_merged.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, true,
                File.ReadAllBytes("3_1_merged.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, true,
                File.ReadAllBytes("3.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("4.jpeg"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Jpeg), TileFormat.Jpeg, true,
                File.ReadAllBytes("4.jpeg"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png), TileFormat.Png, true,
                File.ReadAllBytes("2_1_merged.png"),
            };

            yield return new object[] {
                new Tile[] {
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("3.jpeg")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("2.png")),
                    new Tile(targetCoordHighZoom, File.ReadAllBytes("1.png"))
                }, targetCoordHighZoom, new TileFormatStrategy(TileFormat.Png, TileFormatStrategy.FormatStrategy.Mixed),
                TileFormat.Png, true, File.ReadAllBytes("2_1_merged.png"),
            };
            #endregion
        }

        [TestMethod]
        [TestCategory("MergeTiles")]
        [DynamicData(nameof(GetMergeTilesTestParameters), DynamicDataSourceType.Method)]
        public void MergeTiles(Tile[] tiles, Coord targetCoord, TileFormatStrategy strategy, TileFormat expectedForamt, bool uploadOnly, byte[] expectedTileBytes)
        {
            var tileBuilders = tiles.Select<Tile, CorrespondingTileBuilder>(tile => () => tile).ToList();
            var result = this._testTileMerger.MergeTiles(tileBuilders, targetCoord, strategy, uploadOnly);

            Assert.IsNotNull(result);
            Assert.AreEqual(expectedForamt, result.Format);
            CollectionAssert.AreEqual(expectedTileBytes, result.GetImageBytes());
        }

        [TestMethod]
        [TestCategory("MergeTiles")]
        public void MergeTiles_FixedJpegWithTransparencyMatchesConvertingThePngResult()
        {
            var coord = new Coord(15, 0, 0);
            var tileBuilders = new List<CorrespondingTileBuilder>
            {
                () => new Tile(coord, TransparentPngWithSquare(MagickColors.Red, 0)),
                () => new Tile(coord, TransparentPngWithSquare(MagickColors.Blue, 100)),
            };

            var jpeg = this._testTileMerger.MergeTiles(tileBuilders, coord, new TileFormatStrategy(TileFormat.Jpeg), false);
            var png = this._testTileMerger.MergeTiles(tileBuilders, coord, new TileFormatStrategy(TileFormat.Png), false);
            png!.ConvertToFormat(TileFormat.Jpeg);

            Assert.AreEqual(TileFormat.Jpeg, jpeg!.Format);
            CollectionAssert.AreEqual(png.GetImageBytes(), jpeg.GetImageBytes());
        }

        public static IEnumerable<object[]> GetFlattenComparisonParameters()
        {
            byte[] red = TransparentPngWithSquare(MagickColors.Red, 0);
            byte[] blue = TransparentPngWithSquare(MagickColors.Blue, 100);
            byte[] green = TransparentPngWithSquare(new MagickColor(0, 255, 0, 128), 50);
            byte[] opaque = File.ReadAllBytes("3.jpeg");

            foreach (var format in new[] { TileFormat.Png, TileFormat.Jpeg })
            {
                yield return new object[] { "two transparent", new[] { red, blue }, format };
                yield return new object[] { "transparent over opaque", new[] { opaque, blue }, format };
                yield return new object[] { "three transparent", new[] { red, blue, green }, format };
                yield return new object[] { "two transparent over opaque", new[] { opaque, red, green }, format };
            }
        }

        [TestMethod]
        [TestCategory("MergeTiles")]
        [DynamicData(nameof(GetFlattenComparisonParameters), DynamicDataSourceType.Method)]
        public void MergeTiles_MatchesFlatteningTheLayers(string layers, byte[][] bottomFirstLayers, TileFormat format)
        {
            var coord = new Coord(15, 0, 0);
            var tileBuilders = bottomFirstLayers.Select<byte[], CorrespondingTileBuilder>(bytes => () => new Tile(coord, bytes)).ToList();

            var result = this._testTileMerger.MergeTiles(tileBuilders, coord, new TileFormatStrategy(format), false);

            using var collection = new MagickImageCollection();
            foreach (var bytes in bottomFirstLayers)
            {
                collection.Add(new MagickImage(bytes) { ColorSpace = ColorSpace.sRGB });
            }
            using var flattened = collection.Flatten(MagickColor.FromRgba(0, 0, 0, 0));
            ImageFormatter.RemoveImageDateAttributes(flattened);
            flattened.ColorSpace = ColorSpace.sRGB;
            flattened.ColorType = flattened.HasAlpha ? ColorType.TrueColorAlpha : ColorType.TrueColor;
            var expected = new Tile(coord, flattened);
            expected.ConvertToFormat(format);

            Assert.AreEqual(format, result!.Format);
            // PNG output carries its encode time, so compare pixels rather than bytes.
            CollectionAssert.AreEqual(Pixels(expected), Pixels(result));
        }

        private static byte[] Pixels(Tile tile)
        {
            using var image = new MagickImage(tile.GetImageBytes());
            return image.GetPixels().ToByteArray(PixelMapping.RGBA)!;
        }

        private static byte[] TransparentPngWithSquare(MagickColor color, int offset)
        {
            using var image = new MagickImage(MagickColors.Transparent, 256, 256) { Format = MagickFormat.Png };
            new Drawables().FillColor(color).Rectangle(offset, offset, offset + 99, offset + 99).Draw(image);
            return image.ToByteArray();
        }

        #endregion
    }
}
