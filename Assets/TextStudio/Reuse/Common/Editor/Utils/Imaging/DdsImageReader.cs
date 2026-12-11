using System;
using System.Buffers.Binary;
using UnityEngine;

namespace ImpossibleRobert.Common
{
    /// <summary>Mip 0 of the first surface of a DDS file in a layout a Unity texture loads directly.</summary>
    internal readonly struct DdsImage
    {
        internal DdsImage(byte[] data, int offset, int length, int width, int height, TextureFormat format, bool opaque, bool signed)
        {
            Data = data;
            Offset = offset;
            Length = length;
            Width = width;
            Height = height;
            Format = format;
            Opaque = opaque;
            Signed = signed;
        }

        /// <summary>The file itself, or converted RGBA32 pixels for layouts Unity has no texture format for. Rows run from top to bottom.</summary>
        internal byte[] Data { get; }

        internal int Offset { get; }
        internal int Length { get; }
        internal int Width { get; }
        internal int Height { get; }
        internal TextureFormat Format { get; }

        /// <summary>The fourth byte of each pixel is padding, so the image has no alpha.</summary>
        internal bool Opaque { get; }

        /// <summary>The BC6H blocks hold signed values, which <see cref="TextureFormat.BC6H"/> would read as unsigned.</summary>
        internal bool Signed { get; }
    }

    /// <summary>Reads DDS headers and locates mip 0 of the first surface (first cubemap face, array slice or depth slice) without Unity's importer. Thread-safe; malformed and unsupported files return false.</summary>
    internal static class DdsImageReader
    {
        internal const int MAX_DIMENSION = 16384;

        private const uint MAGIC = 'D' | 'D' << 8 | 'S' << 16 | ' ' << 24;
        private const int HEADER_SIZE = 124;
        private const int DATA_OFFSET = 4 + HEADER_SIZE;
        // DDS_HEADER_DXT10: DXGI format, resource dimension, flags, array size and more flags
        internal const int DX10_DATA_OFFSET = DATA_OFFSET + 20;

        private const uint DDPF_FOURCC = 0x4;
        private const uint DDPF_RGB = 0x40;
        private const uint DDPF_LUMINANCE = 0x20000;

        private const uint FOURCC_DXT1 = 'D' | 'X' << 8 | 'T' << 16 | '1' << 24;
        private const uint FOURCC_DXT4 = 'D' | 'X' << 8 | 'T' << 16 | '4' << 24;
        private const uint FOURCC_DXT5 = 'D' | 'X' << 8 | 'T' << 16 | '5' << 24;
        private const uint FOURCC_ATI1 = 'A' | 'T' << 8 | 'I' << 16 | '1' << 24;
        private const uint FOURCC_ATI2 = 'A' | 'T' << 8 | 'I' << 16 | '2' << 24;
        private const uint FOURCC_BC4U = 'B' | 'C' << 8 | '4' << 16 | 'U' << 24;
        private const uint FOURCC_BC5U = 'B' | 'C' << 8 | '5' << 16 | 'U' << 24;
        private const uint FOURCC_DX10 = 'D' | 'X' << 8 | '1' << 16 | '0' << 24;

        // Direct3D 9 format codes stored in the FourCC field
        private const uint D3DFMT_A16B16G16R16F = 113;
        private const uint D3DFMT_A32B32G32R32F = 116;

        private enum Conversion
        {
            None,
            Bgr24,
            Gray8
        }

        /// <summary>Parses a DDS file and locates mip 0 of its first surface. 24-bit BGR and 8-bit luminance or red pixels are converted to RGBA32.</summary>
        internal static bool TryRead(byte[] file, out DdsImage image)
        {
            image = default;
            if (file == null || file.Length < DATA_OFFSET || ReadUInt32(file, 0) != MAGIC || ReadUInt32(file, 4) != HEADER_SIZE) return false;

            // the height precedes the width
            uint height = ReadUInt32(file, 12);
            uint width = ReadUInt32(file, 16);
            if (width == 0 || height == 0 || width > MAX_DIMENSION || height > MAX_DIMENSION) return false;

            if (!TryReadFormat(file, out TextureFormat format, out Conversion conversion, out bool opaque, out bool signed, out int dataOffset)) return false;

            int columns = (int)width;
            int rows = (int)height;
            ImageUtils.ImageHeader preview = new ImageUtils.ImageHeader("dds", columns, rows, GetPreviewBytesPerPixel(format), true);
            if (preview.ExceedsDecodeBudget) return false;
            long length = GetSourceLength(format, conversion, columns, rows);
            if (length > file.Length - dataOffset) return false;

            switch (conversion)
            {
                case Conversion.Bgr24:
                    image = new DdsImage(ConvertBgr24(file, dataOffset, columns * rows), 0, columns * rows * 4, columns, rows, format, false, false);
                    break;
                case Conversion.Gray8:
                    image = new DdsImage(ConvertGray8(file, dataOffset, columns * rows), 0, columns * rows * 4, columns, rows, format, false, false);
                    break;
                default:
                    image = new DdsImage(file, dataOffset, (int)length, columns, rows, format, opaque, signed);
                    break;
            }

            return true;
        }

        // BC6H stays compressed on upload and expands to half-float RGBA for the preview.
        internal static int GetPreviewBytesPerPixel(ReadOnlySpan<byte> header)
        {
            if (header.Length < DATA_OFFSET || !TryReadFormat(header, out TextureFormat format, out _, out _, out _, out _)) return 4;
            return GetPreviewBytesPerPixel(format);
        }

        private static int GetPreviewBytesPerPixel(TextureFormat format)
        {
            if (format == TextureFormat.RGBAFloat) return 16;
            if (format == TextureFormat.RGBAHalf || format == TextureFormat.BC6H) return 8;
            return 4;
        }

        private static bool TryReadFormat(ReadOnlySpan<byte> header, out TextureFormat format, out Conversion conversion, out bool opaque, out bool signed, out int dataOffset)
        {
            uint pixelFlags = ReadUInt32(header, 80);
            uint fourCC = ReadUInt32(header, 84);
            format = default;
            conversion = Conversion.None;
            opaque = false;
            signed = false;
            dataOffset = DATA_OFFSET;
            if ((pixelFlags & DDPF_FOURCC) != 0 && fourCC == FOURCC_DX10)
            {
                dataOffset = DX10_DATA_OFFSET;
                return header.Length >= DX10_DATA_OFFSET && TryMapDxgiFormat(ReadUInt32(header, DATA_OFFSET), out format, out conversion, out signed);
            }
            if ((pixelFlags & DDPF_RGB) != 0) return TryMapMasks(header, out format, out conversion, out opaque);
            if ((pixelFlags & DDPF_LUMINANCE) != 0)
            {
                // A4L4 and A8L8 set the same flag
                if (ReadUInt32(header, 88) != 8 || ReadUInt32(header, 92) != 0xFF || ReadUInt32(header, 104) != 0) return false;
                format = TextureFormat.RGBA32;
                conversion = Conversion.Gray8;
                return true;
            }
            return (pixelFlags & DDPF_FOURCC) != 0 && TryMapFourCC(fourCC, out format);
        }

        /// <summary>Bytes per 4x4 block of the block-compressed formats <see cref="TryRead"/> returns, or 0 for uncompressed ones.</summary>
        internal static int GetBlockBytes(TextureFormat format)
        {
            switch (format)
            {
                case TextureFormat.DXT1:
                case TextureFormat.BC4:
                    return 8;
                case TextureFormat.DXT5:
                case TextureFormat.BC5:
                case TextureFormat.BC6H:
                case TextureFormat.BC7:
                    return 16;
                default:
                    return 0;
            }
        }

        // DXT2 and DXT3 (BC2) have no Unity texture format.
        private static bool TryMapFourCC(uint fourCC, out TextureFormat format)
        {
            switch (fourCC)
            {
                case FOURCC_DXT1:
                    format = TextureFormat.DXT1;
                    return true;
                // DXT4 stores premultiplied colors in the DXT5 layout
                case FOURCC_DXT4:
                case FOURCC_DXT5:
                    format = TextureFormat.DXT5;
                    return true;
                case FOURCC_ATI1:
                case FOURCC_BC4U:
                    format = TextureFormat.BC4;
                    return true;
                case FOURCC_ATI2:
                case FOURCC_BC5U:
                    format = TextureFormat.BC5;
                    return true;
                case D3DFMT_A16B16G16R16F:
                    format = TextureFormat.RGBAHalf;
                    return true;
                case D3DFMT_A32B32G32R32F:
                    format = TextureFormat.RGBAFloat;
                    return true;
                default:
                    format = default;
                    return false;
            }
        }

        private static bool TryMapDxgiFormat(uint dxgiFormat, out TextureFormat format, out Conversion conversion, out bool signed)
        {
            conversion = Conversion.None;
            signed = false;
            switch (dxgiFormat)
            {
                case 2: // R32G32B32A32_FLOAT
                    format = TextureFormat.RGBAFloat;
                    return true;
                case 10: // R16G16B16A16_FLOAT
                    format = TextureFormat.RGBAHalf;
                    return true;
                case 28: // R8G8B8A8_UNORM and _SRGB
                case 29:
                    format = TextureFormat.RGBA32;
                    return true;
                case 61: // R8_UNORM
                    format = TextureFormat.RGBA32;
                    conversion = Conversion.Gray8;
                    return true;
                case 71: // BC1_UNORM and _SRGB
                case 72:
                    format = TextureFormat.DXT1;
                    return true;
                case 77: // BC3_UNORM and _SRGB
                case 78:
                    format = TextureFormat.DXT5;
                    return true;
                case 80: // BC4_UNORM
                    format = TextureFormat.BC4;
                    return true;
                case 83: // BC5_UNORM
                    format = TextureFormat.BC5;
                    return true;
                case 87: // B8G8R8A8_UNORM and _SRGB
                case 91:
                    format = TextureFormat.BGRA32;
                    return true;
                case 95: // BC6H_UF16 and BC6H_SF16
                case 96:
                    format = TextureFormat.BC6H;
                    signed = dxgiFormat == 96;
                    return true;
                case 98: // BC7_UNORM and _SRGB
                case 99:
                    format = TextureFormat.BC7;
                    return true;
                default:
                    format = default;
                    return false;
            }
        }

        // Uncompressed layouts described by bit masks. Unity loads both 32-bit byte orders directly; 24-bit BGR and 8-bit red are converted.
        private static bool TryMapMasks(ReadOnlySpan<byte> file, out TextureFormat format, out Conversion conversion, out bool opaque)
        {
            uint bitCount = ReadUInt32(file, 88);
            uint red = ReadUInt32(file, 92);
            uint green = ReadUInt32(file, 96);
            uint blue = ReadUInt32(file, 100);
            uint alpha = ReadUInt32(file, 104);
            format = TextureFormat.RGBA32;
            conversion = Conversion.None;
            opaque = false;

            if (bitCount == 32 && green == 0xFF00 && (alpha == 0xFF000000 || alpha == 0))
            {
                // X8 layouts have no alpha mask; their fourth byte is padding
                opaque = alpha == 0;
                if (red == 0xFF && blue == 0xFF0000) return true;

                format = TextureFormat.BGRA32;
                return red == 0xFF0000 && blue == 0xFF;
            }

            if (bitCount == 24 && red == 0xFF0000 && green == 0xFF00 && blue == 0xFF)
            {
                conversion = Conversion.Bgr24;
                return true;
            }

            // NVIDIA Texture Tools 1 wrote 8-bit luminance with the RGB flag
            if (bitCount == 8 && red == 0xFF && green == 0 && blue == 0 && alpha == 0)
            {
                conversion = Conversion.Gray8;
                return true;
            }

            return false;
        }

        private static long GetSourceLength(TextureFormat format, Conversion conversion, int width, int height)
        {
            if (conversion == Conversion.Bgr24) return 3L * width * height;
            if (conversion == Conversion.Gray8) return (long)width * height;

            int blockBytes = GetBlockBytes(format);
            if (blockBytes > 0) return (long)((width + 3) / 4) * ((height + 3) / 4) * blockBytes;

            return (long)width * height * GetPreviewBytesPerPixel(format);
        }

        private static byte[] ConvertBgr24(byte[] file, int offset, int pixels)
        {
            byte[] rgba = new byte[pixels * 4];
            for (int i = 0; i < pixels; i++)
            {
                int source = offset + i * 3;
                int target = i * 4;
                rgba[target] = file[source + 2];
                rgba[target + 1] = file[source + 1];
                rgba[target + 2] = file[source];
                rgba[target + 3] = 255;
            }

            return rgba;
        }

        private static byte[] ConvertGray8(byte[] file, int offset, int pixels)
        {
            byte[] rgba = new byte[pixels * 4];
            for (int i = 0; i < pixels; i++)
            {
                byte value = file[offset + i];
                int target = i * 4;
                rgba[target] = value;
                rgba[target + 1] = value;
                rgba[target + 2] = value;
                rgba[target + 3] = 255;
            }

            return rgba;
        }

        private static uint ReadUInt32(ReadOnlySpan<byte> data, int offset)
        {
            return BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));
        }
    }
}
