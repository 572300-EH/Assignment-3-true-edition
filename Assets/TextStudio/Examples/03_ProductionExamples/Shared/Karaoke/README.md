# Karaoke

Open `../../../02_Effects/Karaoke Styles.unity` from the **Text Studio Examples** window and enter Play Mode. All examples follow the same song. Pause and seek with the shared transport to compare timing sources and see how different styles handle the same words.

| Timing example | What to look for | How to try it on your own text |
| --- | --- | --- |
| **Line Sweep** | One start and end for each line drive a sweep across the whole line. | Open the `Line Sweep` track or import `Line Times.lrc`. This is the simplest starting point for timed lyrics or captions. |
| **Word Highlights** | Each word has its own cue. The highlight appears on the active word and rests during gaps. | Open `Word Highlights` to inspect the word cues. Paste `Paste These Lyrics.txt` and use tap timing to create your own set of cues. |
| **Syllables and Ball** | Several cues can fall inside a single word, as they do in “Every beat keeps color moving around.” The ball follows those same cues. | Open `Syllables and Ball` or import `Syllable Times.lrc` to see the inline timestamps. The **Karaoke Player** on this specimen includes the optional marker. |

The editable tracks and source files are in `Assets/Tracks`. Select a named specimen under **Examples > Timing Examples**, then choose **Edit Lyrics** on its **Karaoke Player**. Assign a different song or reuse the track on another **Text Studio Text** object. For extruded text, open **Karaoke in 3D** in the Text Studio 3D examples. It uses the same syllable track and a world-space ball.

In Edit Mode, use **Edit Lyrics** to import or paste lyrics, scrub the visual preview, and audition the recording from the playhead. Enter Play Mode to preview audio and text together or tap timing. Choose **Record Lines** for a line-level sweep or **Record Words** for individual cues, then mark onsets as you listen. Apply the take and return to Edit Mode to save and assign a new track. The sample cameras provide the AudioListener for synchronized preview.

## Highlight styles

The three style specimens show Paint On, Current Word and Bounce Along side by side. Their original cue sheet and all six style presets remain available for studying Composed Effects.

`Assets/TextStudioKaraokeCueSheet.asset` stores the audio clip plus editable line and word timing. Cue validation requires one word cue per displayed whitespace-delimited word. The player resolves active and completed words separately, and cue gaps never invent an active highlight. Played Color switches between keeping the completed-word color and restoring the authored lyric color so only the current word remains highlighted. The active recipe eases away over the selected preset's Release Duration; it fades back to either the completed color or the authored color, depending on Played Color.

The `Assets/Styles` folder contains six copyable presets and their inspectable Composed Effects:

1. **Current Word** - mint/white tint with a subtle range pulse.
2. **Classic Progressive** - teal completed words with restrained active emphasis.
3. **Paint-On Sweep** - a soft left-to-right Color Sweep with a progress-driven shimmer band.
4. **Beat Pop** - gold/magenta lift with an approximately 1.18× word pop.
5. **Neon Wave** - cyan/magenta gradient, shimmer, wave, and tiny pulse.
6. **Bounce Along** - per-glyph bounce with coral/gold emphasis.

Every preset records its default coverage, description, recipe, release duration, active/completed Composed Effects, and reduced-motion alternatives. Selecting a preset restores that inspectable default; Played Color can then switch completion behavior independently. Layers use blending-friendly Additive, Multiply, and Lerp modes. Inspect the preset asset for its active effect, release duration and completion behavior. Bounce Along uses the longest tail so its per-glyph motion visibly settles after a word completes.

The persisted lyric view submits those recipes as external layers over the compiled word range. Existing text color, motion, reveal, scale, and placement continue to blend underneath. The sample has no Timeline dependency; Timeline support remains an optional guarded adapter. The included lyric and audio are original sample material and may be replaced with project-owned content.
