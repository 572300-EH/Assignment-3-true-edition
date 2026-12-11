using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    [CustomEditor(typeof(TextStudioKaraokePlayer))]
    internal sealed class TextStudioKaraokePlayerEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            TextStudioKaraokePlayer player = (TextStudioKaraokePlayer)target;
            VisualElement root = TextStudioInspectorElements.CreateRoot("ts-karaoke-player");
            PropertyField audio = TextStudioInspectorElements.CreatePropertyField(serializedObject, "_audioSource", "Audio Source");
            audio.tooltip = "The AudioSource whose clip position controls the lyrics.";
            root.Add(audio);
            root.Add(TextStudioInspectorElements.CreateAssetReferenceRow(serializedObject, "_track", "Lyrics",
                "ts-karaoke-track", "create-karaoke-track", "Create a lyrics track for this Karaoke Player.",
                () => TextStudioKaraokeEditorWindow.Open(player)));

            PropertyField style = TextStudioInspectorElements.CreatePropertyField(serializedObject, "_style", "Style");
            style.tooltip = "Choose how the current cue and already sung text are highlighted.";
            root.Add(style);
            Button edit = TextStudioInspectorElements.CreateButton("Edit Lyrics",
                "Edit lyric text and timing and preview this text object.",
                () => TextStudioKaraokeEditorWindow.Open(player), primary: true);
            root.Add(edit);

            Button addAudio = TextStudioInspectorElements.CreateButton("Add Audio Source",
                "Use an AudioSource on this object or add one with Play On Awake disabled.", () => AssignAudio(player));
            root.Add(addAudio);
            Button useClip = TextStudioInspectorElements.CreateButton("Use Track Clip",
                "Assign the lyrics track's clip to the selected AudioSource.", () => AssignClip(player));
            root.Add(useClip);
            Label status = TextStudioInspectorElements.CreateMutedText(string.Empty, "ts-karaoke-setup-status");
            root.Add(status);

            PropertyField marker = TextStudioInspectorElements.CreatePropertyField(serializedObject, "_marker", "Bouncing Ball");
            marker.tooltip = "Optional marker that follows the active lyric cue.";
            Button addMarker = TextStudioInspectorElements.CreateButton("Create Bouncing Ball",
                "Create and assign a ball for this text object's renderer.", () => AssignMarker(player));
            Foldout markerSection = new Foldout { name = "ts-karaoke-marker", text = "Bouncing Ball", value = false };
            markerSection.Add(marker);
            markerSection.Add(addMarker);
            root.Add(markerSection);

            void Refresh()
            {
                addAudio.style.display = player.AudioSource == null ? DisplayStyle.Flex : DisplayStyle.None;
                useClip.style.display = HasDifferentClip(player) ? DisplayStyle.Flex : DisplayStyle.None;
                addMarker.SetEnabled(player.Marker == null && player.Target != null);
                status.text = GetStatus(player);
                status.style.display = string.IsNullOrEmpty(status.text) ? DisplayStyle.None : DisplayStyle.Flex;
            }

            root.TrackSerializedObjectValue(serializedObject, _ => Refresh());
            Refresh();
            return root;
        }

        static string GetStatus(TextStudioKaraokePlayer player)
        {
            if (!player.SupportsHighlight)
                return "This text needs a renderer with per-glyph color. In Text Studio 3D, use live or prepared live output with a color-capable material.";
            if (player.AudioSource == null)
                return "Assign an audio source for playback, or open Edit Lyrics to prepare a track.";
            TextStudioKaraokeTrack track = player.Track;
            if (track == null)
                return "Open Edit Lyrics to import timing or paste lyrics.";
            if (HasDifferentClip(player))
                return "Assign the lyrics track's audio clip to this AudioSource before playing the scene.";
            return track.TryValidate(out string error) ? string.Empty : error;
        }

        static bool HasDifferentClip(TextStudioKaraokePlayer player) =>
            player.AudioSource != null && player.Track != null && player.Track.AudioClip != null &&
            player.AudioSource.clip != player.Track.AudioClip;

        static void AssignClip(TextStudioKaraokePlayer player)
        {
            if (!HasDifferentClip(player))
                return;
            Undo.RecordObject(player.AudioSource, "Assign Karaoke Track Clip");
            player.AudioSource.clip = player.Track.AudioClip;
            PrefabUtility.RecordPrefabInstancePropertyModifications(player.AudioSource);
        }

        static void AssignAudio(TextStudioKaraokePlayer player)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Assign Karaoke Audio Source");
            AudioSource audio = player.GetComponent<AudioSource>();
            if (audio == null)
            {
                audio = Undo.AddComponent<AudioSource>(player.gameObject);
                Undo.RecordObject(audio, "Configure Karaoke Audio Source");
                audio.playOnAwake = false;
                audio.clip = player.Track != null ? player.Track.AudioClip : null;
            }
            SerializedObject owner = new SerializedObject(player);
            owner.FindProperty("_audioSource").objectReferenceValue = audio;
            owner.ApplyModifiedProperties();
            Undo.CollapseUndoOperations(group);
        }

        static void AssignMarker(TextStudioKaraokePlayer player)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create Karaoke Ball");
            try
            {
                TextStudioKaraokeMarker marker = TextStudioKaraokeMarkerSetup.Create(player.Target);
                if (marker == null)
                    return;
                SerializedObject owner = new SerializedObject(player);
                owner.FindProperty("_marker").objectReferenceValue = marker;
                owner.ApplyModifiedProperties();
            }
            catch (InvalidOperationException exception)
            {
                EditorUtility.DisplayDialog("Could Not Create Bouncing Ball", exception.Message, "OK");
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }
    }

    [CustomEditor(typeof(TextStudioKaraokeTrack))]
    internal sealed class TextStudioKaraokeTrackEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            TextStudioKaraokeTrack track = (TextStudioKaraokeTrack)target;
            VisualElement root = TextStudioInspectorElements.CreateRoot("ts-karaoke-track-asset");
            Label summary = TextStudioInspectorElements.CreateMutedText(string.Empty, "ts-karaoke-track-summary");
            root.Add(summary);
            root.Add(TextStudioInspectorElements.CreateButton("Edit Lyrics",
                "Open the lyrics and timing editor for this track.",
                () => TextStudioKaraokeEditorWindow.Open(track), primary: true));

            void Refresh()
            {
                summary.text = track.AudioClip != null
                    ? $"{track.AudioClip.name} · {track.Lines.Count} lyric lines"
                    : $"{track.Lines.Count} lyric lines · No audio clip";
            }

            root.TrackSerializedObjectValue(serializedObject, _ => Refresh());
            Refresh();
            return root;
        }
    }
}
