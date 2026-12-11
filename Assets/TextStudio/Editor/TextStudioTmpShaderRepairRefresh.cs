using ImpossibleRobert.Common.Editor.Packages;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace TextStudio.Editor
{
    /// <summary>
    /// Rebuilds TextMesh Pro and Text Studio text after Common rebinds the missing TMP shader of a material it renders with,
    /// so text built while the shader was missing gets that shader's padding.
    /// </summary>
    [InitializeOnLoad]
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class TextStudioTmpShaderRepairRefresh
    {
        static TextStudioTmpShaderRepairRefresh()
        {
            TmpShaderReferenceRepair.MaterialRepaired -= Refresh;
            TmpShaderReferenceRepair.MaterialRepaired += Refresh;
        }

        static void Refresh(Material material)
        {
            TMPro_EventManager.ON_MATERIAL_PROPERTY_CHANGED(true, material);
        }
    }
}
