using UnityEngine;

namespace TextStudio
{
    public sealed partial class TextStudioText
    {
        [SerializeField, Tooltip("Use a shared glyph-local light for this text's TextMesh Pro 2D appearance.")]
        TextStudio2DLightingProfile _typographyLighting;
        [SerializeField, Tooltip("When no profile is assigned here, use the nearest 2D Lighting Scope or the scene default.")]
        bool _inheritTypographyLighting;

        bool _listensForTypographyLighting;

        /// <summary>Optional direct glyph-local light. It takes precedence over inherited lighting.</summary>
        public TextStudio2DLightingProfile TypographyLighting
        {
            get => _typographyLighting;
            set
            {
                if (ReferenceEquals(_typographyLighting, value)) return;
                _typographyLighting = value;
                SyncTypographyLighting();
            }
        }

        /// <summary>Whether to use nearby and scene lighting scopes when no profile is assigned directly.</summary>
        public bool InheritTypographyLighting
        {
            get => _inheritTypographyLighting;
            set
            {
                if (_inheritTypographyLighting == value) return;
                _inheritTypographyLighting = value;
                SyncTypographyLighting();
            }
        }

        internal TextStudio2DLightingProfile ResolveTypographyLighting()
        {
            if (_typographyLighting != null) return _typographyLighting;
            return _inheritTypographyLighting ? TextStudio2DLightingScope.Resolve(transform) : null;
        }

        internal void SyncTypographyLighting()
        {
            bool usesTMP = _textBackendLifecycleActive && _activeTextBackend == null && _tmpBridge?.TMPText != null;
            SetTypographyLightingListening(usesTMP && _inheritTypographyLighting && _typographyLighting == null);
            if (usesTMP) _tmpBridge.SetTypographyLighting(ResolveTypographyLighting());
        }

        internal void RefreshInheritedTypographyLighting()
        {
            if (_listensForTypographyLighting) _tmpBridge.SetTypographyLighting(ResolveTypographyLighting());
        }

        void SetTypographyLightingListening(bool listening)
        {
            if (_listensForTypographyLighting == listening) return;
            _listensForTypographyLighting = listening;
            TextStudio2DLightingScope.SetListening(this, listening);
        }
    }
}
