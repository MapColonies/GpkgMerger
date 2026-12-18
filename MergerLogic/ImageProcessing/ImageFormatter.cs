using ImageMagick;
using System.Buffers.Binary;
using System.Runtime.Serialization;

namespace MergerLogic.ImageProcessing
{
    public enum TileFormat
    {
        [EnumMember(Value = "jpeg")] Jpeg,
        [EnumMember(Value = "png")] Png,
    }

    public class TileFormatStrategy {
        public enum FormatStrategy {
            [EnumMember(Value = "fixed")] Fixed,
            [EnumMember(Value = "mixed")] Mixed,
        }

        private FormatStrategy _strategy;
        private TileFormat _format;

        public TileFormatStrategy(TileFormat format, FormatStrategy strategy = FormatStrategy.Fixed)
        {
            this._strategy = strategy;
            this._format = format;
        }

        public TileFormat ApplyStrategy(TileFormat format) {
            if (this._strategy == FormatStrategy.Fixed) {
                return this._format;
            }

            return format;
        }
    }

    public class ImageFormatter
    {
        public static byte[] ConvertToFormat(byte[] tile, TileFormat format)
        {
            TileFormat? currentFormat = GetTileFormat(tile);
            if (currentFormat != format)
            {
                using (var image = new MagickImage(tile))
                {
                    ConvertToFormat(image, format);
                    return image.ToByteArray();
                }
            }

            return tile;
        }

        public static void ConvertToFormat(IMagickImage image, TileFormat format)
        {
            switch (format)
            {
                case TileFormat.Jpeg:
                    image.Format = MagickFormat.Jpeg;
                    break;
                case TileFormat.Png:
                    image.Format = MagickFormat.Png32;
                    break;
            }
        }

        public static TileFormat? GetTileFormat(byte[] tile)
        {
            if (tile is null)
            {
                return null;
            }

            //files magic values: https://en.wikipedia.org/wiki/List_of_file_signatures

            //check if magic is png
            if (tile[0] == 0x89 && tile[1] == 0x50 && tile[2] == 0x4E && tile[3] == 0x47 &&
                tile[4] == 0x0D && tile[5] == 0x0A && tile[6] == 0x1A && tile[7] == 0x0A)
            {
                return TileFormat.Png;
            }
            //check if magic is jpeg
            else if (tile[0] == 0xFF && tile[1] == 0xD8 && tile[2] == 0xFF && tile[3] == 0xDB)
            {
                return TileFormat.Jpeg;
            }
            else if (tile[0] == 0xFF && tile[1] == 0xD8 && tile[2] == 0xFF && tile[3] == 0xE0)
            {
                return TileFormat.Jpeg;
            }
            else if (tile[0] == 0xFF && tile[1] == 0xD8 && tile[2] == 0xFF && tile[3] == 0xEE)
            {
                return TileFormat.Jpeg;
            }
            else if (tile[0] == 0xFF && tile[1] == 0xD8 && tile[2] == 0xFF && tile[3] == 0xE1 &&
                     tile[6] == 0x45 && tile[7] == 0x78 && tile[8] == 0x69 && tile[9] == 0x66 &&
                     tile[10] == 0x00 && tile[11] == 0x00)
            {
                return TileFormat.Jpeg;
            }

            return null;
        }

        public static bool TryGetSize(byte[] tile, TileFormat format, out int width, out int height)
        {
            width = height = 0;
            if (format == TileFormat.Png)
            {
                if (tile.Length < 24 || tile[12] != 'I' || tile[13] != 'H' || tile[14] != 'D' || tile[15] != 'R')
                {
                    return false;
                }
                width = BinaryPrimitives.ReadInt32BigEndian(tile.AsSpan(16));
                height = BinaryPrimitives.ReadInt32BigEndian(tile.AsSpan(20));
                return width > 0 && height > 0;
            }

            int i = 2;
            while (i + 9 < tile.Length && tile[i] == 0xFF)
            {
                byte marker = tile[i + 1];
                bool isStartOfFrame = marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
                if (isStartOfFrame)
                {
                    height = BinaryPrimitives.ReadUInt16BigEndian(tile.AsSpan(i + 5));
                    width = BinaryPrimitives.ReadUInt16BigEndian(tile.AsSpan(i + 7));
                    // A zero height means it is set later in a DNL segment, which only a decoder finds.
                    return width > 0 && height > 0;
                }
                if (marker == 0xFF)
                {
                    i++;
                }
                else if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD9))
                {
                    i += 2;
                }
                else
                {
                    i += 2 + BinaryPrimitives.ReadUInt16BigEndian(tile.AsSpan(i + 2));
                }
            }
            return false;
        }

        public static TileFormat? GetTileFormat(IMagickImage<byte> image) {
            if(image.IsOpaque) {
                image.Format = MagickFormat.Jpeg;
            }

            if (image.Format == MagickFormat.Jpg || image.Format == MagickFormat.Jpeg) {
                return TileFormat.Jpeg;
            }

            if (image.Format == MagickFormat.Png) {
                return TileFormat.Png;
            }

            return null;
        }

        public static void RemoveImageDateAttributes(IMagickImage? image)
        {
            if (image == null)
            {
                return;
            }

            image.RemoveAttribute("date:timestamp");
            image.RemoveAttribute("date:modify");
            image.RemoveAttribute("date:create");
        }
    }
}
