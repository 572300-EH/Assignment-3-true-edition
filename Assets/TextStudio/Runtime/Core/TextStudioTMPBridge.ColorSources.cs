using System;
using System.Collections.Generic;
using ImpossibleRobert.Common;
using TMPro;
using UnityEngine;

namespace TextStudio
{
    internal sealed partial class TextStudioTMPBridge
    {
        const float ColorCoordinatesPerEm = 1048576;
        readonly Dictionary<ulong, int> _colorSourceIndices = new Dictionary<ulong, int>();
        TextStudioColorSource[] _colorSources = Array.Empty<TextStudioColorSource>();
        int _colorSourceCount;

        void ResetColorSources()
        {
            if (_colorSourceCount > 0) Array.Clear(_colorSources, 0, _colorSourceCount);
            _colorSourceCount = 0;
            _colorSourceIndices.Clear();
        }

        int RegisterColorSource(TMP_TextInfo textInfo, in TMP_CharacterInfo character)
        {
            if (character.elementType != TMP_TextElementType.Sprite) return -1;
            Span<Vector2> positions = stackalloc Vector2[4], coordinates = stackalloc Vector2[4];
            if (!ReadSpriteGeometry(textInfo, in character, positions, coordinates, false, out Texture texture, out ulong key)) return -1;
            if (_colorSourceIndices.TryGetValue(key, out int existing)) return existing;
            TextStudioColorSource source = CreateSpriteSource(texture, positions, coordinates);
            if (source.IsEmpty) return -1;
            if (_colorSourceCount == _colorSources.Length) Array.Resize(ref _colorSources, Math.Max(4, _colorSourceCount * 2));
            int index = _colorSourceCount++;
            _colorSources[index] = source;
            _colorSourceIndices.Add(key, index);
            return index;
        }

        internal TextStudioColorSource ReadGroupImage(TMP_TextInfo textInfo, in TMP_CharacterInfo character,
            Dictionary<ulong, TextStudioColorSource> current, Dictionary<ulong, TextStudioColorSource> previous)
        {
            if (_tmpText == null) FindTMP();
            if (_tmpText == null) return null;
            Span<Vector2> positions = stackalloc Vector2[4], coordinates = stackalloc Vector2[4];
            if (!ReadSpriteGeometry(textInfo, in character, positions, coordinates, true, out Texture texture, out ulong key)) return null;
            if (current.TryGetValue(key, out TextStudioColorSource source)) return source;
            if (current.Count >= TextStudioColorFieldCache.MaximumSources) return null;
            if (previous == null || !previous.TryGetValue(key, out source)) source = CreateSpriteSource(texture, positions, coordinates);
            if (source.IsEmpty) return null;
            current.Add(key, source);
            return source;
        }

        TextStudioColorSource CreateSpriteSource(Texture texture, ReadOnlySpan<Vector2> positions, ReadOnlySpan<Vector2> coordinates) =>
            new TextStudioColorSource(texture, positions.ToArray(), coordinates.ToArray(), new[] { 0, 1, 2, 2, 3, 0 }, _hub.InlineColorAlphaThreshold, false, 0, fromTmpSprite: true);

        bool ReadSpriteGeometry(TMP_TextInfo textInfo, in TMP_CharacterInfo character, Span<Vector2> positions, Span<Vector2> coordinates,
            bool useNativeCorners, out Texture texture, out ulong key)
        {
            texture = null; key = 0;
            if (character.elementType != TMP_TextElementType.Sprite || !character.isVisible || !IsCharacterVertexRangeValid(textInfo, in character)) return false;
            Material material = _materialEffectAdapter.ResolveSourceMaterial(_tmpText, character.materialReferenceIndex);
            texture = material != null ? material.mainTexture : null;
            if (texture == null) return false;
            ref readonly TMP_MeshInfo mesh = ref textInfo.meshInfo[character.materialReferenceIndex];
            int start = character.vertexIndex;
            if (mesh.uvs0 == null || start + 3 >= mesh.uvs0.Length) return false;
            float em = Mathf.Max(.0001f, ResolveEffectUnitScale(_tmpText, in character));
            if (useNativeCorners)
            {
                // A grouped pass-through label keeps native TMP authoritative. Its current mesh may already be posed.
                Vector3 origin = character.vertex_BL.position;
                positions[0] = Vector2.zero; positions[1] = RoundColorSourcePosition((character.vertex_TL.position - origin) / em);
                positions[2] = RoundColorSourcePosition((character.vertex_TR.position - origin) / em);
                positions[3] = RoundColorSourcePosition((character.vertex_BR.position - origin) / em);
            }
            else
                for (int corner = 0; corner < 4; corner++) positions[corner] = RoundColorSourcePosition((mesh.vertices[start + corner] - mesh.vertices[start]) / em);
            NormalizeSpriteQuad(in character, em, positions);

            TextStudioDeterministicHash64 hash = default;
            hash.Add(texture.GetStableId()); hash.Add(_hub.InlineColorAlphaThreshold);
            for (int corner = 0; corner < 4; corner++)
            {
                Vector4 uv = mesh.uvs0[start + corner];
                coordinates[corner] = new Vector2(uv.x, uv.y);
                Vector2 position = positions[corner];
                hash.Add(position.x); hash.Add(position.y); hash.Add(uv.x); hash.Add(uv.y);
            }
            key = hash.Value;
            return true;
        }

        static void NormalizeSpriteQuad(in TMP_CharacterInfo character, float em, Span<Vector2> positions)
        {
            if (character.textElement is not TMP_SpriteCharacter sprite || sprite.glyph == null || character.scale <= 0f)
                return;

            Vector2 topLeft = positions[1], topRight = positions[2], bottomRight = positions[3];
            if (topLeft.x != 0f || bottomRight.y != 0f || topLeft.y != topRight.y || bottomRight.x != topRight.x ||
                topRight.x <= 0f || topRight.y <= 0f) return;

            // Layout and alignment round each vertex separately. Compare with the unplaced glyph size
            // so deliberately widened, compressed, or rotated quads keep their measured geometry.
            double unitsToEm = character.scale / (double)em;
            if (em > .0001f && sprite.textAsset is TMP_SpriteAsset asset && asset.faceInfo.pointSize > 0f)
                unitsToEm = 1d / asset.faceInfo.pointSize;
            Vector2 size = RoundColorSourcePosition(new Vector2((float)(sprite.glyph.metrics.width * unitsToEm),
                (float)(sprite.glyph.metrics.height * unitsToEm)));
            if (size.x <= 0f || size.y <= 0f || !TextStudioColorSource.WithinTmpSpriteRoundoff(topRight, size)) return;

            positions[1] = new Vector2(0f, size.y);
            positions[2] = size;
            positions[3] = new Vector2(size.x, 0f);
        }

        static Vector2 RoundColorSourcePosition(Vector2 local) =>
            new Vector2(Mathf.Round(local.x * ColorCoordinatesPerEm) / ColorCoordinatesPerEm,
                Mathf.Round(local.y * ColorCoordinatesPerEm) / ColorCoordinatesPerEm);
    }
}
