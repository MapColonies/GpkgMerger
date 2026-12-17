using ImageMagick;

namespace MergerLogic.Utils
{
    public class ImageUtils
    {
        private static readonly int allowedPixelSize = 256;
        public static bool IsTransparent(MagickImage image)
        {
            return image.HasAlpha && !image.IsOpaque;
        }

        public static bool IsFullyTransparent(MagickImage image)
        {
            if (!image.HasAlpha)
            {
                return false;
            }

            using var pixels = image.GetPixelsUnsafe();
            byte[] alpha = pixels.ToByteArray("A")!;
            return Array.TrueForAll(alpha, a => a == 0);
        }

        public static void ValidateTileSize(int width, int height)
        {
            if (width != allowedPixelSize || height != allowedPixelSize)
            {
                throw new ArgumentException($"The image dimensions ({width}x{height}) does not match the allowed size ({allowedPixelSize}x{allowedPixelSize})");
            }
        }

        // public static bool IsEmpty(MagickImage image)
        // {
        //     using var pixels = image.GetPixels();
        //     // Check pixels to see if all are white or black
        //     // From: https://stackoverflow.com/questions/3064854/determine-if-alpha-channel-is-used-in-an-image
        //     var colors = pixels.Select(pixel => pixel.ToColor()).ToList();
        //     return colors.All(color => (MagickColor)color == MagickColors.White) || 
        //            colors.All(color => (MagickColor)color == MagickColors.Black);
        // }
    }
}
