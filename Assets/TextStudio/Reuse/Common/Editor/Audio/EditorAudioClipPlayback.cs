using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ImpossibleRobert.Common
{
    /// <summary>Owns one preview source and its clip-relative sample clock.</summary>
    internal sealed class EditorAudioClipPlayback : IEditorAudioPlayback
    {
        Scene _previewScene;
        AudioSource _source;
        long _positionFrames;
        bool _observedPlayback;

        public EditorAudioMetadata Metadata { get; }
        public bool IsPlaying => _source != null && _source.isPlaying;

        public long PositionFrames
        {
            get
            {
                if (IsPlaying)
                {
                    _observedPlayback = true;
                    _positionFrames = _source.timeSamples;
                }
                else if (_observedPlayback && !EditorApplication.isPaused)
                {
                    _observedPlayback = false;
                    _positionFrames = Metadata.Frames;
                }

                return _positionFrames;
            }
        }

        internal EditorAudioClipPlayback(AudioClip clip)
        {
            Metadata = new EditorAudioMetadata(clip.channels, clip.frequency, clip.samples);
            if (!Application.isPlaying)
                _previewScene = EditorSceneManager.NewPreviewScene();
            GameObject host = null;
            try
            {
                host = EditorUtility.CreateGameObjectWithHideFlags("Audio Clip Preview",
                    HideFlags.HideAndDontSave, typeof(AudioSource));
                Scene targetScene = _previewScene.IsValid() ? _previewScene : SceneManager.GetActiveScene();
                if (host.scene != targetScene)
                    SceneManager.MoveGameObjectToScene(host, targetScene);
                _source = host.GetComponent<AudioSource>();
                _source.clip = clip;
                _source.playOnAwake = false;
                _source.spatialBlend = 0f;
                _source.bypassListenerEffects = true;
                _source.ignoreListenerPause = true;

                AssemblyReloadEvents.beforeAssemblyReload += Dispose;
                EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
                EditorApplication.quitting += Dispose;
            }
            catch
            {
                if (host != null)
                    Object.DestroyImmediate(host);
                Dispose();
                throw;
            }
        }

        public void Seek(long frame)
        {
            if (_source == null)
                return;

            _positionFrames = Math.Max(0, Math.Min(frame, Metadata.Frames));
            if (_positionFrames == Metadata.Frames)
            {
                _observedPlayback = false;
                _source.Pause();
                return;
            }

            _source.timeSamples = (int)_positionFrames;
            _observedPlayback = _source.isPlaying;
        }

        public void Pause()
        {
            if (_source == null)
                return;

            _positionFrames = PositionFrames;
            _observedPlayback = false;
            _source.Pause();
        }

        public void Resume()
        {
            if (_source == null || _source.isPlaying)
                return;

            if (_positionFrames >= Metadata.Frames)
                _positionFrames = 0;

            _source.timeSamples = (int)_positionFrames;
            _source.Play();
            _observedPlayback = _source.isPlaying;
        }

        public void Stop()
        {
            if (_source != null)
                _source.Stop();
            _positionFrames = 0;
            _observedPlayback = false;
        }

        void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode)
                Dispose();
        }

        public void Dispose()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.quitting -= Dispose;

            Stop();
            if (_previewScene.IsValid())
                EditorSceneManager.ClosePreviewScene(_previewScene);
            else if (_source != null)
                Object.DestroyImmediate(_source.gameObject);
            _source = null;
            _previewScene = default;
        }
    }
}
