using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;

namespace TextStudio.Geometry
{
    /// <summary>A closed boundary in the source rectangle. Parents precede children and share component indices with their holes.</summary>
    public sealed class TextStudioAlphaContourLoop
    {
        public Vector2[] Points { get; }
        public bool IsHole { get; }
        public int ComponentIndex { get; }
        public int ParentIndex { get; }

        internal TextStudioAlphaContourLoop(Vector2[] points, bool isHole, int componentIndex, int parentIndex)
        {
            Points = points;
            IsHole = isHole;
            ComponentIndex = componentIndex;
            ParentIndex = parentIndex;
        }
    }

    /// <summary>Caller-owned boundaries, the certified grid and float conversion errors, and deterministic tracing work counts.</summary>
    public sealed class TextStudioAlphaContourResult
    {
        public TextStudioAlphaContourLoop[] Loops { get; }
        public float RasterAllowance { get; }
        public float CoordinateAllowance { get; }
        public int RasterCellCount { get; }
        public int BoundarySegmentCount { get; }
        public int ContainmentTests { get; }

        internal TextStudioAlphaContourResult(TextStudioAlphaContourLoop[] loops, float rasterAllowance, float coordinateAllowance,
            int rasterCellCount, int boundarySegmentCount, int containmentTests)
        {
            Loops = loops;
            RasterAllowance = rasterAllowance;
            CoordinateAllowance = coordinateAllowance;
            RasterCellCount = rasterCellCount;
            BoundarySegmentCount = boundarySegmentCount;
            ContainmentTests = containmentTests;
        }
    }

    /// <summary>Bounded marching squares over pixel centers. Foreground uses four-connectivity and background uses eight-connectivity.</summary>
    public static class TextStudioAlphaContours
    {
        readonly struct Point
        {
            internal readonly int X, Y;
            internal Point(int x, int y) { X = x; Y = y; }
            internal long Key => ((long)X << 32) | (uint)Y;
            internal static Point From(long key) => new Point((int)(key >> 32), (int)key);
        }
        sealed class Loop
        {
            internal Point[] Points;
            internal long Area;
            internal int Parent = -1;
        }
        /// <summary>Trace tightly packed, bottom-row-first 8-bit alpha. A nonzero pixel at the threshold is foreground.</summary>
        public static TextStudioAlphaContourResult Trace(ReadOnlySpan<byte> alpha, int width, int height, Rect bounds,
            byte alphaThreshold, float maximumPositionError, int maximumBoundaryVertices = 65536,
            int maximumContainmentTests = 4000000, CancellationToken cancellationToken = default)
        {
            return TracePixels(alpha, 1, width, height, bounds, alphaThreshold, maximumPositionError,
                maximumBoundaryVertices, maximumContainmentTests, cancellationToken);
        }

        /// <summary>Trace the alpha channel directly from a bottom-row-first RGBA snapshot.</summary>
        public static TextStudioAlphaContourResult TraceRgba(ReadOnlySpan<Color32> rgba, int width, int height, Rect bounds,
            byte alphaThreshold, float maximumPositionError, int maximumBoundaryVertices = 65536,
            int maximumContainmentTests = 4000000, CancellationToken cancellationToken = default)
        {
            return TracePixels(MemoryMarshal.AsBytes(rgba), 4, width, height, bounds, alphaThreshold, maximumPositionError,
                maximumBoundaryVertices, maximumContainmentTests, cancellationToken);
        }

        static TextStudioAlphaContourResult TracePixels(ReadOnlySpan<byte> pixels, int stride, int width, int height, Rect bounds,
            byte alphaThreshold, float maximumPositionError, int maximumBoundaryVertices, int maximumContainmentTests,
            CancellationToken cancellationToken)
        {
            if (width <= 0 || height <= 0 || width > 4096 || height > 4096 || pixels.Length != (long)width * height * stride)
                throw new ArgumentException("Supply complete pixels for a positive image up to 4096 by 4096.", nameof(pixels));
            if (!float.IsFinite(bounds.xMin) || !float.IsFinite(bounds.yMin) || !float.IsFinite(bounds.xMax) ||
                !float.IsFinite(bounds.yMax) || bounds.width <= 0 || bounds.height <= 0)
                throw new ArgumentException("Image bounds must be finite and have positive area.", nameof(bounds));
            if (!float.IsFinite(maximumPositionError) || maximumPositionError <= 0)
                throw new ArgumentOutOfRangeException(nameof(maximumPositionError));
            if (maximumBoundaryVertices < 4 || maximumBoundaryVertices > 262144)
                throw new ArgumentOutOfRangeException(nameof(maximumBoundaryVertices));
            if (maximumContainmentTests < 1 || maximumContainmentTests > 16000000)
                throw new ArgumentOutOfRangeException(nameof(maximumContainmentTests));
            cancellationToken.ThrowIfCancellationRequested();
            double stepX = (double)bounds.width / width, stepY = (double)bounds.height / height;
            double raster = .5d * Math.Sqrt(stepX * stepX + stepY * stepY);
            if (raster > maximumPositionError)
                throw new InvalidOperationException("The owned raster is too coarse for the requested silhouette error. Prepare a denser image or explicitly raise the error allowance.");
            float[] gridX = CoordinateGrid(bounds.x, stepX, width), gridY = CoordinateGrid(bounds.y, stepY, height);
            var next = new Dictionary<long, long>(); var starts = new List<long>();
            int segments = 0;
            for (int y = -1; y < height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (int x = -1; x < width; x++)
                {
                    int mask = (Opaque(pixels, stride, width, height, x, y, alphaThreshold) ? 1 : 0) |
                        (Opaque(pixels, stride, width, height, x + 1, y, alphaThreshold) ? 2 : 0) |
                        (Opaque(pixels, stride, width, height, x + 1, y + 1, alphaThreshold) ? 4 : 0) |
                        (Opaque(pixels, stride, width, height, x, y + 1, alphaThreshold) ? 8 : 0);
                    Point b = new Point(2 * x + 2, 2 * y + 1), r = new Point(2 * x + 3, 2 * y + 2),
                        t = new Point(2 * x + 2, 2 * y + 3), l = new Point(2 * x + 1, 2 * y + 2);
                    switch (mask)
                    {
                        case 1: Add(b, l); break; case 2: Add(r, b); break; case 3: Add(r, l); break;
                        case 4: Add(t, r); break; case 5: Add(b, l); Add(t, r); break; case 6: Add(t, b); break;
                        case 7: Add(t, l); break; case 8: Add(l, t); break; case 9: Add(b, t); break;
                        case 10: Add(r, b); Add(l, t); break; case 11: Add(r, t); break; case 12: Add(l, r); break;
                        case 13: Add(b, r); break; case 14: Add(l, b); break;
                    }
                }
            }
            var loops = new List<Loop>();
            foreach (long start in starts)
            {
                if (!next.ContainsKey(start)) continue;
                cancellationToken.ThrowIfCancellationRequested();
                var points = new List<Point>(); long current = start;
                do
                {
                    points.Add(Point.From(current));
                    if (!next.TryGetValue(current, out long following)) throw new InvalidOperationException("Binary image boundary was not a closed directed loop.");
                    next.Remove(current); current = following;
                } while (current != start);
                var retained = new List<Point>();
                for (int i = 0; i < points.Count; i++)
                {
                    Point a = points[(i + points.Count - 1) % points.Count], b = points[i], c = points[(i + 1) % points.Count];
                    if ((long)(b.X - a.X) * (c.Y - b.Y) != (long)(b.Y - a.Y) * (c.X - b.X)) retained.Add(b);
                }
                long area = 0;
                for (int i = 0; i < retained.Count; i++) { Point a = retained[i], b = retained[(i + 1) % retained.Count]; area += (long)a.X * b.Y - (long)a.Y * b.X; }
                if (retained.Count < 3 || area == 0) throw new InvalidOperationException("Image tracing produced a collapsed boundary; no partial silhouette was published.");
                loops.Add(new Loop { Points = retained.ToArray(), Area = area });
            }
            int tests = 0;
            for (int i = 0; i < loops.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested(); Loop loop = loops[i]; Point a = loop.Points[0], b = loop.Points[1];
                double sign = loop.Area > 0 ? 1d : -1d, divisor = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
                double px = .5d * (a.X + b.X) - sign * (b.Y - a.Y) / divisor * .125d;
                double py = .5d * (a.Y + b.Y) + sign * (b.X - a.X) / divisor * .125d;
                long smallest = long.MaxValue;
                for (int j = 0; j < loops.Count; j++)
                {
                    if (++tests > maximumContainmentTests) throw new InvalidOperationException("Image boundary containment exceeded its explicit work budget.");
                    long area = Math.Abs(loops[j].Area);
                    if (i == j || area <= Math.Abs(loop.Area) || area >= smallest || !Contains(loops[j].Points, px, py, ref tests, maximumContainmentTests)) continue;
                    loop.Parent = j; smallest = area;
                }
                if (loop.Area < 0 && loop.Parent < 0 || loop.Parent >= 0 && (loop.Area > 0) == (loops[loop.Parent].Area > 0))
                    throw new InvalidOperationException("Image boundaries did not preserve alternating foreground/background containment.");
            }
            var order = new List<int>(); var pending = new Stack<int>();
            for (int i = loops.Count - 1; i >= 0; i--) if (loops[i].Parent < 0) pending.Push(i);
            while (pending.Count > 0)
            {
                int i = pending.Pop(); order.Add(i);
                for (int j = loops.Count - 1; j >= 0; j--) if (loops[j].Parent == i) pending.Push(j);
            }
            var contours = new TextStudioAlphaContourLoop[loops.Count];
            var remap = new int[loops.Count];
            int component = -1; double conversion = 0d;
            for (int i = 0; i < order.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested(); Loop loop = loops[order[i]]; remap[order[i]] = i;
                int parent = loop.Parent < 0 ? -1 : remap[loop.Parent]; bool hole = loop.Area < 0;
                if (!hole) component++;
                int owner = hole ? contours[parent].ComponentIndex : component;
                var positions = new Vector2[loop.Points.Length];
                for (int p = 0; p < positions.Length; p++)
                {
                    double x = bounds.x + loop.Points[p].X * .5d * stepX, y = bounds.y + loop.Points[p].Y * .5d * stepY;
                    positions[p] = new Vector2(gridX[loop.Points[p].X], gridY[loop.Points[p].Y]);
                    conversion = Math.Max(conversion, Math.Sqrt((positions[p].x - x) * (positions[p].x - x) + (positions[p].y - y) * (positions[p].y - y)));
                }
                for (int p = 0; p < positions.Length; p++)
                {
                    Vector2 incoming = positions[p] - positions[(p + positions.Length - 1) % positions.Length];
                    Vector2 outgoing = positions[(p + 1) % positions.Length] - positions[p];
                    if (incoming.x == 0 && incoming.y == 0 || outgoing.x == 0 && outgoing.y == 0)
                        throw new InvalidOperationException("EM conversion collapsed an image boundary edge. Use better-conditioned bounds or a lower raster density.");
                }
                contours[i] = new TextStudioAlphaContourLoop(positions, hole, owner, parent);
            }
            float rasterAllowance = RoundUp(raster), conversionAllowance = RoundUp(conversion);
            if ((double)rasterAllowance + conversionAllowance > maximumPositionError)
                throw new InvalidOperationException("Raster support plus EM conversion exceeds the requested silhouette error allowance.");
            return new TextStudioAlphaContourResult(contours, rasterAllowance, conversionAllowance,
                (width + 1) * (height + 1), segments, tests);

            void Add(Point from, Point to)
            {
                if (++segments > maximumBoundaryVertices) throw new InvalidOperationException("Image silhouette exceeds the explicit boundary-memory budget. Prepare a smaller image or explicitly raise the boundary budget.");
                if (next.ContainsKey(from.Key)) throw new InvalidOperationException("Ambiguous directed image boundary; no partial silhouette was published.");
                next.Add(from.Key, to.Key); starts.Add(from.Key);
            }
        }
        static float[] CoordinateGrid(float origin, double step, int pixels)
        {
            var grid = new float[pixels * 2 + 1];
            for (int i = 0; i < grid.Length; i++)
            {
                grid[i] = (float)(origin + i * .5d * step);
                if (i > 0 && grid[i] <= grid[i - 1])
                    throw new InvalidOperationException("EM conversion collapses distinct image grid coordinates. Use better-conditioned bounds or a lower raster density.");
            }
            return grid;
        }
        static bool Opaque(ReadOnlySpan<byte> pixels, int stride, int width, int height, int x, int y, byte threshold)
        {
            if ((uint)x >= (uint)width || (uint)y >= (uint)height) return false;
            byte alpha = pixels[(y * width + x + 1) * stride - 1];
            return alpha != 0 && alpha >= threshold;
        }
        static bool Contains(Point[] points, double x, double y, ref int tests, int budget)
        {
            bool inside = false;
            for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
            {
                if (++tests > budget) throw new InvalidOperationException("Image boundary containment exceeded its explicit work budget.");
                Point a = points[i], b = points[j];
                if ((a.Y > y) != (b.Y > y) && x < (double)(b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }
        static float RoundUp(double value)
        {
            float f = (float)value;
            return f < value ? BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(f) + 1) : f;
        }
    }
}
