using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TextStudio.Editor
{
    internal sealed class TextStudioReactionPreviewParticles :
        ITextStudioReactionUIParticleOutput, ITextStudioReactionUISpriteParticleOutput
    {
        internal const int MaximumResponses = 32;
        const int MaximumParticles = 32;

        internal sealed class Frame
        {
            internal readonly TextStudioReactionUIParticle[] Particles =
                new TextStudioReactionUIParticle[MaximumParticles];
            internal bool Active;
            internal uint Version;
            internal int Count;
            internal Vector3 Anchor;
            internal Texture2D Texture;
        }

        readonly Frame[] _frames = new Frame[MaximumResponses];

        internal bool CanAcquire(int count)
        {
            if (count < 1 || count > MaximumParticles) return false;
            for (int i = 0; i < _frames.Length; i++)
                if (_frames[i] == null || !_frames[i].Active) return true;
            return false;
        }

        internal bool TryAcquire(in TextStudioReactionAnchor anchor, int count,
            out TextStudioReactionUIParticleLease lease)
        {
            lease = default;
            if (anchor.Space != TextStudioReactionAnchorSpace.World || !CanAcquire(count)) return false;
            for (int i = 0; i < _frames.Length; i++)
            {
                Frame frame = _frames[i] ??= new Frame();
                if (frame.Active) continue;
                Array.Clear(frame.Particles, 0, count);
                frame.Active = true;
                frame.Count = count;
                frame.Anchor = anchor.Position;
                frame.Version = frame.Version == uint.MaxValue ? 1u : frame.Version + 1;
                lease = new TextStudioReactionUIParticleLease(this, i, frame.Version);
                return true;
            }
            return false;
        }

        internal Frame GetActive(int slot)
        {
            Frame frame = _frames[slot];
            return frame != null && frame.Active && frame.Texture != null ? frame : null;
        }

        Frame GetCurrent(int slot, uint version)
        {
            Frame frame = _frames[slot];
            return frame != null && frame.Active && frame.Version == version ? frame : null;
        }

        public bool TryConfigureSprites(int slot, uint version, Texture2D texture)
        {
            Frame frame = GetCurrent(slot, version);
            if (frame == null || texture == null) return false;
            frame.Texture = texture;
            return true;
        }

        public bool TrySet(int slot, uint version, int index, in TextStudioReactionUIParticle particle)
        {
            Frame frame = GetCurrent(slot, version);
            if (frame == null || (uint)index >= (uint)frame.Count) return false;
            frame.Particles[index] = particle;
            return true;
        }

        public bool Commit(int slot, uint version) => GetCurrent(slot, version) != null;

        public void Release(int slot, uint version)
        {
            Frame frame = GetCurrent(slot, version);
            if (frame == null) return;
            frame.Active = false;
            frame.Texture = null;
        }
    }

    internal sealed class TextStudioReactionPreviewParticleMesh : IDisposable
    {
        // Preview text is framed in world units. Sprite sizes and velocities retain
        // their UI-local proportions at the specimen's fixed 40-unit reference size.
        internal const float PreviewUnitsPerUIUnit = .01f;

        readonly GameObject _object;
        readonly Mesh _mesh;
        readonly Material _material;
        readonly List<Vector3> _vertices = new List<Vector3>(128);
        readonly List<Color32> _colors = new List<Color32>(128);
        readonly List<Vector2> _uv = new List<Vector2>(128);
        readonly List<int> _indices = new List<int>(192);

        internal TextStudioReactionPreviewParticleMesh(Scene scene)
        {
            Shader shader = Shader.Find("UI/Default");
            if (shader == null) throw new InvalidOperationException("The standard UI sprite shader is unavailable.");
            try
            {
                _object = UnityEditor.EditorUtility.CreateGameObjectWithHideFlags(
                    "Text Studio Reaction Preview Particles", HideFlags.HideAndDontSave,
                    typeof(MeshFilter), typeof(MeshRenderer));
                SceneManager.MoveGameObjectToScene(_object, scene);
                _mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                _mesh.MarkDynamic();
                _object.GetComponent<MeshFilter>().sharedMesh = _mesh;
                _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                MeshRenderer renderer = _object.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.sortingOrder = 2;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Apply(TextStudioReactionPreviewParticles.Frame frame)
        {
            _object.SetActive(frame != null);
            if (frame == null) return;
            _object.transform.position = frame.Anchor + new Vector3(0f, 0f, -.1f);
            _material.mainTexture = frame.Texture;
            _vertices.Clear();
            _colors.Clear();
            _uv.Clear();
            _indices.Clear();
            for (int i = 0; i < frame.Count; i++)
            {
                ref readonly TextStudioReactionUIParticle particle = ref frame.Particles[i];
                if (particle.Size <= 0f || particle.Color.a == 0) continue;
                particle.GetSpriteAxes(false, out Vector2 right, out Vector2 up);
                int start = _vertices.Count;
                Rect uv = particle.UV;
                Add(particle.Offset - right - up, particle.Color, uv.xMin, uv.yMin);
                Add(particle.Offset - right + up, particle.Color, uv.xMin, uv.yMax);
                Add(particle.Offset + right + up, particle.Color, uv.xMax, uv.yMax);
                Add(particle.Offset + right - up, particle.Color, uv.xMax, uv.yMin);
                _indices.Add(start); _indices.Add(start + 1); _indices.Add(start + 2);
                _indices.Add(start); _indices.Add(start + 2); _indices.Add(start + 3);
            }
            _mesh.Clear(false);
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.SetUVs(0, _uv);
            _mesh.subMeshCount = 1;
            _mesh.SetTriangles(_indices, 0);
        }

        void Add(Vector2 vertex, Color32 color, float u, float v)
        {
            _vertices.Add(vertex * PreviewUnitsPerUIUnit);
            _colors.Add(color);
            _uv.Add(new Vector2(u, v));
        }

        public void Dispose()
        {
            if (_object != null) Object.DestroyImmediate(_object);
            if (_mesh != null) Object.DestroyImmediate(_mesh);
            if (_material != null) Object.DestroyImmediate(_material);
        }
    }
}
