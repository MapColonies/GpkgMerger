using ImageMagick;
using MergerLogic.Utils;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;
using System.IO;

namespace MergerLogicUnitTests.Utils
{
  [TestClass]
  [TestCategory("unit")]
  [TestCategory("imageProcessing")]
  [TestCategory("ImageUtils")]
  [DeploymentItem(@"../../../Utils/TestData")]
  public class ImageUtilsTest
  {
    #region IsTransparent

    public static IEnumerable<object[]> GetIsTransparentTestParameters()
    {
      yield return new object[] {
        File.ReadAllBytes("full_transparent.png"),
        true,
      };

      yield return new object[] {
        File.ReadAllBytes("partial_transparent.png"),
        true,
      };

      yield return new object[] {
        File.ReadAllBytes("no_transparency.png"),
        false,
      };

      yield return new object[] {
        File.ReadAllBytes("no_transparency.jpeg"),
        false,
      };
    }

    [TestMethod]
    [DynamicData(nameof(GetIsTransparentTestParameters), DynamicDataSourceType.Method)]
    public void IsTransparent(byte[] imageBytes, bool expectedResult)
    {
      using (var image = new MagickImage(imageBytes))
      {
        var result = ImageUtils.IsTransparent(image);
        Assert.AreEqual(expectedResult, result);
      }
    }

    #endregion

    #region IsFullyTransparent

    public static IEnumerable<object[]> GetIsFullyTransparentTestParameters()
    {
      yield return new object[] {
        File.ReadAllBytes("full_transparent.png"),
        true,
      };

      yield return new object[] {
        File.ReadAllBytes("partial_transparent.png"),
        false,
      };

      yield return new object[] {
        File.ReadAllBytes("no_transparency.png"),
        false,
      };

      yield return new object[] {
        File.ReadAllBytes("no_transparency.jpeg"),
        false,
      };
    }

    [TestMethod]
    [DynamicData(nameof(GetIsFullyTransparentTestParameters), DynamicDataSourceType.Method)]
    public void IsFullyTransparent(byte[] imageBytes, bool expectedResult)
    {
      using (var image = new MagickImage(imageBytes))
      {
        var result = ImageUtils.IsFullyTransparent(image);
        Assert.AreEqual(expectedResult, result);
      }
    }

    #endregion

    #region alpha edge cases

    [TestMethod]
    public void OpaqueImageWithAlphaChannel_IsNotTransparent()
    {
      using var image = new MagickImage(MagickColors.Red, 16, 16);
      image.Alpha(AlphaOption.Set);

      Assert.IsTrue(image.HasAlpha);
      Assert.IsFalse(ImageUtils.IsTransparent(image));
      Assert.IsFalse(ImageUtils.IsFullyTransparent(image));
    }

    [TestMethod]
    public void GrayscaleAlpha_PartlyTransparent_IsTransparentButNotFully()
    {
      using var image = new MagickImage(MagickColors.Transparent, 16, 16);
      new Drawables().FillColor(MagickColors.Gray).Rectangle(0, 0, 3, 3).Draw(image);
      image.ColorType = ColorType.GrayscaleAlpha;

      Assert.IsTrue(ImageUtils.IsTransparent(image));
      Assert.IsFalse(ImageUtils.IsFullyTransparent(image));
    }

    [TestMethod]
    public void GrayscaleAlpha_FullyTransparent_IsFullyTransparent()
    {
      using var image = new MagickImage(MagickColors.Transparent, 16, 16);
      image.ColorType = ColorType.GrayscaleAlpha;

      Assert.IsTrue(ImageUtils.IsTransparent(image));
      Assert.IsTrue(ImageUtils.IsFullyTransparent(image));
    }

    #endregion
  }
}
