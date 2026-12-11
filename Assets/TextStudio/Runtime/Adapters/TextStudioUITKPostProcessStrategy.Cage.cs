#if UNITY_6000_2_OR_NEWER
using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace TextStudio
{
    internal sealed partial class TextStudioUITKPostProcessStrategy
    {
        TextStudioCageQuad[] _cageQuads;

        static Rect CaptureCageSourceBounds(TextElement.GlyphsEnumerable glyphs, out int quadCount)
        {
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            quadCount = 0;
            foreach (TextElement.Glyph glyph in glyphs)
            {
                NativeSlice<Vertex> vertices = glyph.vertices;
                if (vertices.Length < 4) continue;
                quadCount++;
                Vector3 first = vertices[0].position;
                if (first == vertices[1].position && first == vertices[2].position && first == vertices[3].position) continue;
                for (int corner = 0; corner < 4; corner++)
                {
                    Vector2 point = ToCageSpace(vertices[corner].position);
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        void ApplyCage(TextElement.GlyphsEnumerable glyphs, TextStudioCageField field, Rect bounds, int quadCount)
        {
            if (field == null || quadCount == 0) return;
            if (_cageQuads == null || _cageQuads.Length < quadCount)
                Array.Resize(ref _cageQuads, TextStudioBufferCapacity.ForCount(quadCount));

            int index = 0;
            foreach (TextElement.Glyph glyph in glyphs)
            {
                NativeSlice<Vertex> vertices = glyph.vertices;
                if (vertices.Length < 4) continue;
                TextStudioCageQuad quad = new TextStudioCageQuad(
                    ToCageSpace(vertices[0].position), ToCageSpace(vertices[1].position),
                    ToCageSpace(vertices[2].position), ToCageSpace(vertices[3].position));
                if (!quad.TryDeform(field, bounds, _binding.CageStrength, _binding.CageGlyphMode,
                        out _cageQuads[index++], out string diagnostic))
                {
                    _binding.SetCageMeshDiagnostic(diagnostic);
                    return;
                }
            }

            index = 0;
            foreach (TextElement.Glyph glyph in glyphs)
            {
                NativeSlice<Vertex> vertices = glyph.vertices;
                if (vertices.Length < 4) continue;
                TextStudioCageQuad quad = _cageQuads[index++];
                for (int corner = 0; corner < 4; corner++)
                {
                    Vertex vertex = vertices[corner];
                    vertex.position = ToCageSpace(quad.GetCorner(corner));
                    vertices[corner] = vertex;
                }
            }
            _binding.SetCageMeshDiagnostic(string.Empty);
        }

        // UI Toolkit coordinates point down. The shared field and cage assets point up.
        static Vector3 ToCageSpace(Vector3 point) => new Vector3(point.x, -point.y, point.z);
    }
}
#endif
