using UnityEngine;

namespace TextStudio
{
    internal readonly struct TextStudioCageQuad
    {
        readonly Vector3 _first, _second, _third, _fourth;

        internal TextStudioCageQuad(Vector3 first, Vector3 second, Vector3 third, Vector3 fourth)
        {
            _first = first;
            _second = second;
            _third = third;
            _fourth = fourth;
        }

        internal Vector3 GetCorner(int index)
        {
            switch (index)
            {
                case 0: return _first;
                case 1: return _second;
                case 2: return _third;
                default: return _fourth;
            }
        }

        internal bool TryDeform(TextStudioCageField field, Rect bounds, float strength, TextStudioCageGlyphMode mode,
            out TextStudioCageQuad result, out string diagnostic)
        {
            result = this;
            diagnostic = string.Empty;
            if (_first.Equals(_second) && _first.Equals(_third) && _first.Equals(_fourth)) return true;

            if (mode == TextStudioCageGlyphMode.Rigid)
            {
                Vector3 center = (_first + _second + _third + _fourth) * .25f;
                if (!field.TryRigidPose(center, bounds, strength, out Vector3 moved, out Quaternion rotation))
                {
                    diagnostic = "Whole Text Cage needs a finite, nonzero tangent to turn rigid glyphs.";
                    return false;
                }
                result = new TextStudioCageQuad(moved + rotation * (_first - center), moved + rotation * (_second - center),
                    moved + rotation * (_third - center), moved + rotation * (_fourth - center));
                return true;
            }

            if (!field.TryDeform(_first, bounds, strength, out Vector3 first) ||
                !field.TryDeform(_second, bounds, strength, out Vector3 second) ||
                !field.TryDeform(_third, bounds, strength, out Vector3 third) ||
                !field.TryDeform(_fourth, bounds, strength, out Vector3 fourth))
            {
                diagnostic = "Whole Text Cage needs finite, nonzero source text bounds.";
                return false;
            }

            if (FlipsTriangle(_second, _third, first, second, third) || FlipsTriangle(_third, _fourth, first, third, fourth))
            {
                diagnostic = "The cage folds a glyph quad. Move its control points or lower its strength.";
                return false;
            }
            result = new TextStudioCageQuad(first, second, third, fourth);
            return true;
        }

        bool FlipsTriangle(Vector3 originalSecond, Vector3 originalThird, Vector3 first, Vector3 second, Vector3 third)
        {
            Vector3 original = Vector3.Cross(originalSecond - _first, originalThird - _first);
            Vector3 deformed = Vector3.Cross(second - first, third - first);
            return original.sqrMagnitude > 1e-16f && Vector3.Dot(original, deformed) <= 0f;
        }
    }
}
