using UnityEditor;
using UnityEngine;

namespace TextStudio.Editor
{
    [FilePath("ProjectSettings/TextStudioGameCreatorIntegrations.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class TextStudioGameCreatorPreferences : ScriptableSingleton<TextStudioGameCreatorPreferences>
    {
        [SerializeField] internal bool disableCore2;
        [SerializeField] internal bool disableDialogue2;
        [SerializeField] internal bool disableDialogue3;
        internal void Persist() => Save(true);
    }
}
