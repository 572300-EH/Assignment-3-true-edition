using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ImpossibleRobert.Common;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    internal sealed partial class TextStudioKaraokeEditorWindow : EditorWindow
    {
        [SerializeField] TextStudioKaraokeTrack _track;
        [SerializeField] TextStudioKaraokePlayer _player;
        [SerializeField] string _playerId;
        [SerializeField] AudioClip _clip;
        [SerializeField] List<TextStudioKaraokeLine> _lines = new List<TextStudioKaraokeLine>();
        [SerializeField] float _offset;
        [SerializeField] float _position;
        [SerializeField] int _selection = -1;
        [SerializeField] TextStudioKaraokeHighlightStyle _style;
        [SerializeField] bool _changed;

        TextStudioKaraokeTrack _draftTrack;
        TextStudioKaraokePreviewAudio _audio;
        TextStudioKaraokePreview _preview;
        bool _previewDirty;
        bool _canPreviewLyrics;
        bool _wasPlaying;
        bool _changingPlayMode;
        double _nextRefresh;
        string _error;
        string _validation;

        Label _targetLabel;
        HelpBox _status;
        Label _previewNote;
        Label _transportHint;
        Image _previewImage;
        ObjectField _clipField;
        FloatField _offsetField;
        EnumField _styleField;
        Button _play;
        Button _stopEditorAudio;
        Button _restart;
        Slider _seek;
        Label _time;
        Button _save;
        Button _revert;
        ListView _list;
        VisualElement _authoring;
        VisualElement _details;
        VisualElement _transport;
        VisualElement _recordPane;

        public static void Open(TextStudioKaraokePlayer player) => Open(player.Track, player);

        public static void Open(TextStudioKaraokeTrack track) => Open(track, null);

        static void Open(TextStudioKaraokeTrack track, TextStudioKaraokePlayer player)
        {
            TextStudioKaraokeEditorWindow window = GetWindow<TextStudioKaraokeEditorWindow>();
            if ((window._track != track || window._player != player) && window.ConfirmSwitch())
                window.BindTarget(track, player);
            else if (window._track == track && window._player == player)
                window.InvalidatePreview();
        }

        bool ConfirmSwitch()
        {
            if (_take != null)
            {
                EditorUtility.DisplayDialog("Recording in Progress", "Apply or cancel the current take before opening another track.", "OK");
                return false;
            }
            if (!_changed)
                return true;
            int result = EditorUtility.DisplayDialogComplex("Unsaved Lyrics", saveChangesMessage,
                "Save Track", "Cancel", "Discard");
            return result == 2 || result == 0 && SaveTrack();
        }

        void BindTarget(TextStudioKaraokeTrack track, TextStudioKaraokePlayer player)
        {
            ReleasePreview();
            _track = track;
            _player = player;
            _playerId = player != null ? GlobalObjectId.GetGlobalObjectIdSlow(player).ToString() : null;
            _style = player != null ? player.Style : TextStudioKaraokeHighlightStyle.CurrentWord;
            _selection = -1;
            _position = 0f;
            ResetDraft();
        }

        void OnEnable()
        {
            titleContent = new GUIContent("Edit Lyrics");
            minSize = new Vector2(440f, 420f);
            saveChangesMessage = "Save your changes to the lyrics track?";
            hasUnsavedChanges = _changed;
            RestoreTarget();
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.hierarchyChanged += OnHierarchyChanged;
            AssemblyReloadEvents.beforeAssemblyReload += ReleasePreview;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        void RestoreTarget()
        {
            if (_player == null && !string.IsNullOrEmpty(_playerId) && GlobalObjectId.TryParse(_playerId, out GlobalObjectId id))
                _player = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as TextStudioKaraokePlayer;
        }

        void OnDisable()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.hierarchyChanged -= OnHierarchyChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= ReleasePreview;
            Undo.undoRedoPerformed -= OnUndoRedo;
            ReleasePreview();
        }

        public override void SaveChanges()
        {
            if (SaveTrack())
                base.SaveChanges();
        }

        public override void DiscardChanges()
        {
            ResetDraft();
            base.DiscardChanges();
        }

        public void CreateGUI()
        {
            rootVisualElement.Clear();
            VisualElement root = TextStudioInspectorElements.CreateRoot("ts-karaoke-editor");
            root.style.flexGrow = 1f;
            CommonUITK.ApplyWindowLayout(root);
            rootVisualElement.Add(root);
            root.RegisterCallback<KeyDownEvent>(OnRecordKey, TrickleDown.TrickleDown);
            ScrollView scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexGrow = 1f;
            root.Add(scroll);

            _targetLabel = TextStudioInspectorElements.CreateMutedText(string.Empty, "karaoke-target");
            scroll.Add(_targetLabel);
            _clipField = new ObjectField("Audio Clip")
            {
                objectType = typeof(AudioClip),
                allowSceneObjects = false,
                tooltip = "Bind these lyrics to an audio clip. Leave this empty to preview with the player's AudioSource and reuse the track with other clips."
            };
            _clipField.RegisterValueChangedCallback(evt => ChangeClip(evt.newValue as AudioClip));
            _styleField = new EnumField("Preview Style", _style)
            {
                tooltip = "Audition a highlight style here. Set the scene player's style in its inspector."
            };
            _styleField.RegisterValueChangedCallback(evt =>
            {
                _style = (TextStudioKaraokeHighlightStyle)evt.newValue;
                _previewDirty = true;
            });
            _offsetField = MakeSecondsField("Offset", "Shift all lyrics in seconds. Positive values delay the lyrics.",
                _offset, value =>
                {
                    BeginDraftEdit("Change Karaoke Offset");
                    _offset = value;
                    RefreshDraft(false);
                });
            scroll.Add(TextStudioInspectorElements.CreateSection("Audio", "karaoke-audio", _clipField, _styleField, _offsetField));
            scroll.Add(BuildPreview());
            scroll.Add(BuildLyrics());
            _recordPane = BuildRecordPane();
            scroll.Add(_recordPane);

            _status = new HelpBox(string.Empty, HelpBoxMessageType.Warning);
            _status.name = "karaoke-status";
            scroll.Add(_status);
            _save = TextStudioInspectorElements.CreateButton("Save Track", "Write the current lyrics and timings to the track.",
                () => SaveTrack(), primary: true);
            scroll.Add(_save);
            _revert = TextStudioInspectorElements.CreateButton("Revert Draft", "Restore the saved lyrics and timing.",
                () =>
                {
                    if (EditorUtility.DisplayDialog("Revert Lyrics Draft", "Discard the unsaved edits to this track?", "Revert", "Cancel"))
                        ResetDraft();
                });
            scroll.Add(_revert);
            SynchronizeWindow();
        }

        VisualElement BuildPreview()
        {
            _previewImage = new Image { name = "karaoke-preview-image", scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            _previewImage.style.height = 156f;
            _previewImage.style.width = Length.Percent(100f);
            _previewNote = TextStudioInspectorElements.CreateMutedText(string.Empty, "karaoke-preview-note");
            _transport = MakeRow();
            _play = TextStudioInspectorElements.CreateButton("Play", "Play or pause the preview audio clip.", TogglePlay);
            _transport.Add(_play);
            _restart = TextStudioInspectorElements.CreateButton("Start", "Return the preview playhead to the beginning.", () => Seek(0f));
            _transport.Add(_restart);
            _seek = new Slider(0f, 1f) { name = "karaoke-playhead", tooltip = "Seek to a clip position." };
            _seek.style.flexGrow = 1f;
            _seek.RegisterValueChangedCallback(evt => Seek(evt.newValue));
            _transport.Add(_seek);
            _time = TextStudioInspectorElements.CreateMutedText(string.Empty, "karaoke-time");
            _transport.Add(_time);
            _transportHint = TextStudioInspectorElements.CreateMutedText(
                "Audition starts at the playhead. Enter Play Mode for synchronized playback and tap timing.", "karaoke-audition-hint");
            _stopEditorAudio = TextStudioInspectorElements.CreateButton("Stop Editor Audio",
                "Stop audio previews in the Unity Editor, including previews started in other windows.", StopEditorAudio);
            _transport.Add(_stopEditorAudio);
            return TextStudioInspectorElements.CreateSection("Preview", "karaoke-preview",
                _previewImage, _previewNote, _transport, _transportHint);
        }

        VisualElement BuildLyrics()
        {
            VisualElement actions = MakeRow();
            actions.Add(TextStudioInspectorElements.CreateButton("Import LRC", "Load an LRC or Enhanced LRC file into the draft.", ImportLyrics));
            Foldout paste = new Foldout { text = "Paste Lyrics", value = false };
            TextField lyrics = new TextField { multiline = true, tooltip = "One lyric line per line of text." };
            lyrics.style.minHeight = 58f;
            paste.Add(lyrics);
            paste.Add(TextStudioInspectorElements.CreateButton("Use Lyrics", "Replace the draft with the pasted, untimed lyric lines.", () =>
            {
                if (!PasteLyrics(lyrics.value))
                    return;
                lyrics.value = string.Empty;
                paste.value = false;
            }));

            _list = new ListView
            {
                name = "karaoke-lyric-lines",
                itemsSource = _lines,
                fixedItemHeight = 22f,
                selectionType = SelectionType.Single,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly,
                makeItem = MakeLineLabel,
                bindItem = (element, index) => BindLineLabel((Label)element, _lines[index])
            };
            _list.style.height = 138f;
            _list.selectionChanged += _ => SelectLine(_list.selectedIndex);
            _details = new VisualElement { name = "karaoke-line-details" };
            _authoring = TextStudioInspectorElements.CreateSection("Lyrics", "karaoke-lyrics", actions, paste, _list, _details);
            return _authoring;
        }

        static VisualElement MakeLineLabel()
        {
            Label label = new Label();
            label.style.textOverflow = TextOverflow.Ellipsis;
            label.style.overflow = Overflow.Hidden;
            label.style.unityTextAlign = TextAnchor.MiddleLeft;
            label.style.flexGrow = 1f;
            return label;
        }

        static void BindLineLabel(Label label, TextStudioKaraokeLine line)
        {
            label.text = line.EndTime > line.StartTime ? $"{FormatTime(line.StartTime)}  {line.Text}" : $"Untimed  {line.Text}";
            label.tooltip = line.Text;
        }

        void SelectLine(int index)
        {
            if (_take != null)
                return;
            _selection = index;
            BuildLineDetails();
            RefreshRecordButtons();
        }

        void SynchronizeWindow()
        {
            if (_list == null)
                return;
            _targetLabel.text = _player != null
                ? $"Preview target  {_player.gameObject.name}"
                : !string.IsNullOrEmpty(_playerId)
                    ? "Preview target unavailable. Reopen the editor from the text object to reconnect."
                    : _track != null ? $"{_track.name} · Default text preview" : "New lyrics track";
            _clipField.SetValueWithoutNotify(_clip);
            _offsetField.SetValueWithoutNotify(_offset);
            _styleField.SetValueWithoutNotify(_style);
            _list.itemsSource = _lines;
            if (_selection >= _lines.Count)
                _selection = _lines.Count - 1;
            _list.SetSelectionWithoutNotify(_selection >= 0 ? new[] { _selection } : Array.Empty<int>());
            RefreshDraft(true);
            BuildLineDetails();
        }

        void BeginDraftEdit(string operation)
        {
            Undo.RecordObject(this, operation);
            _changed = true;
            hasUnsavedChanges = true;
            _error = null;
        }

        void ChangeClip(AudioClip clip)
        {
            BeginDraftEdit("Change Karaoke Audio Clip");
            _audio?.Stop();
            _clip = clip;
            _position = 0f;
            RefreshDraft(false);
        }

        void RefreshDraft(bool refreshList)
        {
            if (_draftTrack == null)
            {
                _draftTrack = CreateInstance<TextStudioKaraokeTrack>();
                _draftTrack.hideFlags = HideFlags.HideAndDontSave;
            }
            _draftTrack.Configure(_clip, _lines, _offset);
            _validation = _draftTrack.TryValidate(out string error) ? null : error;
            _canPreviewLyrics = _validation == null;
            if (!_canPreviewLyrics && _lines.Count > 0)
            {
                List<TextStudioKaraokeLine> timedLines = _lines.FindAll(line => line != null && (line.StartTime != 0f || line.EndTime != 0f));
                if (timedLines.Count > 0 && timedLines.Count < _lines.Count)
                {
                    _draftTrack.Configure(_clip, timedLines, _offset);
                    _canPreviewLyrics = _draftTrack.TryValidate(out _);
                }
            }
            if (_list == null)
                return;
            if (refreshList)
                _list.RefreshItems();
            _list.style.display = _lines.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            RefreshStatus();
            RefreshTransport();
            RefreshRecordButtons();
            _previewDirty = true;
        }

        void RefreshStatus()
        {
            if (_status == null)
                return;
            string status = _error ?? (_lines.Count > 0 ? _validation : null);
            if (status == null && _changed && NeedsEditModeAssignment())
                status = "Exit Play Mode to save and assign the new track. This draft stays open.";
            _status.text = status ?? string.Empty;
            _status.style.display = string.IsNullOrEmpty(status) ? DisplayStyle.None : DisplayStyle.Flex;
            _save.SetEnabled(_changed && _validation == null && _take == null && !NeedsEditModeAssignment());
            _revert.style.display = _changed && _take == null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        bool NeedsEditModeAssignment() => EditorApplication.isPlaying && _track == null &&
            (_player != null ? _player.Track == null : !string.IsNullOrEmpty(_playerId));

        void ShowError(string error)
        {
            _error = error;
            RefreshStatus();
        }

        void ResetDraft()
        {
            _take = null;
            _audio?.Stop();
            _wasPlaying = false;
            _lines.Clear();
            if (_track != null)
                _lines.AddRange(_track.Lines);
            _clip = _track != null ? _track.AudioClip : PlayerClip;
            _offset = _track != null ? _track.OffsetSeconds : 0f;
            _changed = false;
            _error = null;
            hasUnsavedChanges = false;
            SynchronizeWindow();
        }

        bool SaveTrack()
        {
            if (_take != null || NeedsEditModeAssignment())
                return false;
            RefreshDraft(false);
            if (_validation != null)
                return false;

            bool create = _track == null;
            string path = create ? EditorUtility.SaveFilePanelInProject("Save Lyrics Track", "Karaoke Track", "asset",
                "Save the reusable lyrics and cue times as a Text Studio asset.") : null;
            if (create && string.IsNullOrEmpty(path))
                return false;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Save Karaoke Track");
            if (create)
            {
                _track = CreateInstance<TextStudioKaraokeTrack>();
                _track.Configure(_clip, _lines, _offset);
                AssetDatabase.CreateAsset(_track, path);
                Undo.RegisterCreatedObjectUndo(_track, "Create Karaoke Track");
                if (_player != null && _player.Track == null)
                {
                    SerializedObject owner = new SerializedObject(_player);
                    owner.FindProperty("_track").objectReferenceValue = _track;
                    owner.ApplyModifiedProperties();
                }
            }
            else
            {
                Undo.RecordObject(_track, "Save Karaoke Cues");
                _track.Configure(_clip, _lines, _offset);
                EditorUtility.SetDirty(_track);
            }
            AssetDatabase.SaveAssetIfDirty(_track);
            Undo.CollapseUndoOperations(group);
            _changed = false;
            hasUnsavedChanges = false;
            SynchronizeWindow();
            return true;
        }

        void ImportLyrics()
        {
            string path = EditorUtility.OpenFilePanelWithFilters("Import Karaoke Lyrics", Application.dataPath,
                new[] { "Karaoke Lyrics", "lrc,alrc" });
            if (string.IsNullOrEmpty(path))
                return;
            try
            {
                AudioClip clip = PreviewClip;
                float trackDuration = clip != null ? clip.length - _offset : 0f;
                if (clip != null && trackDuration <= 0f)
                {
                    ShowError("The track offset leaves no time for lyrics in this audio clip.");
                    return;
                }
                if (!TextStudioKaraokeLrcImporter.TryParse(File.ReadAllText(path), trackDuration,
                    out List<TextStudioKaraokeLine> lines, out string error))
                {
                    ShowError(error);
                    return;
                }
                ReplaceLyrics(lines, "Import Karaoke Lyrics");
            }
            catch (IOException exception)
            {
                ShowError(exception.Message);
            }
            catch (UnauthorizedAccessException exception)
            {
                ShowError(exception.Message);
            }
        }

        bool PasteLyrics(string lyrics)
        {
            List<TextStudioKaraokeLine> lines = new List<TextStudioKaraokeLine>();
            using (StringReader reader = new StringReader(lyrics ?? string.Empty))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                    if (!string.IsNullOrWhiteSpace(line))
                        lines.Add(new TextStudioKaraokeLine(line.Trim(), 0f, 0f));
            }
            if (lines.Count == 0)
            {
                ShowError("Paste at least one lyric line.");
                return false;
            }
            return ReplaceLyrics(lines, "Paste Karaoke Lyrics");
        }

        bool ReplaceLyrics(List<TextStudioKaraokeLine> lines, string operation)
        {
            if (_lines.Count > 0 && !EditorUtility.DisplayDialog("Replace Lyrics in Draft",
                "Replace all lyric lines and their timings in the draft? The saved track changes only when you save it.",
                "Replace Lyrics", "Cancel"))
                return false;
            BeginDraftEdit(operation);
            _lines = lines;
            _selection = 0;
            SynchronizeWindow();
            return true;
        }

        AudioClip PlayerClip => _player != null && _player.AudioSource != null ? _player.AudioSource.clip : null;
        AudioClip PreviewClip => _clip != null ? _clip : PlayerClip;

        float Duration
        {
            get
            {
                AudioClip clip = PreviewClip;
                if (clip != null)
                    return clip.length;
                float end = _lines.Count == 0 ? 0f : _lines[_lines.Count - 1].EndTime + _offset;
                return IsFinite(end) ? Mathf.Max(0f, end) : 0f;
            }
        }

        void Seek(float seconds)
        {
            _position = IsFinite(seconds) ? Mathf.Clamp(seconds, 0f, Duration) : 0f;
            _audio?.Seek(_position);
            _previewDirty = true;
            RefreshTransport();
        }

        void TogglePlay()
        {
            if (!EditorApplication.isPlaying)
            {
                AudioClip clip = PreviewClip;
                if (clip != null)
                {
                    _audio ??= new TextStudioKaraokePreviewAudio();
                    bool auditioning = _audio.TryAudition(clip, _position);
                    ShowError(auditioning ? null : _audio.UnavailableReason);
                }
                return;
            }
            if (_audio != null && _audio.IsPlaying)
            {
                _audio.Pause();
                _position = Mathf.Clamp(_audio.Position, 0f, Duration);
                _previewDirty = true;
                RefreshTransport();
            }
            else if (PreviewClip != null)
                StartAudio();
        }

        void StopEditorAudio()
        {
            if (EditorApplication.isPlaying)
                return;
            CommonEditorAudioPreview.StopAll();
            ShowError(null);
        }

        bool StartAudio()
        {
            if (!EditorApplication.isPlaying)
                return false;
            _audio ??= new TextStudioKaraokePreviewAudio();
            _wasPlaying = _audio.Play(PreviewClip, _position);
            if (!_wasPlaying)
                ShowError(_audio.UnavailableReason ?? "The preview audio could not start.");
            else
                ShowError(null);
            RefreshTransport();
            return _wasPlaying;
        }

        void RefreshTransport()
        {
            _seek.highValue = Mathf.Max(0.001f, Duration);
            _seek.SetValueWithoutNotify(_position);
            _time.text = FormatTime(_position);
            bool editMode = !EditorApplication.isPlaying;
            bool playing = _audio != null && _audio.IsPlaying;
            bool canAudition = editMode && CommonEditorAudioPreview.IsAvailable;
            _play.text = editMode ? "Audition" : playing ? "Pause" : "Play";
            _play.tooltip = editMode ? "Audition the audio from the current playhead without moving the lyric preview."
                : "Play or pause the synchronized karaoke preview.";
            _play.SetEnabled(PreviewClip != null && (editMode ? canAudition : _audio == null || _audio.CanPlay) && _take == null);
            _transportHint.text = canAudition
                ? "Audition starts at the playhead. Enter Play Mode for synchronized playback and tap timing."
                : "Enter Play Mode for audio playback and tap timing.";
            _transportHint.style.display = editMode ? DisplayStyle.Flex : DisplayStyle.None;
            _stopEditorAudio.style.display = canAudition ? DisplayStyle.Flex : DisplayStyle.None;
            _seek.SetEnabled(Duration > 0f && _take == null);
            _restart.SetEnabled(Duration > 0f && _take == null);
        }

        void Tick()
        {
            if (_changingPlayMode || _previewImage == null || EditorApplication.timeSinceStartup < _nextRefresh)
                return;
            _nextRefresh = EditorApplication.timeSinceStartup + 1d / 30d;
            bool playing = _audio != null && _audio.IsPlaying;
            if (playing || _wasPlaying)
            {
                float position = Mathf.Clamp(_audio.Position, 0f, Duration);
                _previewDirty |= !Mathf.Approximately(position, _position);
                _position = position;
                if (!playing && _take != null && _take.LatestAudioPosition >= 0f)
                    _take.LatestAudioPosition = position;
            }
            if (playing || _wasPlaying || _take != null)
            {
                RefreshTransport();
                RefreshRecordButtons();
            }
            _wasPlaying = playing;
            if (_previewDirty)
                RenderPreview();
        }

        void RenderPreview()
        {
            _previewDirty = false;
            string message = _lines.Count == 0 ? "Import or paste lyrics to get started." :
                !_canPreviewLyrics ? "Time a lyric line to preview highlighting." : null;
            if (message == null)
            {
                try
                {
                    _preview ??= new TextStudioKaraokePreview(_player);
                    _preview.Render(_draftTrack, _style, _position);
                    _previewImage.image = _preview.Texture;
                    _previewImage.MarkDirtyRepaint();
                }
                catch (InvalidOperationException exception)
                {
                    message = exception.Message;
                    _preview?.Dispose();
                    _preview = null;
                }
            }
            _previewImage.style.display = message == null ? DisplayStyle.Flex : DisplayStyle.None;
            _previewNote.text = message ?? (_validation != null ? "Previewing the timed lines in this draft." : string.Empty);
            _previewNote.style.display = string.IsNullOrEmpty(_previewNote.text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        void OnHierarchyChanged()
        {
            if (_player == null && !string.IsNullOrEmpty(_playerId) && _preview != null)
            {
                InvalidatePreview();
                SynchronizeWindow();
            }
        }

        void OnUndoRedo()
        {
            InvalidatePreview();
            if (_take != null)
                CancelTake();
            if (!_changed)
                ResetDraft();
            else
            {
                hasUnsavedChanges = true;
                SynchronizeWindow();
            }
        }

        void OnPlayModeChanged(PlayModeStateChange state)
        {
            _changingPlayMode = state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode;
            if (_changingPlayMode)
            {
                if (_take != null)
                    CancelTake();
                ReleasePreview();
                return;
            }
            RestoreTarget();
            SynchronizeWindow();
        }

        void InvalidatePreview()
        {
            if (_previewImage != null)
                _previewImage.image = null;
            _preview?.Dispose();
            _preview = null;
            _previewDirty = true;
        }

        void ReleasePreview()
        {
            InvalidatePreview();
            _audio?.Dispose();
            _audio = null;
            _wasPlaying = false;
            if (_draftTrack != null)
                DestroyImmediate(_draftTrack);
            _draftTrack = null;
        }

        static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        static string FormatTime(float seconds)
        {
            if (!IsFinite(seconds) || seconds < 0f || seconds >= TimeSpan.MaxValue.TotalSeconds - 1d)
                return "Invalid time";
            TimeSpan time = TimeSpan.FromSeconds(seconds);
            return time.ToString(time.TotalHours < 1d ? @"m\:ss\.fff" : @"h\:mm\:ss\.fff", CultureInfo.InvariantCulture);
        }

        static VisualElement MakeRow()
        {
            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.flexWrap = Wrap.Wrap;
            return row;
        }

        static FloatField MakeSecondsField(string label, string tooltip, float value, Action<float> change)
        {
            FloatField field = new FloatField(label) { tooltip = tooltip, isDelayed = true, value = value };
            field.RegisterValueChangedCallback(evt => change(evt.newValue));
            return field;
        }
    }
}
