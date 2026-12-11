using System;
using ImpossibleRobert.Common;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TextStudio.Editor
{
    internal sealed class TextStudioKaraokePreviewAudio : IDisposable
    {
        IEditorAudioPlayback _playback;
        AudioClip _clip;
        AudioListener _listener;
        float _position;
        long _seekFrame;
        bool _clockAdvanced;
        string _error;

        public bool CanPlay => Application.isPlaying && !EditorApplication.isPaused;
        public bool IsPlaying => _playback != null && _playback.IsPlaying;
        public bool CanRecord
        {
            get
            {
                if (!CanPlay || !IsPlaying || _listener == null || !_listener.isActiveAndEnabled ||
                    _clip == null || _clip.loadState != AudioDataLoadState.Loaded)
                    return false;

                _clockAdvanced |= _playback.PositionFrames > _seekFrame;
                return _clockAdvanced;
            }
        }

        public float Position => _playback == null
            ? _position
            : (float)(_playback.PositionFrames / (double)_playback.Metadata.Frequency);
        public string UnavailableReason
        {
            get
            {
                if (_error != null)
                    return _error;
                if (!Application.isPlaying)
                    return "Enter Play Mode to play the track in sync and record timings.";
                if (EditorApplication.isPaused)
                    return "Resume Play Mode to hear the track.";
                if (_playback != null && (_listener == null || !_listener.isActiveAndEnabled))
                    return "Enable an Audio Listener in the playing scene and start the track again.";
                if (_clip != null && _clip.loadState == AudioDataLoadState.Failed)
                    return "Unity could not load this audio clip. Check its import settings.";
                return null;
            }
        }

        public bool TryAudition(AudioClip clip, float seconds)
        {
            _error = null;
            if (clip == null || clip.samples <= 0 || clip.frequency <= 0)
            {
                _error = "Assign a valid audio clip to audition.";
                return false;
            }

            int frame = (int)Math.Min(clip.samples - 1,
                Math.Round(SanitizeTime(seconds) * (double)clip.frequency));
            if (CommonEditorAudioPreview.TryPlayIfIdle(clip, frame))
                return true;

            if (CommonEditorAudioSettings.IsDisabled)
                _error = CommonEditorAudioSettings.DisabledMessage;
            else if (CommonEditorAudioPreview.IsPreviewPlaying)
                _error = "Another Unity audio preview is playing. Stop it in the window that started it, then audition again.";
            else
                _error = "Unity's clip audition is unavailable. Enter Play Mode to hear the track.";
            return false;
        }

        public bool Play(AudioClip clip, float seconds)
        {
            Stop();
            if (!CanPlay)
                return false;

            try
            {
                _listener = FindListener();
                if (_listener == null)
                {
                    _error = CommonEditorAudioSettings.IsDisabled ? CommonEditorAudioSettings.DisabledMessage :
                        "Enable an Audio Listener in the playing scene to preview and record karaoke.";
                    return false;
                }

                _playback = EditorAudioService.OpenClipPreview(clip);
                _clip = clip;
                Seek(seconds);
                if (_seekFrame >= _playback.Metadata.Frames)
                    Seek(0f);
                _playback.Resume();
                return true;
            }
            catch (EditorAudioUnavailableException exception)
            {
                _error = exception.Message;
                _playback?.Dispose();
                _playback = null;
                _clip = null;
                _listener = null;
                return false;
            }
        }

        static AudioListener FindListener()
        {
            foreach (AudioListener listener in Resources.FindObjectsOfTypeAll<AudioListener>())
            {
                if (listener.isActiveAndEnabled && listener.gameObject.scene.isLoaded &&
                    !EditorSceneManager.IsPreviewScene(listener.gameObject.scene))
                    return listener;
            }

            return null;
        }

        public void Seek(float seconds)
        {
            _position = SanitizeTime(seconds);
            if (_playback == null)
                return;

            EditorAudioMetadata metadata = _playback.Metadata;
            double frames = Math.Min(metadata.Frames, _position * (double)metadata.Frequency);
            _seekFrame = (long)Math.Round(frames);
            _clockAdvanced = false;
            _playback.Seek(_seekFrame);
        }

        static float SanitizeTime(float seconds)
        {
            return float.IsNaN(seconds) || float.IsInfinity(seconds) ? 0f : Mathf.Max(0f, seconds);
        }

        public void Pause()
        {
            _playback?.Pause();
        }

        public void Stop()
        {
            _playback?.Dispose();
            _playback = null;
            _clip = null;
            _listener = null;
            _position = 0f;
            _seekFrame = 0;
            _clockAdvanced = false;
            _error = null;
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
