using ImageMagick;
using MergerLogic.ImageProcessing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MergerLogicUnitTests.ImageProcessing
{
    [TestClass]
    [TestCategory("unit")]
    [TestCategory("imageProcessing")]
    [DeploymentItem(@"../../../ImageProcessing/TestImages")]
    public class ImageFormatterTest
    {
        #region ConvertToFormat

        public static IEnumerable<object[]> GetConvertToFormatTestParameters()
        {
            yield return new object[] {
                File.ReadAllBytes("1.png"),
                TileFormat.Jpeg,
                false,
            };

            yield return new object[] {
                File.ReadAllBytes("2.png"),
                TileFormat.Png,
                true,
            };

            yield return new object[] {
                File.ReadAllBytes("3.jpeg"),
                TileFormat.Png,
                false,
            };

            yield return new object[] {
                File.ReadAllBytes("4.jpeg"),
                TileFormat.Jpeg,
                true,
            };

            yield return new object[] {
                File.ReadAllBytes("5_8bit.png"),
                TileFormat.Png,
                true,
            };

            yield return new object[] {
                File.ReadAllBytes("5_24bit.png"),
                TileFormat.Png,
                true,
            };

            yield return new object[] {
                File.ReadAllBytes("5_32bit.png"),
                TileFormat.Png,
                true,
            };

            yield return new object[] {
                File.ReadAllBytes("5_64bit.png"),
                TileFormat.Png,
                true,
            };
        }

        [TestMethod]
        [TestCategory("ConvertToFormat")]
        [DynamicData(nameof(GetConvertToFormatTestParameters), DynamicDataSourceType.Method)]
        public void ConvertToFormat(byte[] tileBytes, TileFormat expectedTileFormat, bool expectedUnchanged)
        {
            var resultTile = ImageFormatter.ConvertToFormat(tileBytes, expectedTileFormat);
            var resultFormat = ImageFormatter.GetTileFormat(resultTile);

            Assert.IsNotNull(resultTile);
            Assert.AreEqual(expectedTileFormat, resultFormat);

            if (expectedUnchanged)
            {
                CollectionAssert.AreEqual(tileBytes, resultTile);
            }
        }

        #endregion

        #region GetTileFormat

        public static IEnumerable<object?[]> GetTileFormatTestParameters()
        {
            yield return new object[] {
                File.ReadAllBytes("1.png"),
                TileFormat.Png,
            };

            yield return new object[] {
                File.ReadAllBytes("3.jpeg"),
                TileFormat.Jpeg,
            };

            yield return new object?[] {
                File.ReadAllBytes("invalid_image"),
                null,
            };

            yield return new object[] {
                File.ReadAllBytes("5_8bit.png"),
                TileFormat.Png,
            };

            yield return new object[] {
                File.ReadAllBytes("5_24bit.png"),
                TileFormat.Png,
            };

            yield return new object[] {
                File.ReadAllBytes("5_32bit.png"),
                TileFormat.Png,
            };

            yield return new object[] {
                File.ReadAllBytes("5_64bit.png"),
                TileFormat.Png,
            };
        }
        [TestMethod]
        [TestCategory("GetTileFormat")]
        [DynamicData(nameof(GetTileFormatTestParameters), DynamicDataSourceType.Method)]
        public void GetTileFormat(byte[] tileBytes, TileFormat? expectedResultFormat)
        {
            var resultFormat = ImageFormatter.GetTileFormat(tileBytes);

            if (expectedResultFormat is null)
            {
                Assert.IsNull(resultFormat);
            }
            else
            {
                Assert.IsNotNull(resultFormat);
                Assert.AreEqual(expectedResultFormat, resultFormat);
            }
        }

        #endregion

        #region TryGetSize

        public static IEnumerable<object[]> GetTryGetSizeTestParameters()
        {
            foreach (string path in Directory.GetFiles(".", "*.png").Concat(Directory.GetFiles(".", "*.jpeg")))
            {
                yield return new object[] { path };
            }
        }

        [TestMethod]
        [TestCategory("TryGetSize")]
        [DynamicData(nameof(GetTryGetSizeTestParameters), DynamicDataSourceType.Method)]
        public void TryGetSizeMatchesImageMagick(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            var info = new MagickImageInfo(bytes);

            bool found = ImageFormatter.TryGetSize(bytes, ImageFormatter.GetTileFormat(bytes)!.Value, out int width, out int height);

            Assert.IsTrue(found);
            Assert.AreEqual(info.Width, width);
            Assert.AreEqual(info.Height, height);
        }

        [TestMethod]
        [TestCategory("TryGetSize")]
        [DataRow(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, TileFormat.Png)]
        [DataRow(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }, TileFormat.Jpeg)]
        public void TryGetSizeRejectsTruncatedHeaders(byte[] bytes, TileFormat format)
        {
            Assert.IsFalse(ImageFormatter.TryGetSize(bytes, format, out _, out _));
        }

        [TestMethod]
        [TestCategory("TryGetSize")]
        public void TryGetSizeRejectsAPngWhoseFirstChunkIsNotIhdr()
        {
            byte[] bytes = File.ReadAllBytes("1.png");
            bytes[12] = (byte)'X';

            Assert.IsFalse(ImageFormatter.TryGetSize(bytes, TileFormat.Png, out _, out _));
        }

        [TestMethod]
        [TestCategory("TryGetSize")]
        [DataRow(0, 256)]
        [DataRow(256, 0)]
        public void TryGetSizeRejectsAZeroJpegDimension(int width, int height)
        {
            byte[] bytes = { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x11, 0x08, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 0x03, 0, 0, 0, 0 };

            Assert.IsFalse(ImageFormatter.TryGetSize(bytes, TileFormat.Jpeg, out _, out _));
        }

        [TestMethod]
        [TestCategory("TryGetSize")]
        public void TryGetSizeSkipsJpegFillBytesAndSegmentsBeforeTheFrame()
        {
            byte[] bytes =
            {
                0xFF, 0xD8,
                0xFF, 0xE0, 0x00, 0x04, 0xAA, 0xBB,
                0xFF, 0xFF,
                0xFF, 0xC2, 0x00, 0x11, 0x08, 0x01, 0x00, 0x00, 0x80, 0x03, 0, 0, 0, 0,
            };

            Assert.IsTrue(ImageFormatter.TryGetSize(bytes, TileFormat.Jpeg, out int width, out int height));
            Assert.AreEqual(128, width);
            Assert.AreEqual(256, height);
        }

        [TestMethod]
        [TestCategory("TryGetSize")]
        public void TryGetSizeReadsAProgressiveJpegLikeImageMagick()
        {
            using var image = new MagickImage(MagickColors.Red, 256, 128) { Format = MagickFormat.Jpeg, Interlace = Interlace.Plane };
            byte[] bytes = image.ToByteArray();

            Assert.IsTrue(ImageFormatter.TryGetSize(bytes, TileFormat.Jpeg, out int width, out int height));
            Assert.AreEqual(256, width);
            Assert.AreEqual(128, height);
        }

        #endregion
    }
}
