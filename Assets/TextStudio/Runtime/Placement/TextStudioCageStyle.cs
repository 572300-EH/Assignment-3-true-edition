using System;
using UnityEngine;

namespace TextStudio
{
    /// <summary>Selects a normalized whole-text cage or an independently editable 4 by 4 control grid.</summary>
    public enum TextStudioCagePreset
    {
        Identity = 0,
        Arch = 1,
        Bulge = 2,
        Shear = 3,
        Custom = 4
    }

    /// <summary>Reusable normalized bicubic deformation field. Coordinates are relative to stable source-text bounds.</summary>
    [CreateAssetMenu(fileName = "Whole Text Cage", menuName = "Text Studio/Placement/Whole Text Cage", order = 107)]
    public sealed class TextStudioCageStyle : ScriptableObject
    {
        [SerializeField] TextStudioCagePreset _preset;
        [SerializeField, Range(-.5f, .5f), Tooltip("Preset displacement as a fraction of the text's source bounds.")]
        float _amount = .2f;
        [SerializeField] Vector2[] _points = IdentityPoints();
        [NonSerialized] TextStudioCageField _field;

        /// <summary>Raised when the authored field changes, independently of text layout or animation time.</summary>
        public event Action Changed;
        public TextStudioCagePreset Preset => _preset;
        public float Amount => _amount;

        /// <summary>Selects a preset without changing the stored custom grid.</summary>
        public void SetPreset(TextStudioCagePreset preset, float amount = .2f)
        {
            if (!Enum.IsDefined(typeof(TextStudioCagePreset), preset) || !float.IsFinite(amount))
                throw new ArgumentOutOfRangeException(nameof(preset));
            _preset = preset;
            _amount = Mathf.Clamp(amount, -.5f, .5f);
            Invalidate();
        }

        /// <summary>Reads a control point from the current rendered field, indexed by column and row from the lower left.</summary>
        public Vector2 GetControlPoint(int column, int row)
        {
            ValidateIndex(column, row);
            EnsurePoints();
            return _preset == TextStudioCagePreset.Custom ? _points[row * 4 + column] : PresetPoint(_preset, _amount, column, row);
        }

        /// <summary>Converts the selected preset to an independent custom grid without changing its shape.</summary>
        public void MakeCustom()
        {
            if (_preset == TextStudioCagePreset.Custom) return;
            EnsurePoints();
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                    _points[row * 4 + column] = PresetPoint(_preset, _amount, column, row);
            _preset = TextStudioCagePreset.Custom;
            Invalidate();
        }

        /// <summary>Edits one finite custom point, converting the current preset first when necessary.</summary>
        public void SetControlPoint(int column, int row, Vector2 value)
        {
            ValidateIndex(column, row);
            if (!float.IsFinite(value.x) || !float.IsFinite(value.y)) throw new ArgumentOutOfRangeException(nameof(value));
            MakeCustom();
            _points[row * 4 + column] = value;
            Invalidate();
        }

        internal bool TryGetField(out TextStudioCageField field, out string error)
        {
            EnsurePoints();
            if (_field != null) { field = _field; error = string.Empty; return true; }
            Vector2[] points = new Vector2[16];
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                {
                    Vector2 point = GetControlPoint(column, row);
                    if (!float.IsFinite(point.x) || !float.IsFinite(point.y))
                    {
                        field = null;
                        error = "The cage contains a non-finite control point. Reset the cage or correct its coordinates.";
                        return false;
                    }
                    points[row * 4 + column] = point;
                }
            _field = new TextStudioCageField(points);
            field = _field;
            error = string.Empty;
            return true;
        }

        void OnEnable() => EnsurePoints();
        void OnValidate() { EnsurePoints(); Invalidate(); }
        void Invalidate() { _field = null; Changed?.Invoke(); }
        void EnsurePoints() { if (_points == null || _points.Length != 16) _points = IdentityPoints(); }
        static void ValidateIndex(int column, int row)
        {
            if ((uint)column >= 4 || (uint)row >= 4) throw new ArgumentOutOfRangeException(nameof(column));
        }
        static Vector2[] IdentityPoints()
        {
            Vector2[] points = new Vector2[16];
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++) points[row * 4 + column] = new Vector2(column / 3f, row / 3f);
            return points;
        }
        static Vector2 PresetPoint(TextStudioCagePreset preset, float amount, int column, int row)
        {
            Vector2 point = new Vector2(column / 3f, row / 3f);
            if (preset == TextStudioCagePreset.Arch && (column == 1 || column == 2)) point.y += amount * (4f / 3f);
            else if (preset == TextStudioCagePreset.Bulge && (row == 1 || row == 2)) point.x += (point.x - .5f) * amount * (4f / 3f);
            else if (preset == TextStudioCagePreset.Shear) point.x += (point.y - .5f) * amount;
            return point;
        }
    }

    /// <summary>Immutable compiled bicubic field, with no per-vertex allocations or dependency on a renderer.</summary>
    internal sealed class TextStudioCageField
    {
        readonly Vector2[] _points;
        internal bool IsIdentity { get; }

        internal TextStudioCageField(Vector2[] points)
        {
            _points = (Vector2[])points.Clone();
            IsIdentity = true;
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                    if ((_points[row * 4 + column] - new Vector2(column / 3f, row / 3f)).sqrMagnitude > 1e-12f) IsIdentity = false;
        }

        internal Vector2 Evaluate(Vector2 normalized)
        {
            Vector4 x = Basis(normalized.x);
            Vector4 y = Basis(normalized.y);
            Vector2 value = Vector2.zero;
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++) value += _points[row * 4 + column] * (x[column] * y[row]);
            return value;
        }

        internal bool TryDeform(Vector3 point, Rect bounds, float strength, out Vector3 result)
        {
            result = point;
            if (strength <= 0f || IsIdentity) return true;
            if (bounds.width <= 1e-6f || bounds.height <= 1e-6f || !float.IsFinite(bounds.width) || !float.IsFinite(bounds.height)) return false;
            Vector2 normalized = new Vector2((point.x - bounds.xMin) / bounds.width, (point.y - bounds.yMin) / bounds.height);
            Vector2 deformed = Evaluate(normalized);
            result.x += (deformed.x - normalized.x) * bounds.width * strength;
            result.y += (deformed.y - normalized.y) * bounds.height * strength;
            return float.IsFinite(result.x) && float.IsFinite(result.y) && float.IsFinite(result.z);
        }

        internal bool TryRigidPose(Vector3 point, Rect bounds, float strength, out Vector3 center, out Quaternion rotation)
        {
            center = point;
            rotation = Quaternion.identity;
            if (bounds.width <= 1e-6f || bounds.height <= 1e-6f || !float.IsFinite(bounds.width) || !float.IsFinite(bounds.height)) return false;
            Vector2 normalized = new Vector2((point.x - bounds.xMin) / bounds.width, (point.y - bounds.yMin) / bounds.height);
            Vector4 x = Basis(normalized.x);
            Vector4 y = Basis(normalized.y);
            float t = normalized.x;
            float u = 1f - t;
            Vector4 dx = new Vector4(-3f * u * u, 3f * u * (1f - 3f * t), 3f * t * (2f - 3f * t), 3f * t * t);
            Vector2 mapped = Vector2.zero;
            Vector2 tangent = Vector2.zero;
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                {
                    Vector2 control = _points[row * 4 + column];
                    mapped += control * (x[column] * y[row]);
                    tangent += control * (dx[column] * y[row]);
                }
            Vector2 direction = Vector2.LerpUnclamped(Vector2.right, new Vector2(tangent.x, tangent.y * bounds.height / bounds.width), strength);
            if (!float.IsFinite(direction.x) || !float.IsFinite(direction.y) || direction.sqrMagnitude <= 1e-10f) return false;
            center.x += (mapped.x - normalized.x) * bounds.width * strength;
            center.y += (mapped.y - normalized.y) * bounds.height * strength;
            rotation = Quaternion.AngleAxis(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, Vector3.forward);
            return float.IsFinite(center.x) && float.IsFinite(center.y) && float.IsFinite(center.z);
        }

        static Vector4 Basis(float t)
        {
            float u = 1f - t;
            return new Vector4(u * u * u, 3f * t * u * u, 3f * t * t * u, t * t * t);
        }
    }
}
