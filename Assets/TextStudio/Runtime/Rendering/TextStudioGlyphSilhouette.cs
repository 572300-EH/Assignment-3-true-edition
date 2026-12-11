using System;
using System.Collections.Generic;
using TextStudio.Geometry;
using UnityEngine;

namespace TextStudio
{
    /// <summary>Derives one backing boundary before any paint, bevel or shadow is evaluated.</summary>
    internal static class TextStudioGlyphSilhouette
    {
        internal readonly struct Input
        {
            internal readonly TextStudio2DTMPGlyphPlane Plane;
            readonly TextStudioFontAppearanceData _font;
            readonly uint _glyph;
            readonly float _tolerance;
            readonly TextStudioColorSource _image;
            readonly TextStudioColorContours _ink;
            readonly Matrix4x4 _toOwner;
            internal Input(TextStudioFontAppearanceData font, uint glyph, in TextStudio2DTMPGlyphPlane plane, float tolerance, in Matrix4x4 toOwner)
            { _font = font; _glyph = glyph; Plane = plane; _tolerance = tolerance; _toOwner = toOwner; _image = null; _ink = null; }
            internal Input(TextStudioColorSource image, TextStudioColorContours ink, in TextStudio2DTMPGlyphPlane plane, in Matrix4x4 toOwner)
            { _image = image; _ink = ink; Plane = plane; _toOwner = toOwner; _font = null; _glyph = 0; _tolerance = 0; }
            internal void AppendTo(List<Vector2[]> target)
            {
                if (_image == null) Append(target, _font, _glyph, in Plane, _toOwner, _tolerance);
                else AppendImage(target, _image, _ink, in Plane, in _toOwner);
            }
        }

        internal static TextStudio2DSurfaceGeometry Build(IReadOnlyList<Vector2[]> contours, float padding, float bridgeRadius, bool fillHoles, float tolerance)
        {
            if (!float.IsFinite(padding) || padding < 0 || !float.IsFinite(bridgeRadius) || bridgeRadius < 0)
                throw new ArgumentOutOfRangeException(nameof(padding));
            Vector2[][] boundary = PolygonGeometry.Union(contours);
            // Morphological closing joins nearby letters without inventing a convex hull across distant words.
            if (bridgeRadius > 0)
                boundary = PolygonGeometry.Offset(PolygonGeometry.Offset(boundary, bridgeRadius, tolerance), -bridgeRadius, tolerance);
            if (padding > 0) boundary = PolygonGeometry.Offset(boundary, padding, tolerance);
            if (fillHoles)
            {
                List<Vector2[]> exterior = new List<Vector2[]>(boundary.Length);
                foreach (Vector2[] contour in boundary)
                    if (PolygonGeometry.SignedArea(contour) > 0) exterior.Add(contour);
                boundary = exterior.ToArray();
            }
            return new TextStudio2DSurfaceGeometry(boundary);
        }

        internal static void Append(List<Vector2[]> target, TextStudioFontAppearanceData font, uint glyph,
            in TextStudio2DTMPGlyphPlane plane, Matrix4x4 transform, float tolerance)
        {
            bool reflected = PoseOrientation(in plane, in transform) < 0;
            MeasuredContourSet contours = font.GetContours(glyph, tolerance, plane.NativeFaceOffsetEm);
            if (contours == null) throw new InvalidOperationException("The selected glyph has no prepared font contours.");
            for (int index = 0; index < contours.Count; index++)
            {
                ReadOnlySpan<Vector2> source = contours.GetContour(index);
                Vector2[] points = new Vector2[source.Length];
                for (int point = 0; point < points.Length; point++)
                    points[reflected ? points.Length - 1 - point : point] = transform.MultiplyPoint3x4(plane.Position(source[point]));
                target.Add(points);
            }
        }

        static float PoseOrientation(in TextStudio2DTMPGlyphPlane plane, in Matrix4x4 transform)
        {
            RequirePlanar(in plane);
            Vector3 horizontal = plane.BottomRight - plane.BottomLeft, vertical = plane.TopLeft - plane.BottomLeft;
            return (transform.m00 * transform.m11 - transform.m01 * transform.m10) * (horizontal.x * vertical.y - horizontal.y * vertical.x);
        }

        static void RequirePlanar(in TextStudio2DTMPGlyphPlane plane)
        {
            if (Mathf.Abs(plane.BottomLeft.z - plane.TopLeft.z) > .0001f || Mathf.Abs(plane.BottomLeft.z - plane.TopRight.z) > .0001f ||
                Mathf.Abs(plane.BottomLeft.z - plane.BottomRight.z) > .0001f)
                throw new NotSupportedException("Glyph-derived backings require planar 2D glyph poses.");
        }

        static void AppendImage(List<Vector2[]> target, TextStudioColorSource image, TextStudioColorContours ink,
            in TextStudio2DTMPGlyphPlane plane, in Matrix4x4 toOwner)
        {
            Vector2 origin = image.Positions[0], diagonal = image.Positions[2] - origin;
            Vector2 left = image.Positions[1] - origin, right = image.Positions[3] - origin;
            float leftArea = Cross(diagonal, left), rightArea = Cross(diagonal, right);
            if (leftArea * rightArea >= 0) throw new InvalidOperationException("The image has a degenerate or folded source plane.");
            RequirePlanar(in plane);
            Vector3 posed = toOwner.MultiplyPoint3x4(plane.BottomLeft);
            Vector3 posedDiagonal = toOwner.MultiplyVector(plane.TopRight - plane.BottomLeft);
            Vector3 posedLeft = toOwner.MultiplyVector(plane.TopLeft - plane.BottomLeft), posedRight = toOwner.MultiplyVector(plane.BottomRight - plane.BottomLeft);
            float posedLeftArea = Cross(posedDiagonal, posedLeft), posedRightArea = Cross(posedDiagonal, posedRight);
            float minimumArea = 1e-6f * Mathf.Max(posedDiagonal.sqrMagnitude, Mathf.Max(posedLeft.sqrMagnitude, posedRight.sqrMagnitude));
            if (Mathf.Abs(posedLeftArea) <= minimumArea || Mathf.Abs(posedRightArea) <= minimumArea)
                throw new NotSupportedException("A posed image triangle is collapsed. Glyph Silhouette needs two nondegenerate triangles.");
            if (Mathf.Sign(posedLeftArea) == Mathf.Sign(posedRightArea))
                throw new NotSupportedException("The posed image triangles fold across their shared diagonal. Glyph Silhouette needs a non-overlapping image plane.");
            bool reflected = Mathf.Sign(posedLeftArea) != Mathf.Sign(leftArea);
            // TMP submits BL/TL/TR and TR/BR/BL. Across their diagonal a planar cage can change a contour edge's slope.
            Vector3 affineRight = (Cross(right, left) * posedDiagonal + rightArea * posedLeft) / leftArea;
            bool splitDiagonal = (affineRight - posedRight).sqrMagnitude > 1e-12f * Mathf.Max(posedDiagonal.sqrMagnitude, posedRight.sqrMagnitude);
            for (int i = 0; i < ink.Count; i++)
            {
                ReadOnlySpan<Vector2> loop = ink.Loop(i);
                int count = loop.Length;
                if (splitDiagonal)
                    for (int j = 0, k = loop.Length - 1; j < loop.Length; k = j++)
                        if (Cross(diagonal, loop[k] - origin) * Cross(diagonal, loop[j] - origin) < 0) count++;
                Vector2[] output = new Vector2[count];
                int written = 0;
                Vector2 previous = loop[loop.Length - 1] - origin;
                float previousSide = Cross(diagonal, previous);
                for (int j = 0; j < loop.Length; j++)
                {
                    Vector2 relative = loop[j] - origin;
                    float side = Cross(diagonal, relative);
                    if (splitDiagonal && previousSide * side < 0)
                    {
                        Vector2 crossing = Vector2.LerpUnclamped(previous, relative, previousSide / (previousSide - side));
                        output[reflected ? count - 1 - written : written] = posed + posedDiagonal * (Vector2.Dot(crossing, diagonal) / diagonal.sqrMagnitude);
                        written++;
                    }
                    bool inLeft = side * leftArea >= 0;
                    Vector3 offset = (Cross(relative, inLeft ? left : right) * posedDiagonal + side * (inLeft ? posedLeft : posedRight)) / (inLeft ? leftArea : rightArea);
                    output[reflected ? count - 1 - written : written] = posed + offset;
                    written++;
                    previous = relative; previousSide = side;
                }
                target.Add(output);
            }
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        internal static void HashPlane(ref TextStudioDeterministicHash64 hash, in TextStudio2DTMPGlyphPlane plane)
        {
            hash.Add(plane.BottomLeft); hash.Add(plane.TopLeft); hash.Add(plane.TopRight); hash.Add(plane.BottomRight);
            hash.Add(plane.EmMinimum); hash.Add(plane.EmSize); hash.Add(plane.NativeFaceOffsetEm);
        }
    }
}
