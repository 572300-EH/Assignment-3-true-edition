using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TextStudio
{
    /// <summary>Places a marker above a timed lyric range and hops to the next range.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Text Studio/Karaoke/Karaoke Marker")]
    public sealed class TextStudioKaraokeMarker : MonoBehaviour
    {
        [SerializeField, Tooltip("Child transform with a unit-diameter marker visual centered on its pivot.")]
        Transform _visual;

        [SerializeField, Min(0.01f), Tooltip("Marker diameter relative to the rendered letter height.")]
        float _size = 0.27f;

        [SerializeField, Min(0f), Tooltip("Space below the marker relative to the rendered letter height.")]
        float _clearance = 0.12f;

        [SerializeField, Min(0f), Tooltip("Maximum hop height relative to the rendered letter height.")]
        float _hopHeight = 0.65f;

        [SerializeField, Tooltip("Tint for a UI Graphic or MeshRenderer on the marker visual.")]
        Color _color = new Color(1f, 0.76f, 0.30f, 1f);

        MaterialPropertyBlock _properties;
        Color _displayedColor;

        public float Size { get => _size; set => _size = Mathf.Max(0.01f, value); }
        public float Clearance { get => _clearance; set => _clearance = Mathf.Max(0f, value); }
        public float HopHeight { get => _hopHeight; set => _hopHeight = Mathf.Max(0f, value); }

        public Color Color
        {
            get => _color;
            set
            {
                _color = value;
                ApplyColor();
            }
        }

        internal void SetVisual(Transform visual)
        {
            _visual = visual;
            ApplyColor();
            Hide();
        }

        internal void CopyAppearanceFrom(TextStudioKaraokeMarker source)
        {
            if (source == null) return;
            _size = source._size;
            _clearance = source._clearance;
            _hopHeight = source._hopHeight;
            Color = source._color;
        }

        void OnEnable() => ApplyColor();
        void OnDisable() => Hide();

        /// <summary>Displays the marker at the current range or along the hop to the next range.</summary>
        /// <param name="target">The text host whose layout is already current.</param>
        /// <param name="current">The active lyric range in logical text units.</param>
        /// <param name="next">The destination range, or the active range when resting.</param>
        /// <param name="travel">Normalized progress through the hop.</param>
        public void Present(TextStudioText target, in TextStudioTextRange current, in TextStudioTextRange next, float travel)
        {
            if (!isActiveAndEnabled || !HasChildVisual() || target == null || !target.isActiveAndEnabled ||
                !TryGetAnchor(target, in current, out Anchor origin))
            {
                Hide();
                return;
            }

            float progress = float.IsNaN(travel) ? 0f : Mathf.Clamp01(travel);
            Anchor destination = origin;
            bool hopping = progress > 0f && !current.Equals(next) &&
                           TryGetAnchor(target, in next, out destination);
            if (!hopping)
            {
                progress = 0f;
                destination = origin;
            }

            float height = Mathf.Lerp(origin.Height, destination.Height, progress);
            float diameter = height * Mathf.Max(0.01f, _size);
            float hop = 4f * progress * (1f - progress) * Mathf.Max(0f, _hopHeight);
            Vector3 position = Vector3.Lerp(origin.Top, destination.Top, progress);
            position.y += diameter * 0.5f + height * (Mathf.Max(0f, _clearance) + hop);

            Transform textTransform = target.transform;
            _visual.position = textTransform.TransformPoint(position);
            _visual.localScale = RelativeScale(textTransform, _visual.parent) * diameter;
            if (_color != _displayedColor)
                ApplyColor();
            if (!_visual.gameObject.activeSelf)
                _visual.gameObject.SetActive(true);
        }

        /// <summary>Hides the marker visual until a valid range is presented.</summary>
        public void Hide()
        {
            if (HasChildVisual() && _visual.gameObject.activeSelf)
                _visual.gameObject.SetActive(false);
        }

        bool HasChildVisual() => _visual != null && _visual != transform && _visual.IsChildOf(transform);

        static Vector3 RelativeScale(Transform target, Transform visualParent)
        {
            Vector3 targetScale = target.lossyScale;
            Vector3 parentScale = visualParent.lossyScale;
            return new Vector3(
                AxisScale(targetScale.x, parentScale.x),
                AxisScale(targetScale.y, parentScale.y),
                AxisScale(targetScale.z, parentScale.z));
        }

        static float AxisScale(float target, float parent) =>
            Mathf.Abs(parent) > 0.00001f ? Mathf.Abs(target / parent) : 0f;

        void ApplyColor()
        {
            if (!HasChildVisual()) return;
            _displayedColor = _color;

            if (_visual.TryGetComponent(out Graphic graphic))
            {
                graphic.color = _color;
                return;
            }

            if (_visual.TryGetComponent(out Renderer renderer) && renderer.sharedMaterial != null)
            {
                Material material = renderer.sharedMaterial;
                _properties ??= new MaterialPropertyBlock();
                renderer.GetPropertyBlock(_properties);
                if (material.HasProperty("_Color")) _properties.SetColor("_Color", _color);
                if (material.HasProperty("_BaseColor")) _properties.SetColor("_BaseColor", _color);
                renderer.SetPropertyBlock(_properties);
            }
        }

        static bool TryGetAnchor(TextStudioText target, in TextStudioTextRange range, out Anchor anchor)
        {
            anchor = default;
            TextStudioPlanView plan = target.Plan;
            if (!plan.IsCreated || !range.IsValid) return false;

            range.Resolve(plan.VisibleGlyphCount, out int start, out int end);
            if (start == end) return false;

            // A replacing renderer owns geometry even while a new line is waiting for its mesh.
            IReadOnlyList<ITextStudioRenderer> renderers = target.Renderers;
            for (int i = 0; i < renderers.Count; i++)
            {
                ITextStudioRenderer renderer = renderers[i];
                if (!(renderer is ITextStudioPrimaryOutputOwner owner) ||
                    renderer is UnityEngine.Object unityObject && unityObject == null ||
                    renderer is Behaviour behaviour && !behaviour.isActiveAndEnabled ||
                    owner.PrimaryOutputOwnership == TextStudioPrimaryOutputOwnership.None)
                    continue;

                return renderer.IsAvailable &&
                       renderer is ITextStudioReactionNamedAnchorProvider provider &&
                       TryGetSpatialAnchor(target.transform, provider, in plan, start, end, out anchor);
            }

            return TryGetTmpAnchor(target, in plan, start, end, out anchor);
        }

        static bool TryGetTmpAnchor(TextStudioText target, in TextStudioPlanView plan, int start, int end, out Anchor anchor)
        {
            anchor = default;
            TMP_Text text = target.TMPText;
            TMP_TextInfo info = text == null ? null : text.textInfo;
            bool literal = plan.CompiledPlan.IsLiteralMarkup;
            if (info?.characterInfo == null || info.meshInfo == null ||
                !string.Equals(text.text, literal ? plan.CanonicalText : plan.DisplayText, StringComparison.Ordinal))
                return false;

            int line = -1;
            Bounds bounds = default;
            Matrix4x4 toTarget = target.transform.worldToLocalMatrix * text.transform.localToWorldMatrix;
            int characterCount = Mathf.Min(info.characterCount, info.characterInfo.Length);
            for (int i = 0; i < characterCount; i++)
            {
                ref readonly TMP_CharacterInfo character = ref info.characterInfo[i];
                int unit = plan.GetUnitIndexForDisplayChar(plan.DisplayIndexForTMPCharacter(character.index));
                if (!character.isVisible || unit < start || unit >= end ||
                    line >= 0 && character.lineNumber != line ||
                    character.materialReferenceIndex < 0 || character.materialReferenceIndex >= info.meshInfo.Length)
                    continue;

                Vector3[] vertices = info.meshInfo[character.materialReferenceIndex].vertices;
                int index = character.vertexIndex;
                if (vertices == null || index < 0 || index > vertices.Length - 4)
                    continue;

                Bounds quad = new Bounds(toTarget.MultiplyPoint3x4(vertices[index]), Vector3.zero);
                for (int corner = 1; corner < 4; corner++)
                    quad.Encapsulate(toTarget.MultiplyPoint3x4(vertices[index + corner]));
                if (quad.size.sqrMagnitude <= 0.00000001f) continue;

                // A wrapped cue uses its first visible line as its landing surface.
                if (line < 0)
                {
                    line = character.lineNumber;
                    bounds = quad;
                }
                else
                    bounds.Encapsulate(quad);
            }

            if (line < 0 || bounds.size.y <= 0.00001f) return false;
            anchor = new Anchor(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z), bounds.size.y);
            return true;
        }

        static bool TryGetSpatialAnchor(Transform target, ITextStudioReactionNamedAnchorProvider provider,
            in TextStudioPlanView plan, int start, int end, out Anchor anchor)
        {
            anchor = default;
            int line = -1;
            int count = 0;
            float height = 0f;
            Bounds tops = default;
            TextStudioReadOnlyBuffer<int> lines = plan.GlyphToLineIndex;

            for (int unit = start; unit < end; unit++)
            {
                int unitLine = unit < lines.Count ? lines[unit] : 0;
                if (line >= 0 && unitLine != line ||
                    !provider.TryGetReactionAnchor(unit, "Top", out TextStudioReactionAnchor top) ||
                    !provider.TryGetReactionAnchor(unit, "Bottom", out TextStudioReactionAnchor bottom) ||
                    top.Space != TextStudioReactionAnchorSpace.World || bottom.Space != TextStudioReactionAnchorSpace.World)
                    continue;

                Vector3 localTop = target.InverseTransformPoint(top.Position);
                Vector3 localBottom = target.InverseTransformPoint(bottom.Position);
                height = Mathf.Max(height, Vector3.Distance(localTop, localBottom));

                if (count == 0)
                {
                    line = unitLine;
                    tops = new Bounds(localTop, Vector3.zero);
                }
                else
                    tops.Encapsulate(localTop);
                count++;
            }

            if (count == 0 || height <= 0.00001f) return false;
            anchor = new Anchor(new Vector3(tops.center.x, tops.max.y, tops.center.z), height);
            return true;
        }

        readonly struct Anchor
        {
            public readonly Vector3 Top;
            public readonly float Height;

            public Anchor(Vector3 top, float height)
            {
                Top = top;
                Height = height;
            }
        }
    }
}
