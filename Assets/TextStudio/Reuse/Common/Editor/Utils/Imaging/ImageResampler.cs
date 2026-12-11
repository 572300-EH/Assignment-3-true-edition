using System;
using Unity.Collections;

namespace ImpossibleRobert.Common
{
    internal enum ImagePixelLayout
    {
        Rgba8,
        Rgba16,
        RgbaHalf,
        RgbaFloat
    }

    /// <summary>Decoded pixels in native memory, rows from bottom to top as Unity's decoder and encoders store them. Dispose releases the native buffer once.</summary>
    internal sealed class DecodedImage : IDisposable
    {
        private NativeArray<byte> _data;

        internal DecodedImage(NativeArray<byte> data, int width, int height, int rowBytes, ImagePixelLayout layout)
        {
            _data = data;
            Width = width;
            Height = height;
            RowBytes = rowBytes;
            Layout = layout;
        }

        internal NativeArray<byte> Data => _data;
        internal int Width { get; }
        internal int Height { get; }
        internal int RowBytes { get; }
        internal ImagePixelLayout Layout { get; }
        internal bool IsCreated => _data.IsCreated;

        /// <summary>Half and float layouts hold linear light; the 8 and 16 bit layouts hold encoded values.</summary>
        internal bool IsLinear => Layout == ImagePixelLayout.RgbaHalf || Layout == ImagePixelLayout.RgbaFloat;

        /// <summary>Size of one channel value, which every row offset must be a multiple of.</summary>
        internal static int ChannelBytes(ImagePixelLayout layout) => layout == ImagePixelLayout.Rgba8 ? 1 : layout == ImagePixelLayout.RgbaFloat ? 4 : 2;

        public void Dispose()
        {
            if (_data.IsCreated) _data.Dispose();
            _data = default;
        }
    }

    /// <summary>
    /// Scales decoded images to preview sizes on any thread. Reductions average the premultiplied samples that fall into each target pixel,
    /// taking 8 to 16 samples per axis, so a 4K image costs about as much as a 2K one; enlargements interpolate bilinearly.
    /// The result is 8-bit RGBA with straight alpha in the source row order. Linear layouts are encoded to sRGB.
    /// </summary>
    internal static class ImageResampler
    {
        private const int Channels = 4;
        private const int MinSamplesPerAxis = 8;

        /// <param name="opaque">Treats alpha as data: colors are averaged as stored and the result is fully opaque, as Unity previews textures whose alpha is not transparency.</param>
        internal static byte[] Resize(DecodedImage image, int width, int height, bool opaque = false)
        {
            if (image == null || !image.IsCreated) throw new ArgumentException("The image holds no pixels.", nameof(image));
            if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width), "The target size must be positive.");
            if (width < image.Width || height < image.Height) return Reduce(image, width, height, opaque);
            return Enlarge(image, width, height, opaque);
        }

        /// <summary>The common 8-bit case in integer arithmetic. Samples per target pixel stay below 256, so the premultiplied sums fit an int.</summary>
        private static byte[] ReduceRgba8(DecodedImage image, int width, int height, bool opaque)
        {
            int stepX = Math.Max(1, image.Width / width / MinSamplesPerAxis);
            int stepY = Math.Max(1, image.Height / height / MinSamplesPerAxis);
            int sampleCount = (image.Width - stepX / 2 + stepX - 1) / stepX;
            int[] sourceOffset = new int[sampleCount];
            int[] targetOffset = new int[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                int x = stepX / 2 + i * stepX;
                sourceOffset[i] = x * Channels;
                targetOffset[i] = (int)Math.Min(width - 1, (long)x * width / image.Width) * 8;
            }

            // Per target pixel: premultiplied red, green, blue, alpha sum, then the plain red, green, blue of fully transparent samples and the sample count.
            int[] sums = new int[width * height * 8];
            byte[] row = new byte[image.Width * Channels];
            for (int y = stepY / 2; y < image.Height; y += stepY)
            {
                NativeArray<byte>.Copy(image.Data, y * image.RowBytes, row, 0, row.Length);
                int targetRow = (int)Math.Min(height - 1, (long)y * height / image.Height) * width * 8;
                for (int i = 0; i < sampleCount; i++)
                {
                    int s = sourceOffset[i];
                    int t = targetRow + targetOffset[i];
                    int a = opaque ? 255 : row[s + 3];
                    if (a == 0)
                    {
                        // Only an all-transparent target pixel uses these, and then every one of its samples landed here.
                        sums[t + 4] += row[s];
                        sums[t + 5] += row[s + 1];
                        sums[t + 6] += row[s + 2];
                    }
                    else
                    {
                        sums[t] += row[s] * a;
                        sums[t + 1] += row[s + 1] * a;
                        sums[t + 2] += row[s + 2] * a;
                        sums[t + 3] += a;
                    }
                    sums[t + 7]++;
                }
            }

            byte[] result = new byte[width * height * Channels];
            for (int p = 0, t = 0; p < result.Length; p += Channels, t += 8)
            {
                int count = sums[t + 7];
                if (count == 0) continue;
                int alpha = sums[t + 3];
                if (alpha > 0)
                {
                    result[p] = (byte)((sums[t] + alpha / 2) / alpha);
                    result[p + 1] = (byte)((sums[t + 1] + alpha / 2) / alpha);
                    result[p + 2] = (byte)((sums[t + 2] + alpha / 2) / alpha);
                    result[p + 3] = (byte)((alpha + count / 2) / count);
                }
                else
                {
                    result[p] = (byte)((sums[t + 4] + count / 2) / count);
                    result[p + 1] = (byte)((sums[t + 5] + count / 2) / count);
                    result[p + 2] = (byte)((sums[t + 6] + count / 2) / count);
                }
            }
            return result;
        }

        private static byte[] Reduce(DecodedImage image, int width, int height, bool opaque)
        {
            if (image.Layout == ImagePixelLayout.Rgba8) return ReduceRgba8(image, width, height, opaque);
            int stepX = Math.Max(1, image.Width / width / MinSamplesPerAxis);
            int stepY = Math.Max(1, image.Height / height / MinSamplesPerAxis);

            // Each sampled column belongs to one target column; sampling starts half a step in so the samples sit centered in their source span.
            int sampleCount = (image.Width - stepX / 2 + stepX - 1) / stepX;
            int[] sampleX = new int[sampleCount];
            int[] targetX = new int[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                int x = stepX / 2 + i * stepX;
                sampleX[i] = x;
                targetX[i] = (int)Math.Min(width - 1, (long)x * width / image.Width);
            }

            // Per target pixel: premultiplied red, green, blue, alpha sum, plain red, green, blue and sample count. Plain sums keep the color of fully transparent areas.
            float[] sums = new float[width * height * 8];
            RowReader reader = new RowReader(image, opaque);
            float[] row = new float[image.Width * Channels];
            for (int y = stepY / 2; y < image.Height; y += stepY)
            {
                reader.Read(y, row, sampleX);
                int targetRow = (int)Math.Min(height - 1, (long)y * height / image.Height) * width;
                for (int i = 0; i < sampleCount; i++)
                {
                    int s = sampleX[i] * Channels;
                    float r = row[s], g = row[s + 1], b = row[s + 2], a = row[s + 3];
                    int t = (targetRow + targetX[i]) * 8;
                    sums[t] += r * a;
                    sums[t + 1] += g * a;
                    sums[t + 2] += b * a;
                    sums[t + 3] += a;
                    sums[t + 4] += r;
                    sums[t + 5] += g;
                    sums[t + 6] += b;
                    sums[t + 7] += 1f;
                }
            }

            byte[] result = new byte[width * height * Channels];
            bool linear = image.IsLinear;
            for (int p = 0, t = 0; p < result.Length; p += Channels, t += 8)
            {
                float count = sums[t + 7];
                if (count <= 0f) continue;
                float alpha = sums[t + 3];
                float r, g, b;
                if (alpha > 0f)
                {
                    r = sums[t] / alpha;
                    g = sums[t + 1] / alpha;
                    b = sums[t + 2] / alpha;
                }
                else
                {
                    r = sums[t + 4] / count;
                    g = sums[t + 5] / count;
                    b = sums[t + 6] / count;
                }
                Write(result, p, r, g, b, alpha / count, linear);
            }
            return result;
        }

        private static byte[] Enlarge(DecodedImage image, int width, int height, bool opaque)
        {
            int sourceWidth = image.Width;
            int sourceHeight = image.Height;
            RowReader reader = new RowReader(image, opaque);
            byte[] result = new byte[width * height * Channels];
            bool linear = image.IsLinear;
            float[] row = new float[sourceWidth * Channels];
            int[] columns = new int[sourceWidth];
            for (int i = 0; i < sourceWidth; i++) columns[i] = i;

            if (width == sourceWidth && height == sourceHeight)
            {
                for (int y = 0; y < sourceHeight; y++)
                {
                    reader.Read(y, row, columns);
                    for (int x = 0; x < sourceWidth; x++)
                    {
                        int s = x * Channels;
                        Write(result, (y * width + x) * Channels, row[s], row[s + 1], row[s + 2], row[s + 3], linear);
                    }
                }
                return result;
            }

            // Only images that fit the preview are enlarged, so the whole source fits in managed memory.
            float[] premultiplied = new float[sourceWidth * sourceHeight * Channels];
            float[] plain = new float[sourceWidth * sourceHeight * 3];
            for (int y = 0; y < sourceHeight; y++)
            {
                reader.Read(y, row, columns);
                for (int x = 0; x < sourceWidth; x++)
                {
                    int s = x * Channels;
                    int p = (y * sourceWidth + x) * Channels;
                    int c = (y * sourceWidth + x) * 3;
                    float a = row[s + 3];
                    premultiplied[p] = row[s] * a;
                    premultiplied[p + 1] = row[s + 1] * a;
                    premultiplied[p + 2] = row[s + 2] * a;
                    premultiplied[p + 3] = a;
                    plain[c] = row[s];
                    plain[c + 1] = row[s + 1];
                    plain[c + 2] = row[s + 2];
                }
            }

            for (int y = 0; y < height; y++)
            {
                float fy = Math.Max(0f, Math.Min(sourceHeight - 1, (y + 0.5f) * sourceHeight / height - 0.5f));
                int y0 = (int)fy;
                int y1 = Math.Min(y0 + 1, sourceHeight - 1);
                float ty = fy - y0;
                for (int x = 0; x < width; x++)
                {
                    float fx = Math.Max(0f, Math.Min(sourceWidth - 1, (x + 0.5f) * sourceWidth / width - 0.5f));
                    int x0 = (int)fx;
                    int x1 = Math.Min(x0 + 1, sourceWidth - 1);
                    float tx = fx - x0;
                    float w00 = (1f - tx) * (1f - ty), w10 = tx * (1f - ty), w01 = (1f - tx) * ty, w11 = tx * ty;
                    int i00 = y0 * sourceWidth + x0, i10 = y0 * sourceWidth + x1, i01 = y1 * sourceWidth + x0, i11 = y1 * sourceWidth + x1;
                    float alpha = Blend(premultiplied, i00, i10, i01, i11, 3, Channels, w00, w10, w01, w11);
                    float r, g, b;
                    if (alpha > 0f)
                    {
                        r = Blend(premultiplied, i00, i10, i01, i11, 0, Channels, w00, w10, w01, w11) / alpha;
                        g = Blend(premultiplied, i00, i10, i01, i11, 1, Channels, w00, w10, w01, w11) / alpha;
                        b = Blend(premultiplied, i00, i10, i01, i11, 2, Channels, w00, w10, w01, w11) / alpha;
                    }
                    else
                    {
                        r = Blend(plain, i00, i10, i01, i11, 0, 3, w00, w10, w01, w11);
                        g = Blend(plain, i00, i10, i01, i11, 1, 3, w00, w10, w01, w11);
                        b = Blend(plain, i00, i10, i01, i11, 2, 3, w00, w10, w01, w11);
                    }
                    Write(result, (y * width + x) * Channels, r, g, b, alpha, linear);
                }
            }
            return result;
        }

        private static float Blend(float[] values, int i00, int i10, int i01, int i11, int channel, int stride, float w00, float w10, float w01, float w11)
        {
            return values[i00 * stride + channel] * w00 + values[i10 * stride + channel] * w10 + values[i01 * stride + channel] * w01 + values[i11 * stride + channel] * w11;
        }

        /// <summary>Writes one pixel. Encoded layouts arrive as 0..1 values, linear layouts as light that is clamped and sRGB encoded.</summary>
        private static void Write(byte[] target, int offset, float r, float g, float b, float a, bool linear)
        {
            if (linear)
            {
                r = LinearToSrgb(r);
                g = LinearToSrgb(g);
                b = LinearToSrgb(b);
            }
            target[offset] = ToByte(r);
            target[offset + 1] = ToByte(g);
            target[offset + 2] = ToByte(b);
            target[offset + 3] = ToByte(a);
        }

        private static byte ToByte(float value)
        {
            if (!(value > 0f)) return 0;
            if (value >= 1f) return 255;
            return (byte)(value * 255f + 0.5f);
        }

        internal static float LinearToSrgb(float value)
        {
            if (!(value > 0f)) return 0f;
            if (value >= 1f) return 1f;
            return value <= 0.0031308f ? value * 12.92f : 1.055f * (float)Math.Pow(value, 1.0 / 2.4) - 0.055f;
        }

        internal static float HalfToFloat(ushort half)
        {
            int sign = (half >> 15) & 1;
            int exponent = (half >> 10) & 0x1f;
            int mantissa = half & 0x3ff;
            float value;
            if (exponent == 0) value = mantissa / 1024f / 16384f;
            else if (exponent == 31) value = mantissa == 0 ? float.PositiveInfinity : float.NaN;
            else value = (1f + mantissa / 1024f) * (float)Math.Pow(2, exponent - 15);
            return sign == 1 ? -value : value;
        }

        /// <summary>Copies one source row out of native memory and converts the requested columns to 0..1 RGBA floats (linear light for half and float layouts).</summary>
        private sealed class RowReader
        {
            private readonly DecodedImage _image;
            private readonly bool _opaque;
            private readonly byte[] _bytes;
            private readonly ushort[] _shorts;
            private readonly float[] _floats;
            private readonly NativeArray<ushort> _shortView;
            private readonly NativeArray<float> _floatView;

            internal RowReader(DecodedImage image, bool opaque)
            {
                _image = image;
                _opaque = opaque;
                int values = image.Width * Channels;
                switch (image.Layout)
                {
                    case ImagePixelLayout.Rgba8:
                        _bytes = new byte[values];
                        break;
                    case ImagePixelLayout.Rgba16:
                    case ImagePixelLayout.RgbaHalf:
                        _shorts = new ushort[values];
                        _shortView = image.Data.Reinterpret<ushort>(1);
                        break;
                    default:
                        _floats = new float[values];
                        _floatView = image.Data.Reinterpret<float>(1);
                        break;
                }
            }

            /// <param name="columns">Source columns to convert.</param>
            internal void Read(int y, float[] target, int[] columns)
            {
                int count = columns.Length;
                switch (_image.Layout)
                {
                    case ImagePixelLayout.Rgba8:
                        NativeArray<byte>.Copy(_image.Data, y * _image.RowBytes, _bytes, 0, _bytes.Length);
                        for (int i = 0; i < count; i++)
                        {
                            int s = columns[i] * Channels;
                            target[s] = _bytes[s] * (1f / 255f);
                            target[s + 1] = _bytes[s + 1] * (1f / 255f);
                            target[s + 2] = _bytes[s + 2] * (1f / 255f);
                            target[s + 3] = _bytes[s + 3] * (1f / 255f);
                        }
                        break;
                    case ImagePixelLayout.Rgba16:
                        NativeArray<ushort>.Copy(_shortView, y * (_image.RowBytes / 2), _shorts, 0, _shorts.Length);
                        for (int i = 0; i < count; i++)
                        {
                            int s = columns[i] * Channels;
                            target[s] = _shorts[s] * (1f / 65535f);
                            target[s + 1] = _shorts[s + 1] * (1f / 65535f);
                            target[s + 2] = _shorts[s + 2] * (1f / 65535f);
                            target[s + 3] = _shorts[s + 3] * (1f / 65535f);
                        }
                        break;
                    case ImagePixelLayout.RgbaHalf:
                        NativeArray<ushort>.Copy(_shortView, y * (_image.RowBytes / 2), _shorts, 0, _shorts.Length);
                        for (int i = 0; i < count; i++)
                        {
                            int s = columns[i] * Channels;
                            target[s] = Finite(HalfToFloat(_shorts[s]));
                            target[s + 1] = Finite(HalfToFloat(_shorts[s + 1]));
                            target[s + 2] = Finite(HalfToFloat(_shorts[s + 2]));
                            target[s + 3] = Alpha(HalfToFloat(_shorts[s + 3]));
                        }
                        break;
                    default:
                        NativeArray<float>.Copy(_floatView, y * (_image.RowBytes / 4), _floats, 0, _floats.Length);
                        for (int i = 0; i < count; i++)
                        {
                            int s = columns[i] * Channels;
                            target[s] = Finite(_floats[s]);
                            target[s + 1] = Finite(_floats[s + 1]);
                            target[s + 2] = Finite(_floats[s + 2]);
                            target[s + 3] = Alpha(_floats[s + 3]);
                        }
                        break;
                }
                if (!_opaque) return;
                for (int i = 0; i < count; i++) target[columns[i] * Channels + 3] = 1f;
            }

            // HDR values beyond 1 stay so averages keep their energy; negative or invalid ones count as black.
            private static float Finite(float value) => value > 0f && value < float.MaxValue ? value : 0f;

            private static float Alpha(float value) => value > 0f ? Math.Min(1f, value) : 0f;
        }
    }
}
