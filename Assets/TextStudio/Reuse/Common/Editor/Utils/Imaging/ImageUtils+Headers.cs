using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ImpossibleRobert.Common
{
    // Pixel sizes read from file headers without decoding the image. Every reader is bounded and safe to call from background threads.
    public static partial class ImageUtils
    {
        /// <summary>File types whose pixel size <see cref="TryGetHeaderDimensions"/> reads from the file header without decoding the image.</summary>
        public static readonly IReadOnlyList<string> HEADER_DIMENSION_TYPES = Array.AsReadOnly(new[]
        {
            "png", "jpg", "jpeg", "bmp", "gif", "tga", "tif", "tiff", "psd", "psb", "exr", "hdr", "webp", "dds", "ico"
        });

        private static readonly HashSet<string> HeaderDimensionTypes = new HashSet<string>(HEADER_DIMENSION_TYPES, StringComparer.OrdinalIgnoreCase);

        // Larger values in formats with wide size fields come from damaged headers, not from images.
        private const int MAX_HEADER_DIMENSION = 1 << 20;
        private const int MAX_EXR_ATTRIBUTES = 1024;
        private const int MAX_HDR_HEADER_BYTES = 16384;
        private const int MAX_ICO_IMAGES = 256;
        private const int MAX_TIFF_ENTRIES = 4096;
        private const long MAX_DECODE_BYTES = 1L << 30;

        internal readonly struct ImageHeader
        {
            internal readonly string Type;
            internal readonly int Width;
            internal readonly int Height;
            internal readonly bool HasValidDimensions;
            private readonly int _bytesPerPixel;

            internal ImageHeader(string type, int width, int height, int bytesPerPixel, bool hasValidDimensions)
            {
                Type = type;
                Width = width;
                Height = height;
                _bytesPerPixel = bytesPerPixel;
                HasValidDimensions = hasValidDimensions;
            }

            internal long EstimatedBytes
            {
                get
                {
                    if (Width <= 0 || Height <= 0) return 0;
                    // A pair of int-sized dimensions fits in a long, but its byte count need not.
                    long pixels = (long)Width * Height;
                    return pixels > long.MaxValue / _bytesPerPixel ? long.MaxValue : pixels * _bytesPerPixel;
                }
            }

            internal bool ExceedsDecodeBudget => EstimatedBytes > MAX_DECODE_BYTES;

            internal bool SkipDecode(string file)
            {
                if (!ExceedsDecodeBudget) return false;
                if (LogImageOperations) Debug.LogWarning($"Skipping image decode for '{file}': {Width}x{Height} exceeds the 1 GiB decoded image budget ({_bytesPerPixel} bytes per pixel).");
                return true;
            }
        }

        /// <summary>True when the source header identifies an image whose estimated decoded pixels exceed 1 GiB. Recognizes file signatures in extensionless package entries. An unknown header leaves the existing decoder fallback available.</summary>
        public static bool ExceedsImageDecodeBudget(string file, string type = null)
        {
            return ReadDecodeHeader(file, type).ExceedsDecodeBudget;
        }

        /// <summary>Checks encoded image bytes before a preview decoder or its in-memory fallback allocates pixels.</summary>
        public static bool ExceedsImageDecodeBudget(byte[] encoded, string type)
        {
            if (encoded == null) return false;
            using MemoryStream stream = new MemoryStream(encoded, false);
            return ReadImageHeader(stream, type, true).ExceedsDecodeBudget;
        }

        /// <summary>Estimates the decoded RGBA buffer from the header, in bytes, for scheduling worker memory. Returns zero for unknown headers and saturates at Int64.MaxValue.</summary>
        public static long EstimateImageDecodeBytes(string file, string type = null)
        {
            return ReadDecodeHeader(file, type).EstimatedBytes;
        }

        internal static ImageHeader ReadDecodeHeader(string file, string type)
        {
            if (string.IsNullOrEmpty(file)) return default;
            try
            {
                return ReadImageHeader(file, string.IsNullOrEmpty(type) ? Path.GetExtension(file) : type, true);
            }
            catch (Exception)
            {
                // A missing or unreadable header leaves error reporting to the caller's decoder.
                return default;
            }
        }

        /// <summary>True when <see cref="TryGetHeaderDimensions"/> can read files of this type, given with or without its dot.</summary>
        public static bool CanReadHeaderDimensions(string type)
        {
            if (string.IsNullOrEmpty(type)) return false;
            return HeaderDimensionTypes.Contains(type[0] == '.' ? type.Substring(1) : type);
        }

        /// <summary>Reads the pixel size of an image from its file header without decoding the image. Returns false for other file types, files that cannot be read and invalid headers. Safe to call from background threads.</summary>
        /// <param name="file">Path of the image file.</param>
        /// <param name="width">Width in pixels, or 0.</param>
        /// <param name="height">Height in pixels, or 0.</param>
        /// <param name="extOverride">Type to read the file as, with its dot, when the file name carries none or another one.</param>
        public static bool TryGetHeaderDimensions(string file, out int width, out int height, string extOverride = null)
        {
            width = 0;
            height = 0;
            if (string.IsNullOrEmpty(file)) return false;

            try
            {
                ImageHeader header = ReadImageHeader(file, extOverride ?? Path.GetExtension(file), false);
                width = header.Width;
                height = header.Height;
                return width > 0;
            }
            catch (Exception e)
            {
                if (LogImageOperations) Debug.LogWarning($"Could not read the image header of '{file}': {e.Message}");
                return false;
            }
        }

        private static ImageHeader ReadImageHeader(string file, string extension, bool detectType)
        {
            if (!detectType && !CanReadHeaderDimensions(extension)) return default;
            using FileStream stream = new FileStream(IOUtils.ToLongPath(file), FileMode.Open, FileAccess.Read, FileShare.Read);
            ImageHeader header = ReadImageHeader(stream, extension, detectType);
            if (!detectType && !header.HasValidDimensions && LogImageOperations) Debug.LogWarning($"Not a valid {NormalizeImageType(extension).ToUpperInvariant()} header: {file}.");
            return header;
        }

        private static ImageHeader ReadImageHeader(Stream stream, string extension, bool detectType)
        {
            string type = NormalizeImageType(extension);
            if (detectType)
            {
                Span<byte> signature = stackalloc byte[12];
                int length = ReadFully(stream, signature);
                type = DetectImageType(signature.Slice(0, length)) ?? type;
                stream.Position = 0;
            }
            int width;
            int height;
            int bytesPerPixel = 4;
            bool found;
            switch (type)
            {
                case "png": found = TryReadPngHeader(stream, out width, out height, out bytesPerPixel); break;
                case "jpg":
                case "jpeg": found = TryReadJpegHeader(stream, out width, out height, out bytesPerPixel); break;
                case "bmp": found = TryReadBmpHeader(stream, out width, out height); break;
                case "gif": found = TryReadGifHeader(stream, out width, out height); break;
                case "tga": found = TryReadTgaHeader(stream, out width, out height); break;
                case "tif":
                case "tiff": found = TryReadTiffHeader(stream, out width, out height, out bytesPerPixel); break;
                case "psd":
                case "psb": found = TryReadPsdHeader(stream, out width, out height, out bytesPerPixel); break;
                case "exr": bytesPerPixel = 16; found = TryReadExrHeader(stream, out width, out height); break;
                case "hdr": bytesPerPixel = 16; found = TryReadHdrHeader(stream, out width, out height); break;
                case "webp": found = TryReadWebPHeader(stream, out width, out height); break;
                case "dds": found = TryReadDdsHeader(stream, out width, out height, out bytesPerPixel); break;
                case "ico": found = TryReadIcoHeader(stream, out width, out height); break;
                default: return default;
            }

            ImageHeader header = new ImageHeader(type, width, height, bytesPerPixel, found);
            if (found) return header;
            // Some readers reject unusually wide dimensions as metadata. Known oversized buffers must still stop a decode.
            if (detectType && header.ExceedsDecodeBudget) return header;
            return default;
        }

        private static string DetectImageType(ReadOnlySpan<byte> signature)
        {
            if (signature.Length >= 8 && BinaryPrimitives.ReadUInt64BigEndian(signature) == 0x89504E470D0A1A0AUL) return "png";
            if (signature.Length >= 2 && signature[0] == 0xFF && signature[1] == 0xD8) return "jpg";
            if (HasAscii(signature, 0, "GIF8")) return "gif";
            if (HasAscii(signature, 0, "BM")) return "bmp";
            if (HasAscii(signature, 0, "II") || HasAscii(signature, 0, "MM")) return "tif";
            if (HasAscii(signature, 0, "8BPS") && signature.Length >= 6) return BinaryPrimitives.ReadUInt16BigEndian(signature.Slice(4)) == 2 ? "psb" : "psd";
            if (signature.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(signature) == 20000630) return "exr";
            if (HasAscii(signature, 0, "#?")) return "hdr";
            if (HasAscii(signature, 0, "RIFF") && HasAscii(signature, 8, "WEBP")) return "webp";
            if (HasAscii(signature, 0, "DDS ")) return "dds";
            if (signature.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(signature) == 0x00010000) return "ico";
            // TGA has no signature, so its caller supplies the type.
            return null;
        }

        private static bool TryReadPngHeader(Stream stream, out int width, out int height, out int bytesPerPixel)
        {
            width = 0;
            height = 0;
            bytesPerPixel = 4;
            Span<byte> header = stackalloc byte[24];
            // The PNG signature and IHDR length and type precede the dimensions.
            if (ReadFully(stream, header) != header.Length || BinaryPrimitives.ReadUInt64BigEndian(header) != 0x89504E470D0A1A0AUL
                || BinaryPrimitives.ReadUInt32BigEndian(header.Slice(8)) != 13 || BinaryPrimitives.ReadUInt32BigEndian(header.Slice(12)) != 0x49484452U)
            {
                return false;
            }

            width = BinaryPrimitives.ReadInt32BigEndian(header.Slice(16));
            height = BinaryPrimitives.ReadInt32BigEndian(header.Slice(20));
            if (stream.ReadByte() == 16) bytesPerPixel = 8;
            return width > 0 && height > 0;
        }

        private static bool TryReadJpegHeader(Stream stream, out int width, out int height, out int bytesPerPixel)
        {
            width = 0;
            height = 0;
            bytesPerPixel = 4;
            if (stream.ReadByte() != 0xFF || stream.ReadByte() != 0xD8) return false;

            while (stream.ReadByte() == 0xFF)
            {
                int marker = stream.ReadByte();
                while (marker == 0xFF) marker = stream.ReadByte(); // legal marker fill bytes
                if (marker <= 0 || marker == 0xD9 || marker == 0xDA) break;
                if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD8)) continue;
                int length = (stream.ReadByte() << 8) | stream.ReadByte();
                if (length < 2 || length - 2 > stream.Length - stream.Position) break;

                // All SOF variants, excluding the Huffman, extension and arithmetic table markers.
                if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
                {
                    if (length < 7) break;
                    if (stream.ReadByte() > 8) bytesPerPixel = 8;
                    height = (stream.ReadByte() << 8) | stream.ReadByte();
                    width = (stream.ReadByte() << 8) | stream.ReadByte();
                    return width > 0 && height > 0;
                }

                stream.Position += length - 2;
            }

            return false;
        }

        private static bool TryReadBmpHeader(Stream stream, out int width, out int height)
        {
            width = 0;
            height = 0;
            Span<byte> header = stackalloc byte[26];
            if (ReadFully(stream, header) != header.Length || !HasAscii(header, 0, "BM")) return false;

            uint infoSize = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(14));
            if (infoSize == 12)
            {
                // OS/2 1.x core header with 16-bit sizes
                width = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(18));
                height = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(20));
            }
            else if (infoSize >= 16 && infoSize <= 1024)
            {
                width = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(18));
                // a negative height stores the rows top-down
                int rows = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(22));
                height = rows == int.MinValue ? 0 : Math.Abs(rows);
            }

            return IsPlausibleSize(width, height);
        }

        private static bool TryReadGifHeader(Stream stream, out int width, out int height)
        {
            width = 0;
            height = 0;
            Span<byte> header = stackalloc byte[10];
            if (ReadFully(stream, header) != header.Length || (!HasAscii(header, 0, "GIF87a") && !HasAscii(header, 0, "GIF89a"))) return false;

            // logical screen size
            width = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(6));
            height = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(8));
            return width > 0 && height > 0;
        }

        private static bool TryReadTgaHeader(Stream stream, out int width, out int height)
        {
            width = 0;
            height = 0;
            Span<byte> header = stackalloc byte[18];
            if (ReadFully(stream, header) != header.Length) return false;

            // TGA has no signature, so every field with a fixed set of values must hold one of them.
            byte colorMapType = header[1];
            byte imageType = header[2];
            bool colorMapped = imageType == 1 || imageType == 9;
            bool knownType = colorMapped || imageType == 2 || imageType == 3 || imageType == 10 || imageType == 11;
            if (colorMapType > 1 || !knownType || (colorMapped && colorMapType != 1)) return false;

            int colorMapLength = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(5));
            byte entryBits = header[7];
            if (colorMapType == 1 && (colorMapLength == 0 || (entryBits != 15 && entryBits != 16 && entryBits != 24 && entryBits != 32))) return false;

            // the two highest descriptor bits were an interleaving flag that current writers leave unset
            byte pixelBits = header[16];
            if ((pixelBits != 8 && pixelBits != 15 && pixelBits != 16 && pixelBits != 24 && pixelBits != 32) || (header[17] & 0xC0) != 0) return false;

            width = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(12));
            height = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(14));
            return width > 0 && height > 0;
        }

        private static bool TryReadTiffHeader(Stream stream, out int width, out int height, out int bytesPerPixel)
        {
            width = 0;
            height = 0;
            bytesPerPixel = 4;
            Span<byte> header = stackalloc byte[8];
            if (ReadFully(stream, header) != header.Length) return false;

            bool littleEndian;
            if (HasAscii(header, 0, "II")) littleEndian = true;
            else if (HasAscii(header, 0, "MM")) littleEndian = false;
            else return false;

            // classic TIFF only; BigTIFF (43) keeps the decoding fallback
            if (ReadUInt16(header.Slice(2), littleEndian) != 42) return false;
            long directory = ReadUInt32(header.Slice(4), littleEndian);
            if (directory < 8 || directory > stream.Length - 2) return false;

            stream.Position = directory;
            Span<byte> countBytes = stackalloc byte[2];
            if (ReadFully(stream, countBytes) != countBytes.Length) return false;
            int count = ReadUInt16(countBytes, littleEndian);
            if (count == 0 || count > MAX_TIFF_ENTRIES) return false;

            // the first image file directory describes the first page; ImageWidth (256) and ImageLength (257) are single SHORT or LONG values
            Span<byte> entry = stackalloc byte[12];
            long columns = 0;
            long rows = 0;
            bool hasDepth = false;
            for (int i = 0; i < count && (columns == 0 || rows == 0 || !hasDepth); i++)
            {
                if (ReadFully(stream, entry) != entry.Length) break;

                int tag = ReadUInt16(entry, littleEndian);
                int fieldType = ReadUInt16(entry.Slice(2), littleEndian);
                long values = ReadUInt32(entry.Slice(4), littleEndian);
                if (tag == 258 && fieldType == 3 && values > 0)
                {
                    // BitsPerSample is a SHORT per channel. Up to two values fit inside the directory entry.
                    long position = stream.Position;
                    if (values <= 2) bytesPerPixel = DecodedRgbaBytesPerPixel(ReadUInt16(entry.Slice(8), littleEndian));
                    else
                    {
                        long offset = ReadUInt32(entry.Slice(8), littleEndian);
                        if (offset <= stream.Length - 2)
                        {
                            stream.Position = offset;
                            if (ReadFully(stream, header.Slice(0, 2)) == 2) bytesPerPixel = DecodedRgbaBytesPerPixel(ReadUInt16(header, littleEndian));
                            stream.Position = position;
                        }
                    }
                    hasDepth = true;
                    continue;
                }

                if ((tag != 256 && tag != 257) || values != 1) continue;
                long value = fieldType == 3 ? ReadUInt16(entry.Slice(8), littleEndian) : fieldType == 4 ? ReadUInt32(entry.Slice(8), littleEndian) : 0;
                if (tag == 256) columns = value;
                else rows = value;
            }

            return SetPlausibleSize(columns, rows, out width, out height);
        }

        private static int DecodedRgbaBytesPerPixel(int channelBits)
        {
            return channelBits <= 8 ? 4 : channelBits <= 16 ? 8 : 16;
        }

        private static bool TryReadPsdHeader(Stream stream, out int width, out int height, out int bytesPerPixel)
        {
            width = 0;
            height = 0;
            bytesPerPixel = 4;
            Span<byte> header = stackalloc byte[26];
            if (ReadFully(stream, header) != header.Length || !HasAscii(header, 0, "8BPS")) return false;

            // version 1 is PSD and version 2 the large document format PSB, both followed by six reserved zero bytes
            int version = BinaryPrimitives.ReadUInt16BigEndian(header.Slice(4));
            if ((version != 1 && version != 2) || BinaryPrimitives.ReadUInt32BigEndian(header.Slice(6)) != 0 || BinaryPrimitives.ReadUInt16BigEndian(header.Slice(10)) != 0) return false;

            int channels = BinaryPrimitives.ReadUInt16BigEndian(header.Slice(12));
            if (channels < 1 || channels > 56) return false;

            // the height precedes the width
            uint rows = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(14));
            uint columns = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(18));
            uint limit = version == 1 ? 30000u : 300000u;
            if (rows == 0 || columns == 0 || rows > limit || columns > limit) return false;

            width = (int)columns;
            height = (int)rows;
            bytesPerPixel = DecodedRgbaBytesPerPixel(BinaryPrimitives.ReadUInt16BigEndian(header.Slice(22)));
            return true;
        }

        private static bool TryReadExrHeader(Stream stream, out int width, out int height)
        {
            width = 0;
            height = 0;
            Span<byte> header = stackalloc byte[8];
            // magic number 20000630 and format version 2; the higher version bits are feature flags
            if (ReadFully(stream, header) != header.Length || BinaryPrimitives.ReadUInt32LittleEndian(header) != 20000630 || header[4] != 2) return false;

            // Attributes follow as name, type name, value size and value until an empty name ends the header. Names have at most 255 bytes.
            Span<byte> name = stackalloc byte[256];
            Span<byte> type = stackalloc byte[256];
            Span<byte> sizeBytes = stackalloc byte[4];
            Span<byte> box = stackalloc byte[16];
            long displayColumns = 0;
            long displayRows = 0;
            for (int i = 0; i < MAX_EXR_ATTRIBUTES; i++)
            {
                int nameLength = ReadNullTerminated(stream, name);
                if (nameLength < 0) return false;
                if (nameLength == 0) break;

                int typeLength = ReadNullTerminated(stream, type);
                if (typeLength <= 0 || ReadFully(stream, sizeBytes) != sizeBytes.Length) return false;

                int size = BinaryPrimitives.ReadInt32LittleEndian(sizeBytes);
                if (size < 0 || size > stream.Length - stream.Position) return false;

                // the data window holds the stored pixels, the display window the intended frame
                bool window = size == box.Length && IsAscii(type.Slice(0, typeLength), "box2i");
                bool dataWindow = window && IsAscii(name.Slice(0, nameLength), "dataWindow");
                if (dataWindow || (window && IsAscii(name.Slice(0, nameLength), "displayWindow")))
                {
                    if (ReadFully(stream, box) != box.Length) return false;

                    long columns = (long)BinaryPrimitives.ReadInt32LittleEndian(box.Slice(8)) - BinaryPrimitives.ReadInt32LittleEndian(box) + 1;
                    long rows = (long)BinaryPrimitives.ReadInt32LittleEndian(box.Slice(12)) - BinaryPrimitives.ReadInt32LittleEndian(box.Slice(4)) + 1;
                    if (dataWindow) return SetPlausibleSize(columns, rows, out width, out height);

                    displayColumns = columns;
                    displayRows = rows;
                    continue;
                }

                stream.Position += size;
            }

            return SetPlausibleSize(displayColumns, displayRows, out width, out height);
        }

        private static bool TryReadHdrHeader(Stream stream, out int width, out int height)
        {
            width = 0;
            height = 0;

            // Radiance files start with a "#?" line, then header lines up to an empty one, then the resolution line such as "-Y 512 +X 1024".
            int budget = MAX_HDR_HEADER_BYTES;
            Span<byte> line = stackalloc byte[128];
            int length = ReadHeaderLine(stream, line, ref budget);
            if (length < 2 || line[0] != '#' || line[1] != '?') return false;

            do
            {
                length = ReadHeaderLine(stream, line, ref budget);
                if (length < 0) return false;
            } while (length > 0);

            length = ReadHeaderLine(stream, line, ref budget);
            if (length <= 0 || length > line.Length) return false;

            int position = 0;
            if (!TryReadHdrAxis(line.Slice(0, length), ref position, out byte firstAxis, out long first)
                || !TryReadHdrAxis(line.Slice(0, length), ref position, out byte secondAxis, out long second)
                || SkipSpaces(line.Slice(0, length), position) != length)
            {
                return false;
            }

            // the first axis names the outer loop: Y first stores rows of width X
            if (firstAxis == 'Y' && secondAxis == 'X') return SetPlausibleSize(second, first, out width, out height);
            if (firstAxis == 'X' && secondAxis == 'Y') return SetPlausibleSize(first, second, out width, out height);
            return false;
        }

        // One "[+-][XY] number" pair of a Radiance resolution line.
        private static bool TryReadHdrAxis(ReadOnlySpan<byte> line, ref int position, out byte axis, out long value)
        {
            axis = 0;
            value = 0;
            position = SkipSpaces(line, position);
            if (position + 2 > line.Length || (line[position] != '+' && line[position] != '-') || (line[position + 1] != 'X' && line[position + 1] != 'Y')) return false;

            axis = line[position + 1];
            position = SkipSpaces(line, position + 2);
            int start = position;
            while (position < line.Length && line[position] >= '0' && line[position] <= '9' && value <= uint.MaxValue)
            {
                value = value * 10 + (line[position] - '0');
                position++;
            }

            return position > start;
        }

        private static int SkipSpaces(ReadOnlySpan<byte> line, int position)
        {
            while (position < line.Length && (line[position] == ' ' || line[position] == '\t')) position++;
            return position;
        }

        // Reads one line without its line break; bytes beyond the buffer are skipped. Returns the length of the whole line, or -1 at the end of the file or the budget.
        private static int ReadHeaderLine(Stream stream, Span<byte> buffer, ref int budget)
        {
            int length = 0;
            while (budget-- > 0)
            {
                int value = stream.ReadByte();
                if (value < 0) return -1;
                if (value == '\n')
                {
                    if (length > 0 && length <= buffer.Length && buffer[length - 1] == '\r') length--;
                    return length;
                }

                if (length < buffer.Length) buffer[length] = (byte)value;
                length++;
            }

            return -1;
        }

        private static bool TryReadWebPHeader(Stream stream, out int width, out int height)
        {
            width = 0;
            height = 0;
            Span<byte> header = stackalloc byte[30];
            int read = ReadFully(stream, header);
            if (read < 21 || !HasAscii(header, 0, "RIFF") || !HasAscii(header, 8, "WEBP")) return false;

            if (HasAscii(header, 12, "VP8 "))
            {
                // lossy: a key frame tag and its start code, then 14-bit sizes with two scaling bits each
                if (read < 30 || (header[20] & 1) != 0 || header[23] != 0x9D || header[24] != 0x01 || header[25] != 0x2A) return false;
                width = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(26)) & 0x3FFF;
                height = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(28)) & 0x3FFF;
            }
            else if (HasAscii(header, 12, "VP8L"))
            {
                // lossless: a signature byte, then width and height minus one in 14 bits each
                if (read < 25 || header[20] != 0x2F) return false;
                uint bits = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(21));
                width = (int)(bits & 0x3FFF) + 1;
                height = (int)((bits >> 14) & 0x3FFF) + 1;
            }
            else if (HasAscii(header, 12, "VP8X"))
            {
                // extended: the canvas width and height minus one in 24 bits each
                if (read < 30) return false;
                width = (header[24] | (header[25] << 8) | (header[26] << 16)) + 1;
                height = (header[27] | (header[28] << 8) | (header[29] << 16)) + 1;
            }

            return IsPlausibleSize(width, height);
        }

        private static bool TryReadDdsHeader(Stream stream, out int width, out int height, out int bytesPerPixel)
        {
            width = 0;
            height = 0;
            bytesPerPixel = 4;
            Span<byte> header = stackalloc byte[DdsImageReader.DX10_DATA_OFFSET];
            int read = ReadFully(stream, header);
            // "DDS " and the 124-byte DDS_HEADER, whose height precedes its width
            if (read < 20 || !HasAscii(header, 0, "DDS ") || BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(4)) != 124) return false;

            bytesPerPixel = DdsImageReader.GetPreviewBytesPerPixel(header.Slice(0, read));
            return SetPlausibleSize(BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(16)), BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(12)), out width, out height);
        }

        private static bool TryReadIcoHeader(Stream stream, out int width, out int height)
        {
            width = 0;
            height = 0;
            Span<byte> header = stackalloc byte[6];
            if (ReadFully(stream, header) != header.Length) return false;

            // type 1 holds icons and type 2 cursors
            int type = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(2));
            int count = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(4));
            if (BinaryPrimitives.ReadUInt16LittleEndian(header) != 0 || (type != 1 && type != 2) || count < 1 || count > MAX_ICO_IMAGES) return false;

            // Each directory entry describes one image, where a size of 0 means 256. The largest image is the size of the file.
            long directoryEnd = 6 + 16L * count;
            Span<byte> entry = stackalloc byte[16];
            for (int i = 0; i < count; i++)
            {
                if (ReadFully(stream, entry) != entry.Length) return false;

                uint size = BinaryPrimitives.ReadUInt32LittleEndian(entry.Slice(8));
                uint offset = BinaryPrimitives.ReadUInt32LittleEndian(entry.Slice(12));
                if (entry[3] != 0 || size == 0 || offset < directoryEnd) return false;

                int entryWidth = entry[0] == 0 ? 256 : entry[0];
                int entryHeight = entry[1] == 0 ? 256 : entry[1];
                if (entryWidth * entryHeight > width * height)
                {
                    width = entryWidth;
                    height = entryHeight;
                }
            }

            return width > 0 && height > 0;
        }

        private static int ReadFully(Stream stream, Span<byte> buffer)
        {
            int total = 0;
            while (total < buffer.Length)
            {
                int read = stream.Read(buffer.Slice(total));
                if (read <= 0) break;
                total += read;
            }

            return total;
        }

        // Reads a zero-terminated string into the buffer. Returns its length, or -1 at the end of the file or when it does not fit.
        private static int ReadNullTerminated(Stream stream, Span<byte> buffer)
        {
            for (int length = 0; length < buffer.Length; length++)
            {
                int value = stream.ReadByte();
                if (value < 0) return -1;
                if (value == 0) return length;
                buffer[length] = (byte)value;
            }

            return -1;
        }

        private static bool HasAscii(ReadOnlySpan<byte> data, int offset, string text)
        {
            if (data.Length < offset + text.Length) return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (data[offset + i] != text[i]) return false;
            }

            return true;
        }

        private static bool IsAscii(ReadOnlySpan<byte> data, string text)
        {
            return data.Length == text.Length && HasAscii(data, 0, text);
        }

        private static int ReadUInt16(ReadOnlySpan<byte> data, bool littleEndian)
        {
            return littleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt16BigEndian(data);
        }

        private static long ReadUInt32(ReadOnlySpan<byte> data, bool littleEndian)
        {
            return littleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(data) : BinaryPrimitives.ReadUInt32BigEndian(data);
        }

        private static bool IsPlausibleSize(long width, long height)
        {
            return width > 0 && height > 0 && width <= MAX_HEADER_DIMENSION && height <= MAX_HEADER_DIMENSION;
        }

        private static bool SetPlausibleSize(long columns, long rows, out int width, out int height)
        {
            // Preserve the size for the decode guard even if it is outside the metadata reader's plausible range.
            width = columns > 0 ? (int)Math.Min(columns, int.MaxValue) : 0;
            height = rows > 0 ? (int)Math.Min(rows, int.MaxValue) : 0;
            return IsPlausibleSize(columns, rows);
        }
    }
}
