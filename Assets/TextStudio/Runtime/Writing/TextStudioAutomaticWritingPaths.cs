using System;
using System.Collections.Generic;
using TextStudio.Geometry;
using Unity.Profiling;
using UnityEngine;

namespace TextStudio
{
    /// <summary>Font-owned, bounded estimates of pen paths derived from the filled glyph contours.</summary>
    internal sealed class TextStudioAutomaticWritingPaths
    {
        const int Resolution = 112;
        const int MaximumEntries = 64;
        static readonly ProfilerMarker RestoreProfilerMarker = new ProfilerMarker("Text Studio Writing Path Restore");
        static readonly ProfilerMarker InferenceProfilerMarker = new ProfilerMarker("Text Studio Writing Path Inference");
        CacheEntry[] _paths;
        int _pathCount;
        uint _revision;

        readonly struct CacheEntry
        {
            internal readonly ulong Key;
            internal readonly TextStudioPreparedWritingPath Path;

            internal CacheEntry(ulong key, TextStudioPreparedWritingPath path)
            {
                Key = key;
                Path = path;
            }
        }

        internal static ulong GlyphKey(uint glyph, bool outline) => ((ulong)glyph << 1) | (outline ? 1UL : 0UL);

        [Serializable]
        internal struct PreparedGlyph
        {
            [SerializeField] ulong _key;
            [SerializeField] Rect _bounds;
            [SerializeField] Vector2[] _positions;
            [SerializeField] int[] _strokeEnds;

            internal ulong Key => _key;

            internal PreparedGlyph(ulong key, TextStudioPreparedWritingPath path)
            {
                _key = key;
                _bounds = path?.Bounds ?? default;
                _positions = new Vector2[path?.PointCount ?? 0];
                _strokeEnds = new int[path?.StrokeCount ?? 0];
                for (int i = 0; i < _positions.Length; i++) _positions[i] = path.GetPoint(i).Position;
                for (int i = 0; i < _strokeEnds.Length; i++)
                {
                    TextStudioPreparedWritingStroke stroke = path.GetStroke(i);
                    _strokeEnds[i] = stroke.PointStart + stroke.PointCount;
                }
            }

            internal bool TryCreatePath(out TextStudioPreparedWritingPath path)
            {
                using var scope = RestoreProfilerMarker.Auto();
                path = null;
                int count = _positions?.Length ?? 0;
                if (_strokeEnds == null || _strokeEnds.Length == 0) return count == 0;
                if (_strokeEnds[_strokeEnds.Length - 1] != count) return false;
                int start = 0;
                foreach (int end in _strokeEnds)
                {
                    if (end <= start + 1 || end > count) return false;
                    start = end;
                }
                path = Prepare(new StrokePositions(_positions, _strokeEnds), _bounds, (_key & 1UL) != 0);
                return path != null;
            }
        }

        readonly struct StrokePositions
        {
            readonly List<Vector2[]> _paths;
            readonly Vector2[] _positions;
            readonly int[] _ends;

            internal StrokePositions(List<Vector2[]> paths)
            {
                _paths = paths;
                _positions = null;
                _ends = null;
            }

            internal StrokePositions(Vector2[] positions, int[] ends)
            {
                _paths = null;
                _positions = positions;
                _ends = ends;
            }

            internal int Count => _paths?.Count ?? _ends.Length;

            internal ReadOnlySpan<Vector2> GetStroke(int index)
            {
                if (_paths != null) return _paths[index];
                int start = index == 0 ? 0 : _ends[index - 1];
                return _positions.AsSpan(start, _ends[index] - start);
            }
        }

        internal TextStudioPreparedWritingPath Get(TextStudioFontAppearanceData font, uint glyph, bool outline)
        {
            if (_revision != font.Revision)
            {
                ClearPaths();
                _revision = font.Revision;
            }

            ulong key = GlyphKey(glyph, outline);
            // Glyph keys use at most 33 bits. Shifting the encoded key by one reserves zero for empty slots.
            ulong storedKey = key + 1;
            if (_paths != null)
            {
                int index = FindSlot(_paths, storedKey);
                if (_paths[index].Key == storedKey) return _paths[index].Path;
            }

            if (!font.TryGetPreparedAutomaticWritingPath(key, out TextStudioPreparedWritingPath path))
            {
                using (InferenceProfilerMarker.Auto()) path = Build(font, glyph, outline);
            }

            // Keep the existing eviction policy: hits survive until the next miss at capacity.
            if (_pathCount == MaximumEntries) ClearPaths();

            if (_paths == null || _pathCount * 2 == _paths.Length)
                GrowPaths();
            _paths[FindSlot(_paths, storedKey)] = new CacheEntry(storedKey, path);
            _pathCount++;
            return path;
        }

        static int FindSlot(CacheEntry[] paths, ulong storedKey)
        {
            int mask = paths.Length - 1;
            ulong hash = storedKey ^ (storedKey >> 7) ^ (storedKey >> 17) ^ (storedKey >> 28);
            int index = (int)(hash & (ulong)mask);
            while (paths[index].Key != 0 && paths[index].Key != storedKey)
                index = (index + 1) & mask;
            return index;
        }

        void GrowPaths()
        {
            var entries = new CacheEntry[_paths == null ? 8 : _paths.Length * 2];
            if (_paths != null)
            {
                foreach (CacheEntry entry in _paths)
                {
                    if (entry.Key != 0)
                        entries[FindSlot(entries, entry.Key)] = entry;
                }
            }

            _paths = entries;
        }

        void ClearPaths()
        {
            if (_pathCount == 0) return;
            Array.Clear(_paths, 0, _paths.Length);
            _pathCount = 0;
        }

        internal static TextStudioPreparedWritingPath Build(TextStudioFontAppearanceData font, uint glyph, bool outline)
        {
            MeasuredContourSet contours = font.GetContours(glyph, 0.001f);
            if (contours == null || contours.Count == 0) return null;
            Vector2[][] loops = new Vector2[contours.Count][];
            for (int i = 0; i < loops.Length; i++) loops[i] = contours.GetContour(i).ToArray();
            return Build(loops, outline);
        }

        internal static TextStudioPreparedWritingPath Build(Vector2[][] loops, bool outline)
        {
            Vector2 minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (Vector2[] loop in loops)
                foreach (Vector2 point in loop) { minimum = Vector2.Min(minimum, point); maximum = Vector2.Max(maximum, point); }
            if (!float.IsFinite(minimum.x) || maximum.x <= minimum.x || maximum.y <= minimum.y) return null;
            Rect bounds = Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
            List<Vector2[]> strokes = new List<Vector2[]>();
            if (outline)
            {
                foreach (Vector2[] loop in loops)
                {
                    if (loop.Length < 3) continue;
                    Vector2[] closed = new Vector2[loop.Length + 1];
                    Array.Copy(loop, closed, loop.Length);
                    closed[loop.Length] = loop[0];
                    strokes.Add(closed);
                }
            }
            else
            {
                float step = Mathf.Max(bounds.width, bounds.height) / (Resolution - 5);
                int width = Mathf.CeilToInt(bounds.width / step) + 5;
                int height = Mathf.CeilToInt(bounds.height / step) + 5;
                Vector2 origin = minimum - Vector2.one * (2 * step);
                bool[] mask = new bool[width * height];
                Fill(loops, mask, width, height, origin, step);
                Thin(mask, width, height);
                Trace(mask, width, height, origin, step, strokes);
            }
            return Prepare(new StrokePositions(strokes), bounds, outline);
        }

        // Even-odd fill of the cell centers, a row at a time: a cell is inside when an odd number of the row's edge crossings lie
        // to its right. Testing every cell against every edge made the first drawing of a glyph cost milliseconds. Crossings
        // are worked out in double precision, so the editor and players fill the same cells.
        static void Fill(Vector2[][] loops, bool[] mask, int width, int height, Vector2 origin, float step)
        {
            List<double> crossings = new List<double>();
            for (int y = 1; y < height - 1; y++)
            {
                Vector2 row = origin + new Vector2(1, y) * step;
                crossings.Clear();
                foreach (Vector2[] loop in loops)
                    for (int i = 0, j = loop.Length - 1; i < loop.Length; j = i++)
                    {
                        Vector2 a = loop[i], b = loop[j];
                        if ((a.y > row.y) == (b.y > row.y))
                            continue;
                        crossings.Add(((double)b.x - a.x) * ((double)row.y - a.y) / ((double)b.y - a.y) + a.x);
                    }
                if (crossings.Count == 0)
                    continue;

                crossings.Sort();
                int passed = 0;
                for (int x = 1; x < width - 1; x++)
                {
                    Vector2 point = origin + new Vector2(x, y) * step;
                    while (passed < crossings.Count && crossings[passed] <= point.x) passed++;
                    mask[y * width + x] = ((crossings.Count - passed) & 1) == 1;
                }
            }
        }

        // Two-pass topology-preserving thinning keeps counters and connected strokes intact. Each pass decides on the mask as
        // it was before the pass, and a pixel whose neighbors are all set never goes, so the passes visit only the edge of
        // the shape, which moves inward as it thins.
        static void Thin(bool[] mask, int width, int height)
        {
            int[] offsets = {-width, -width + 1, 1, width + 1, width, width - 1, -1, -width - 1};
            List<int> removed = new List<int>();
            List<int> edge = new List<int>();
            bool[] onEdge = new bool[mask.Length];
            for (int y = 1; y < height - 1; y++)
                for (int x = 1; x < width - 1; x++)
                {
                    int index = y * width + x;
                    if (!mask[index]) continue;
                    for (int n = 0; n < 8; n++)
                    {
                        if (mask[index + offsets[n]]) continue;
                        edge.Add(index);
                        onEdge[index] = true;
                        break;
                    }
                }
            for (int iteration = 0; iteration < Resolution; iteration++)
            {
                bool changed = false;
                for (int pass = 0; pass < 2; pass++)
                {
                    removed.Clear();
                    foreach (int index in edge)
                    {
                        if (!mask[index]) continue;
                        int neighbors = 0, transitions = 0;
                        for (int n = 0; n < 8; n++)
                        {
                            bool current = mask[index + offsets[n]];
                            if (current) neighbors++;
                            if (!current && mask[index + offsets[(n + 1) % 8]]) transitions++;
                        }
                        if (neighbors < 2 || neighbors > 6 || transitions != 1) continue;
                        bool north = mask[index - width], east = mask[index + 1], south = mask[index + width], west = mask[index - 1];
                        if (pass == 0 ? (north && east && south) || (east && south && west)
                            : (north && east && west) || (north && south && west)) continue;
                        removed.Add(index);
                    }
                    foreach (int index in removed) mask[index] = false;
                    foreach (int index in removed)
                        for (int n = 0; n < 8; n++)
                        {
                            int next = index + offsets[n];
                            if (!mask[next] || onEdge[next]) continue;
                            edge.Add(next);
                            onEdge[next] = true;
                        }
                    changed |= removed.Count > 0;
                }
                if (!changed) break;
                int kept = 0;
                for (int i = 0; i < edge.Count; i++)
                    if (mask[edge[i]]) edge[kept++] = edge[i];
                edge.RemoveRange(kept, edge.Count - kept);
            }
        }

        static void Trace(bool[] mask, int width, int height, Vector2 origin, float scale, List<Vector2[]> strokes)
        {
            List<int>[] edges = new List<int>[mask.Length];
            for (int index = 0; index < mask.Length; index++)
            {
                if (!mask[index]) continue;
                edges[index] = new List<int>(3);
                int x = index % width, y = index / width;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if ((dx == 0 && dy == 0) || x + dx < 0 || x + dx >= width || y + dy < 0 || y + dy >= height) continue;
                        int next = index + dy * width + dx;
                        if (!mask[next]) continue;
                        if (dx != 0 && dy != 0 && (mask[index + dx] || mask[index + dy * width])) continue;
                        edges[index].Add(next);
                    }
            }
            for (int stroke = 0; stroke < 256; stroke++)
            {
                int start = -1;
                // Prefer a topmost endpoint. Remaining cycles start at their topmost pixel.
                for (int endpointPass = 0; endpointPass < 2 && start < 0; endpointPass++)
                    for (int y = height - 1; y >= 0 && start < 0; y--)
                        for (int x = 0; x < width; x++)
                        {
                            int index = y * width + x;
                            if (edges[index] != null && (endpointPass == 0 ? edges[index].Count == 1 : edges[index].Count > 0)) { start = index; break; }
                        }
                if (start < 0) break;
                List<Vector2> points = new List<Vector2>();
                int current = start;
                Vector2 direction = Vector2.down;
                points.Add(origin + new Vector2(current % width, current / width) * scale);
                while (edges[current].Count > 0)
                {
                    int next = edges[current][0];
                    float best = float.NegativeInfinity;
                    foreach (int candidate in edges[current])
                    {
                        Vector2 delta = new Vector2(candidate % width - current % width, candidate / width - current / width).normalized;
                        float score = Vector2.Dot(direction, delta);
                        if (score > best) { best = score; next = candidate; }
                    }
                    edges[current].Remove(next); edges[next].Remove(current);
                    Vector2 position = origin + new Vector2(next % width, next / width) * scale;
                    direction = (position - points[points.Count - 1]).normalized;
                    points.Add(position); current = next;
                    if (current == start) break;
                }
                if (points.Count < 3) continue;
                Vector2[] smooth = points.ToArray();
                for (int i = 1; i < smooth.Length - 1; i++) smooth[i] = (points[i - 1] + points[i] * 2 + points[i + 1]) * 0.25f;
                strokes.Add(smooth);
            }
        }

        static TextStudioPreparedWritingPath Prepare(StrokePositions paths, Rect bounds, bool outline)
        {
            int pointCount = 0;
            float total = 0;
            for (int stroke = 0; stroke < paths.Count; stroke++)
            {
                ReadOnlySpan<Vector2> path = paths.GetStroke(stroke);
                pointCount += path.Length;
                for (int i = 1; i < path.Length; i++) total += Vector2.Distance(path[i - 1], path[i]);
            }
            if (total <= 0) return null;

            var points = new TextStudioPreparedWritingPoint[pointCount];
            var strokes = new TextStudioPreparedWritingStroke[paths.Count];
            int first = 0;
            float traversed = 0;
            TextStudioDeterministicHash64 hash = default;
            for (int stroke = 0; stroke < strokes.Length; stroke++)
            {
                ReadOnlySpan<Vector2> path = paths.GetStroke(stroke);
                float length = 0;
                for (int i = 1; i < path.Length; i++) length += Vector2.Distance(path[i - 1], path[i]);
                float distance = 0;
                for (int i = 0; i < path.Length; i++)
                {
                    if (i > 0) distance += Vector2.Distance(path[i - 1], path[i]);
                    Vector2 tangent = path[Mathf.Min(i + 1, path.Length - 1)] - path[Mathf.Max(0, i - 1)];
                    points[first + i] = new TextStudioPreparedWritingPoint(path[i], tangent, 1f, 0f, distance, distance / Mathf.Max(length, 0.00001f));
                    hash.Add(path[i]);
                }
                strokes[stroke] = new TextStudioPreparedWritingStroke(TextStudioStackItemId.Create("writing.auto." + stroke),
                    outline ? TextStudioWritingStrokeRole.Outline : TextStudioWritingStrokeRole.Centerline,
                    first, path.Length, length, traversed / total, length / total, bounds, outline);
                first += path.Length;
                traversed += length;
            }
            return new TextStudioPreparedWritingPath(points, strokes, bounds, total, hash.Value);
        }
    }
}
