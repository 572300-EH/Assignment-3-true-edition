using UnityEngine;

namespace TextStudio
{
    internal sealed partial class TextStudioTMPBridge
    {
        internal string CageOutputDiagnostic => _frameApplier.CageOutputDiagnostic;
        internal void ConfigureCage(TextStudioCageField field, Rect bounds, float strength, TextStudioCageGlyphMode mode) =>
            _frameApplier.ConfigureCage(field, bounds, strength, mode);
    }
}
