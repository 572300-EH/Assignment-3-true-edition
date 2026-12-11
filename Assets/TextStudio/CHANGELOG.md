# Changelog

## [1.6.0] - 2026-12-10

- Runtime Preparation bakes automatic Writing paths for known font glyphs, including characters supplied by localization. The renderer restores prepared paths without a temporary array for each stroke. Visible runtime glyphs can still generate their paths on demand. Spacing keeps its timing without generating a path.
- Canvas Writing submits stroke geometry as a vertex stream, avoiding an extra per-vertex reconstruction in Text Studio.
- Registering or removing an external text source refreshes the source list directly. Text Studio rebuilds renderer topology only when external text ownership begins or ends.
- Added Balanced Headings for short wrapped text on Canvas and world TextMeshPro, with native balancing on UniText Folio 3.50 and newer. The setting preserves the original text box and source indices.
- Glyph Silhouette backplates can follow the visible ink of prepared inline sprites as well as the posed letters. Packed sprite faces keep bilinear filtering inside their atlas cell to prevent a neighboring-color fringe.
- UniText Folio 3.50 can supply an independent glyph identity and face color for a combining mark while it follows its base character’s reveal and animation.
- Preserve native Folio range stickers when an Appearance is requested and report when an outgoing glyph copy cannot retain the plate.
- Instant plain-text replacements on visible Folio world labels keep drawing while the replacement Appearance is prepared, including transitions from color emoji.
- Converting a UniText label to or from Text Studio Appearance, including Undo and Redo, releases its previous font subscriptions and reconnects live bindings. For an inherited label, the editor explains how to change the declaring prefab.
- Added project-wide activation controls for the Game Creator integrations. Game Creator 2 Core and Dialogue compile only while their SDKs and required integrations are active.
- Added Game Creator 3 Dialogue integration for Unity 6.5 or newer with Dialogue 3.x and Visual Script 1.x (1.0.5 or newer). Configure native Unity UI and UI Toolkit skins from Integrations or the Project window. The Text Studio Reveal actor effect supports a behavior profile, an Appearance style, inline effects and waits while Dialogue handles Continue and choices. Actors can override the reveal profile and Appearance by expression, and spoken history retains the resolved Appearance. Named speech markers trigger Visual Script instructions, native Typewriter callbacks track the visible reveal, and live variable updates preserve reveal progress and previously reached cues.
- Register the shipped font and sprite materials during staging, including the separate Unity Localization sample, so cross-version shader repair checks only the declared assets. Update the base package, installed add-ons and Unity Localization integration together.
- Declare the Unity Localization sample font save guard's GUID set as editor-session metadata to resolve Unity 6.7 static cleanup warnings.
- Fixed Unity 7 alpha compilation of influence field and cage deformation checks by renaming locals that collided with the C# 14 `field` keyword.
- Restore the Entry scene's Appearance effects by recognizing uGUI 7's installed TextMeshPro shader names in the Appearance and TMP-only routes.
- Derive Hero glyph coverage from the original distance-field center and actual compositor raster scale, restoring glyph silhouettes and mixed text-and-icon effects.
- Resolve the newer UI Toolkit serialized Label text field and persist changes to the UXML `text` attribute when editing Text Studio bindings.
- Reuse read-only number cultures so warmed localized numeric formatting keeps its allocation budget on CoreCLR.
- Hash TextMeshPro layout identity without fetching managed display names, restoring allocation-free warmed Dynamics presentation on CoreCLR.
- Canonicalize translated native TextMeshPro sprite quads against their glyph metrics so repeated icons share prepared Appearance data and existing baked sources remain reusable.
- Match paint texture-array uploads to the project's color space so Gamma projects avoid an unsupported sRGB render target.
- Read both UniText glyph-table layouts and retain compact Canvas glyphs for Folio reactions while preserving native merged effects.
- Keep a fallback font's earlier glyphs off a Canvas TextMeshPro text that no longer uses the font, such as Japanese left under English after a language switch: Text Studio submits only the meshes TextMeshPro draws.

## [1.5.0] - 2026-11-27

- Added Karaoke Player for TextMeshPro and Text Studio 3D. Create a Karaoke Track from the Text Studio asset menu, import plain or Enhanced LRC, audition and scrub in Edit Mode, or tap to time pasted lyrics against audio in Play Mode. Karaoke Styles demonstrates line sweeps, timed words and syllables with a bouncing ball. The active word stays highlighted between frames, recording and timing validation honor clip offsets, clipless tracks can be reused across recordings, and Play restarts a finished synchronized preview. The cue split menu fits its content on Unity 6.3 and later. The API reference covers player configuration, lyric and cue construction, and track validation.
- The Unity Localization integration supports Unity 6.7's built-in Localization Runtime alongside the Localization package's String Tables, including new Unity 6.7 projects. Localize String uses its Resource String when assigned or when the project has built-in localization settings without Localization package settings. Locale Switcher can cycle through the built-in locales in an optional locale-code order, Runtime Preparation covers every locale of a Resource Table entry, and the Integrations window recognizes the built-in runtime.
- LED Studio boards skip frame preparation and backend reads while text is idle, continue updating during animations, reveals and hides, and redraw if the output texture is lost, such as when a mobile app pauses.
- Ports created with `AddTextStudioPort` use a layout-only Canvas TextMeshPro, preventing a second copy of the text when gameplay code restores `Renderer.enabled`. Measuring effects in board pixels preserves the full configured distance in em for waves, shakes and bounces. Crisp LED rendering warns once per raster font used at a fractional scale that produces uneven glyphs.
- Deleting generated Text Studio 3D output or reverting its prefab now finishes before renderer and backend discovery can rebuild it at the next presentation update.
- TextMeshPro layout updates when a GameObject is reactivated after its text changed while inactive. Hidden Text Studio 3D Numeric Value counters display the updated digits in the right positions as soon as they become visible.
- Fixed Unity 7 alpha compilation of the enhanced TextMeshPro inspectors. Driven text uses the legacy right-to-left checkbox where available and TextMeshPro's native Text Direction control in Extra Settings on newer versions.
- Hero compositor flushes, spatial projection and camera pixel uniforms use render pipeline callbacks on Unity 7, resolving compiler warnings about obsolete Built-in Render Pipeline camera callbacks.

## [1.4.0] - 2026-11-16

### Highlights

- Deform native TextMeshPro world and Canvas text with opt-in Whole Text Cages, editable presets, Scene handles and rigid-glyph options. Cages also deform 2D Appearance, including layered depth, bent plates and lines, and word-, line- or object-mapped paints; compatible looks support Spline Travel apart from connected-plate styles. Disabling a cage restores the original mesh, regeneration preserves reveal and animation, and UI Toolkit Labels on Unity 6.2 or newer can reuse the same assets. Unsupported World Batch Groups, exact Lens Magnifier and skip-ink combinations show guidance.
- Animate native TextMeshPro text into and out of spline paths using Reveal and Hide, with a minimum-speed option and feathered visibility. Native TMP Appearance follows the travel, and optional path-arrival timing extends reveal while preserving waits and interruption.
- Player builds contain only the Text Studio content they use, with nothing to configure: styles, materials and fonts ship because texts reference them. Before every player build, Runtime Preparation checks which optional features the build's texts and assets use (2D appearance styles, and in Text Studio 3D GPU effects, Writing, emoji and default-font outlines) and lists them in Text Studio's project settings; the others stay out of the player with their shader variants (about 11.5 MB for 2D appearance alone). Settings > Shown at runtime sets a feature to Always include for texts your scripts create, or to Leave out. The Overview's Build contents card and the build log show what is included and why; a text that asks for a left-out feature keeps its plain rendering or CPU fallback and logs one warning that names the setting.
- Round-join Writing styles use about two-thirds less geometry without changing their finished strokes. First-use automatic pen-path preparation is about four times faster with fewer allocations, reducing handwriting startup hitches on phones and standalone headsets, and player glyph fills now match the Editor.

### Appearance And Authoring

- Tag Help and the Tag Browser show each effect's default animation phase. A tag's `phaseBlend` value can override the duration of its Reveal-to-Active transition.
- Style previews use the correct camera from the first frame and keep paused animation poses after source edits and Undo. Spline reaction previews remain consistent when scrubbing or exporting, including hidden characters and previews whose original source has been removed.
- Placement and 2D Lighting Profile assets follow the core authoring menu order, and Sprite Particles follows the existing reaction assets.
- Create a Unity Splines path for a single unassigned placement provider directly from the Inspector with Undo support, and keep pointer drags captured while Spline Travel status refreshes.
- Preview 2D styles directly in the Inspector, with preview-only directional lighting, a live light sweep and reset to authored lighting. Style Browser cards keep valid thumbnails and isolated state across refreshes, load when visible and refresh edited fonts without losing their clock or lighting. Thumbnails and catalog changes also refresh while Unity runs in the background; closing the window cancels pending work. Static frames stay still and animated previews follow elapsed time.
- Open construction details on visual style gallery cards, including Layered Lettering, Animated Surfaces and Text Magnifier, without losing keyboard focus on the current source.
- Add opt-in HDR reflection maps to 2D materials and convert supported HDR Cubemaps into reusable reflection-map assets from the material Inspector, with transparency and disabled effects preserved.
- Share glyph-local lighting across TextMeshPro bevels, material response and faux-depth sides using a direct lighting profile, the nearest lighting scope or a scene default.
- Add detail normal maps that follow each glyph to Material Response, with texture-import guidance and neutral defaults that preserve overlay opacity. Surface detail retains the correct level of texture detail.
- Reduce 2D gradient banding with optional stable dithering, including shared paint overrides and field/Hero rendering, while preserving transparency.
- Strokes, outer glows and outer shadows placed below faux depth now wrap the complete extruded silhouette, including taper and outset, with expanded bounds to prevent clipping.
- Sprite Particles adds bounded continuous emission, drain and clear controls, simulation spaces, visible glyph bounds including text with a 2D Appearance, and lifetime curves. Canvas and UI Toolkit reactions also support timed emission, optional death bursts, shared sprite sheets, rotation and motion options. Preview, scrub and export supported reactions on a deterministic clock with captured outgoing glyphs, static native TMP spline placement, supported native particle reveals and built-in waits. GIF and MP4 exports also support noninteractive jobs.
- Create Matching Hide for Fade, Size and compatible composed curves, with its own preview and Undo support. Reset treatments and parameters without losing style items, bindings or shared paint sources.
- Add optional text-source controls to native TMP inspectors. Conflicting sources keep text read-only while leaving native styling controls available.
- Applying a Writing Style to text without an animated reveal now selects the same By Letter and Finish Current Unit recipe used by the Gallery, so handwriting draws instead of appearing instantly.

### Playback And Text Sources

- Page navigation now centers on page number, navigation commands, Page Changed and Auto Turn Pages. Update scripts that used the removed Follow Reveal, Refresh, FollowRevealNow, SetTargets or TMP target-reference controls; visual glyph data now includes its page index.
- TMP Page overflow now follows the typewriter: reveal, markers and extension tags stay on the displayed page, completed pages produce a Page wait, and Advance Or Skip completes then turns pages before requesting another line. Skip Reveal completes reveal on every page without changing the current page, cues before an authored page break stay on the preceding page, and automatic layout overflow pages the same way.
- Use Unicode 18 text segmentation, including intact Indic linker sequences through markup and text replacement. Numeric selectors follow the updated text-unit boundaries, and native glyphs in combining clusters restore correctly when reveal, placement or appearance returns to its source state.
- Scripts can read whether a native point tag has been reached without replaying its callbacks, including reversed reveal and skipping.
- With Direct Backend Writes set to Warn, playing text warns once when it ignores a direct write to the underlying text component, showing the ignored text and how to display it correctly.
- Empty Show Text reliably raises Show Complete. Instant reveal keeps per-character callbacks silent even with markers or waits while still dispatching unit reactions, and Yarn Spinner instant lines run every character's action handlers once in order after the line is shown.
- Text replaced while its typewriter still reveals the previous text, for example in the frame the object is switched on with a preset that starts on enable, now reveals the replacement in full. Before, only as many glyphs as the previous text had were ever shown, and the replacement could appear uncovered for one frame.

### Integrations

- Updated the optional Folio adapter and samples for UniText 3.42 and LightSide Core 6, with UniText 3.42.0 now the minimum. Canvas and world text, captured glyphs and retained world Reactions keep their current shape; mathematical layout survives idle time and source reconnection. Canvas effects that Appearance cannot reproduce remain intact, and unsupported retained copies are identified instead of producing incorrect output.
- Create Text Studio ports on LED Studio boards at runtime and reference the integration as a package. Crisp rendering keeps each font pixel fully on or off despite text effects, and text drawn before the first player frame is retried instead of leaving the board blank.
- Folio examples include their own Latin, Arabic and Hebrew fonts, preserving native fallback and typography controls without depending on vendor example assets.
- In Unity 6.3 or newer, right-click a UI Builder Label to Animate with Text Studio or edit its existing binding. The binding Inspector finds new and unnamed Labels by document position, previews while a binding is being added, offers Name Label when matching fails, and reads Source Element names correctly on older Unity versions.
- UI Builder preserves Text Studio tags when selecting or refreshing bound Labels. Binding and Add Binding text edits update the UXML document, track unsaved changes and support Undo, including Raw previews and untagged text; text remains read-only when its document cannot be identified. Raw preview stays selected across Label selection, saving and script reloads until switched back to Live.

### Runtime Preparation And Builds

- Generated Appearance assets use binary serialization, and included PNGs use lossless compression to reduce disk space. The package also contains fewer files, with font data, image quality and existing asset references preserved.
- Bundled dynamic fonts, including Gallery, Kalam Writing and Localization sample fonts, keep newly added glyphs and kerning in memory instead of marking shipped font assets modified; their bundled glyphs remain available in builds.
- Writing and Erasing uses its bundled prepared Kalam data instead of preparing new project data or marking its scene modified. The Karaoke Styles rewind label no longer adds a missing character to the project's fallback font.
- Runtime font preparation saves outlines by default, so 3D text, shape effects and automated builds no longer wait for an embedding choice. Existing project choices are retained; projects whose font licenses forbid embedding can select Use existing data only in Runtime Preparation settings.
- Numeric Value text, such as scores and countdowns, prepares its runtime digits automatically without project-wide Digits preparation. New Temporary Text Emitters start ready to emit with a default preset and shared world-space Numeric Value host under Assets/Text Studio/Temporary Text; the Inspector offers Prepare Digits when a host still needs them.

### Compatibility And Reliability

- Fixed a Windows player startup crash in Unity 2023.2.22f1 HDRP by skipping automatic native shader-variant warmup before Unity 6.3. Unity 6.3 and newer retain active-transport prewarming; styled and animated text keeps its selected shaders and rendering path.
- UI Toolkit sprite particles compile cleanly on Unity 2023.2.
- Improved Unity 6.7 and Unity 7 compatibility, including compiler warnings and build-scene preparation. Bundled TextMeshPro fonts render correctly on Unity 7 and remain protected from unintended saves across Play Mode transitions; missing shader references are repaired in project assets without writing into shared or read-only packages.
- Changing fonts no longer causes repeated missing-material errors from fallback glyphs.
- Scene unloading and destroyed text targets no longer cause errors in Canvas Writing, dialogue sources, effect drivers, page navigation, emitters or reactions. Karaoke, Text Magnifier and Whisperwood examples handle destroyed targets safely too.
- Direct3D 12 renders 2D Field styles correctly after leaving Play Mode, including Canvas text, without missing-buffer draw errors.
- Supplied scripts, shaders, documents and optional integration packages use consistent line endings, preventing mixed-line-ending shader import warnings.
- Player builds compile fewer 2D text shader programs without changing rendering.
- Updated AI-assisted workflows with current example names, Placement and Browse controls, reveal modes, Prepare actions and the required Text Studio 3D, Dynamics or UniText add-ons.

## [1.3.1] - 2026-10-21

- Improved Unity 6.7 and Unity 7 compatibility. The Unity 6.7 compilation fixes cover lifecycle cleanup, scene identity in camera-demand and UniText viewport caches, and TextMeshPro shader property initialization.

## [1.3.0] - 2026-10-20

### Performance

- Greatly reduced the GPU cost of styled 2D text on mobile devices and standalone XR headsets. In measured Quest 3 scenes, 200 labels with a fill, outline and shadow rendered about 18 times faster, plain styled labels about 9 times faster, and composited titles about 10 times faster.
- Styles now use lighter rendering for common solid and gradient layers, glyph samples and simple decorations, and run material, graphic and animated effects only where needed. Effects such as Dissolve and Pixel Grid no longer slow unrelated layers; heavier effect groups may add a draw call.
- Simple Native quality styles with one solid fill, a round outline and a Distance Field outer shadow now use TextMeshPro's own SDF rendering by default. This lowers the cost of common labels, with TextMeshPro's edge filtering and combined fading; where letters touch, a later outline or shadow can cover an earlier face. Choose Exact Layering to preserve precise layer overlap. Richer styles retain layered rendering automatically.
- Layered animated titles now reuse unchanged static layers, limit shading to each layer's visible area and avoid redundant copies. In a measured Adreno 619 scene, an eight-layer 1400 px title fell from 649 to 42 ms of GPU time per frame, using about 5.5 MiB more peak appearance memory; the composition stayed within one 8-bit color step.
- Fixed mobile Vulkan shader failures that could leave layered labels, contour dashes, decorations or material-effect layers missing, including texture-backed rendering on an Adreno 619.
- Fixed styled 2D labels on Metal when an optional style table is empty, preventing invalid GPU reads without changing their appearance.
- Improved 2D style rendering with texture-backed data and Single Pass Instanced stereo, including shadows and Editor selection. Styles now select the correct rendering data across supported devices.
- Solid-colored underlines, strikethroughs and overlines render more efficiently on mobile GPUs, including dashed, dotted and wavy lines with skip ink. Long lines with Precise skip ink keep their gaps; extremely long lines fall back to glyph bounds with a warning.
- Settled static text now skips Text Studio's per-frame updates when its inputs are unchanged. Eligible styled text and compatible UniText Folio labels can sleep until their appearance or source changes, and large groups of parked Canvas TextMeshPro labels share scale checks while retaining correct SDF scaling.
- Animated, revealing and hiding text now skips unchanged preparation, effect work and mesh uploads. Reused effect bindings, lighter glyph evaluation and changed-only color, geometry and material submissions reduce per-frame CPU work while preserving the presented output.
- Appending to long text now resumes markup processing, segmentation and layout after the unchanged portion when its formatting and layout permit. Same-length plain-text replacements can reuse effect bindings, improving chat, dialogue and other frequently updated text.
- Pooled emitters and formatted numbers now avoid redundant resets, transform writes and temporary strings, especially when the displayed value stays the same.

### Reliability And Integrations

- The gallery defers offscreen previews, pauses hidden animations and loads shipped thumbnails correctly from local Package Manager installs instead of rendering them again.
- Improved clean-install and player-build reliability for prefab Reactions, UI Toolkit bindings, preview PNG export and packaged resources. Styles with unrecognized shader-quality settings now use the full renderer; a first player build can take longer while Unity compiles additional specialized shader variants.
- Shaped inline images can be identified consistently across compatible text renderers, including repeated glyphs and font, palette and variation choices. Compatible 3D renderers also retain the direction and source positions of curved outlines.
- Fixed unrevealed letters briefly appearing when TextMeshPro rebuilds text, and replacement text triggered by reveal or completion callbacks inheriting invisible leading glyphs from the previous line.
- Fixed wide 2D strokes being clipped at glyph edges when TextMeshPro padding is smaller than the requested stroke.
- Improved LED Studio text integration: markup animates correctly, scrolling preserves complete glyphs after font-size changes, and unchanged text avoids repeated layout and missing-character warnings. Setup preserves a board's mesh and existing font and style settings, keeps integration-owned text fields read-only and makes the integration easier to find.
- Fixed missing materials and errors when saving styled text as a prefab, applying prefab changes or moving an instance to another scene.
- Improved UniText Folio 3.20 and LightSide Core 4 compatibility for Canvas and world text, managed child renderers, runtime target changes and retained Reactions while preserving prefab targets. Native formulas, styling, reveal boundaries, rule geometry, opacity and tint remain intact during 3D rendering and style changes; unchanged layouts are reused, document cameras and refreshed geometry stay current, and invalid font sources are diagnosed earlier.
- Removed misleading shader-resource warnings on leaving Play Mode while retaining diagnostics for real rendering failures. Disabled mobile TextMeshPro outlines also stay disabled when an outline width is saved, and native materials work more consistently with Canvas and overlay styling.
- Improved Unity 6.7 imports and renderer compatibility, and removed obsolete-API warnings from bundled integrations on Unity 6.6 or newer.
- Reusable UI Toolkit sample controllers now support Unity 6.5+ PanelRenderer and labels that attach to or move between panels. Existing custom controller calls and saved host references may need updating; see the UI Toolkit migration guide.
- Fixed reversed Arc placement ignoring Auto Fit Radius and crowding glyphs.
- Fixed Adventure Creator speech setup placing its bridge inside a subtitle Canvas that becomes inactive, with clearer checks for incompatible subtitle routing.
- Corrected integration links, descriptions and setup guidance for UniText, PrimeTween, Naninovel, Yarn Spinner, UIEffect, Pixel Crushers and PlayMaker 2.
- Style gallery exports now include built-in Appearance, Writing and complete designs with their collection labels. The scripting reference and mobile/GPU performance guide cover more authoring, runtime and optimization workflows.

## [1.2.0] - 2026-10-05

- Redesigned Runtime Preparation as a project overview: a status card with prepared counts, one Prepare action for open scenes and build content, the build-automation toggle and an inline font-outline license choice. Details explain each kind of prepared data with its benefit and runtime fallback and link every text to its prepared data; Prepared data and Settings tabs hold the asset inventory and expert controls. Characters shown at runtime adds digit, Latin, punctuation and other character sets plus phrases to 2D and 3D preparation for text that changes while playing.
- Added named Appearance styles in markup with nested Replace and Overlay composition, scoped selection and registration of custom styles.
- Added shared paints with gradients, textures, repeating patterns and procedural noise, practical mapping and spread controls, contextual gradient recipes and independent color and finished-image adjustments.
- Added layered fills, contour strokes, shadows, glows, faux depth, bevels and material response, plus editorial and animated title effects with more consistent opacity, lighting and texture sampling.
- Added underline, overline, strikethrough, backgrounds, borders, connected range surfaces and glyph-derived backplates, with reusable treatments, pattern continuity, skip-ink options and Typewriter-aware backing visibility.
- Added finite Reactions for glyph, marker, signal and completion events, with deterministic variation, chance, cooldown, delay, named input gates, dependencies and bounded effect, audio and prefab responses. Prefab responses can optionally scale and offset with their text host, and optional physics responses can follow impact, break and return events.
- Simplified Advanced appearance conditions with expandable inline editors and clear add/remove controls, preserving nested selections, overlapping ranges and Undo. Adding or removing root exclusions in virtualized Apply Where conditions also preserves disclosures, text focus, selection and scroll.
- Added richer inline-image styling with original-color, tint and silhouette-fill choices, prepared silhouettes and predictable sizing, selection and reveal behavior.
- Added an Edit Selection shortcut beside Range mapping on paint, graphic and animated layers, making their selection easier to adjust while preserving existing selectors.
- Added Lens Magnifier and the `ReadsInfluenceTarget` effect capability. The Shared Spatial Target inspector, its Scene label and Browse Target Effects recognize effects that read the target directly, including the Lens Magnifier effect in the Text Magnifier sample.
- Added retained outgoing-letter Reactions across qualified TextMesh Pro, UI Toolkit and UniText outputs, preserving their presented appearance, clipping and pose while new text arrives. Unsupported capture routes report their limitations.
- Added reusable Typing Sparks, Completion Flash, Counter Outgoing and Outgoing Shards recipes and gameplay Behavior Profiles, with host-appropriate choices, warnings for incompatible saved recipes, preview controls, dependency editing and independent inline copies.
- Added Squiggle and improved Composed Effects, custom effects and renderer extensions with consistent timing, parameter handling, capability guidance, preview-only Solo and motion-accessibility behavior. Motion assignment is consolidated into source tags, profile-aware Default Effects and Typewriter Reveal/Hide controls.
- Added editable Custom Curve placement and shared curve assets, Scene knot editing and scoped selection, and expanded spatial wave, orientation, deformation and field controls.
- Adopted Unicode 17 grapheme and word segmentation, improved sprite and combining-character indexing, and fixed supplementary-character scrambling and substitute-glyph shape and padding.
- Fixed graphic and animated Appearance layers falling back to plain white with Word or Line mapping. Supported mappings now use consistent coordinates and preserve saved choices and Undo, while postprocessing shows only the mappings it supports.
- Rebuilt the Text Animator migration wizard as a guided, additive overview: a verdict with already-works, one-click and needs-you counts; step cards that explain what changes and run per step or per item (add Text Studio to Text Animator texts, sounds and events, typing speed, playbacks, style aliases); instruction cards for custom effects, scripts that call the Text Animator API, typed listeners and markup; live done states, a searchable findings list and a removal checklist. Project checks now skip unrelated prefabs, scenes and assemblies (about 23 s down to about 2 s in a large project) and leave Text Animator samples out by default, and repeated imports or listener copies update instead of duplicating.
- Corrected Appearance preset mapping so stencil graphics and face color ramps follow multiline and curved lettering, and depth ramps blend from front to back.
- Expanded the editable Appearance, Writing and complete Design library with layered title treatments, material finishes, animated surfaces and reusable recipes.
- Simplified Appearance authoring around Inline and Style, with separate Catalog and Custom choices, clear catalog style labels, a shared style browser, search, favorites, recent choices and reliable copying, saving and Undo. An empty inline stack preserves the text's native appearance.
- Unified Writing with Typewriter timing and shaped-letter progress, adding font-derived paths, pressure and stroke controls, reusable phrases, custom colors and shared 2D and 3D presentation settings. Writing distinguishes prepared handwriting, outline traces and automatic ink paths.
- Expanded Typewriter presets and reusable custom timing and Reveal/Hide treatments, with live inspector previews and mode-specific settings that preserve authored values.
- Improved text replacement and append continuity, whole-text dialogue defaults, changed-glyph and numeric transitions, reveal completion, action waits, pause ownership and playback recovery.
- Reduced idle evaluation, text-change work, selector cost, allocations and redundant uploads, improving long text, many-label scenes, animated Appearance and shader preparation. Layered styles now share storage and avoid extra composition when their effects can render directly.
- Expanded Appearance rendering on Metal, mobile Vulkan, OpenGL ES and WebGL through compatible texture-backed data, with clearer capability diagnostics and readable native fallback when styling is unavailable.
- Improved Canvas transforms and clipping, world-text visibility, material restoration, source mesh updates and layered output cleanup, fixing duplicated output, missing text, tint errors and edge artifacts.
- Added optional grouped world-text batching with sorting-aware eligibility and rendering statistics that explain the active route and its limitations.
- Runtime Preparation now covers fonts, images and geometry with improved prepared-font matching, fallback coverage and resource budgets. Install matching Text Studio and Text Studio 3D updates together when the add-on is used.
- Expanded optional UniText support for shaped text and compatible Folio Appearance output while preserving native layout, masks, sorting, interaction and document windows, with clearer version guidance and explicit fallback for unsupported glyph and decoration types. Added document-reader, interactive-journal and native spoiler-tag workflows.
- Expanded legacy Unity UI Text and UI Toolkit support, preserving editable input and password masking, authored UXML playback, presentation pauses and native output behavior.
- Improved optional-integration discovery, import prerequisites, local content-update verification and installation without customer-managed scripting defines.
- Improved native dialogue workflows and examples for Adventure Creator, Game Creator, Ink, Naninovel, Pixel Crushers, Yarn, PlayMaker and Visual Scripting, including choice, skip, reveal, cancellation and handoff behavior.
- Improved Timeline pause and seek ownership, Splines placement, Localization updates, LED Studio text fitting and capture, and optional Input System, UIEffect and PrimeTween workflows and examples.
- Improved bounded audio playback, glyph and named-marker cues, caption accessibility and motion preferences, with silent automatic Edit Mode previews and clearer runtime interaction boundaries. Marker routing can bind to nearby text automatically.
- Reorganized samples into directly accessible numbered tracks and native editable comparisons, with clearer controls, responsive layouts, readable stages and persisted recipe assets.
- Improved source editing, tag insertion and highlighting, literal and escaped markup parsing, contextual inspector controls, gallery navigation and previews, animated export timing, menu organization and lifecycle cleanup. New text created through the menu starts in Live preview, and live group-status updates preserve pointer interactions while editing inspector controls.
- Expanded runtime control with explicit append-and-reveal, per-glyph reveal age, presentation pauses, configurable spatial fields and reliable per-glyph visibility on plain text.
- Expanded the manual and shipped AI guidance for styling, Writing, Reactions, runtime control, integrations, preparation, Unicode and preview export.
- Removed hard Input System dependencies from base example assemblies; Whisperwood retains its keyboard controls through an automatically enabled optional backend.
- Fixed the UI Toolkit source example to resolve its built-in Typewriter preset without an asset URI import warning.

## [1.1.0] - 2026-08-26

- Added Unity 6.7 lifecycle ownership for runtime registries, authoring caches, editor services, integrations, and examples while retaining deterministic reset behavior on older supported Unity versions.
- Expanded effect authoring with progress-driven Surface Sweep and Shimmer highlights across ranges, lines, words, and other effect areas; new sweep angle, width, brightness, cadence, and reverse controls; deterministic Shake and Decrypt seeds; Chromatic Glitch seed and slice activity; and minimum Outline & Glow strength.
- Added renderer-independent scripting APIs and complete reference documentation for simulation extensions, including registration, glyph geometry and state, physical signals, and Edit Mode preview support.
- Added a production Text Magnifier example with polished lens and paper artwork, drag and auto-scan controls, live Edit Mode preview, strong magnification, and subtle glyph curvature over live TextMeshPro text.
- Redesigned Combat Feedback with balanced HUD cards, dedicated feedback lanes, camera-space compositing that keeps world damage text visible, clearer controls and pool status, and working target reactions after entering Play Mode. Released emitters no longer flash when their disappearance completes.
- Made optional integrations activate when imported without customer-managed scripting defines. Game Creator 2 Dialogue is now a separate add-on alongside the core Game Creator 2 integration.
- Rebuilt the Integrations window with clearable status and category filters, alphabetical cards, accurate import availability, clearer separation of companions, adapters, and samples, and expanded setup and troubleshooting guidance for each integration.
- Updated the optional UniText integration for UniText 3.3 with current animation guidance, improved Unicode and decoration handling, and more efficient reuse of 3D font outlines. UniText `3.3.0-pre.7` or newer is required.
- Improved Preview Content editing with theme-aware tag highlighting, reliable synchronization, accurate wrapping and alignment, and automatic scrolling for longer text.
- Improved inline tag authoring with active-token completion, schema-backed parameter values and clearer markup delimiters while preserving Undo, focus and existing content. `+ Tag` wraps and previews the complete selection; incomplete-tag help stops at the caret and the first parameter click remains active through focus changes.
- Improved gallery onboarding so object-producing recipes start in Live preview and lead users from Drop-In Text into the numbered Learn path.
- Fixed generated Gallery examples so animated, Wave, and Grid recipes start configured and visible, and fixed the Custom Effects lesson after a clean import.

## [1.0.2] - 2026-08-07

- Paused Edit Mode text updates while Unity builds the player.
- Added a collection face index to `TextStudioBackendShapedFontFace` and shared page-overflow helpers in `TextStudioPageUtility` for TextMeshPro renderers and decorations.

## [1.0.1] - 2026-08-05

### Initial release

- Animate TextMeshPro, UI Toolkit, and supported third-party text through one shared workflow.
- Create complete reveal, active, and hide sequences with reusable effects, typewriter presets, timings, playback, audio, and per-glyph motion.
- Combine effects through readable inline markup or reusable Composed Effects, with sequencing, spatial influence, color targeting, and renderer-aware 2D or 3D authoring.
- Build custom programmable Code Effects with typed defaults, aliases, ranges, and isolated runtime state, then author their lifecycle, playback, curves, timing, and combinations through the same Composed Effect workflow as built-ins.
- Edit every published Existing Effect parameter immediately without enable checkboxes, use sliders or draggable numeric labels, and keep compositions stable through explicit parameter snapshots and reset-to-current-default actions.
- Drive existing effects from Animator, Timeline, tween systems, gameplay, or editor scrubbing with one or more External Effect Drivers.
- Animate newly typed, pasted, inserted, or replaced player input without restarting text that was already present, using the included preset, connected input-field prefab, and guided lesson.
- Place text along lines, arcs, circles, waves, grids, spirals, rings, and Unity Splines while preserving multiline layout and offering flexible orientation controls.
- Build dialogue, subtitles, karaoke, long-form text, pages, scrolling, waits, input, markers, events, and external text-source experiences.
- Emit polished temporary and gameplay text with reusable presentation presets, pooling, number formatting, stacking, aggregation, target following, screen projection, and lifecycle events.
- Preview effects live from multiple views, compare renderers, scrub composed timing, and export presentation-ready MP4 or transparent GIF previews.
- Support accessible experiences with project-wide Full, Reduced, or No Motion policies and authoring guidance for flashing effects.
- Integrate with Timeline, PlayMaker, Game Creator, Yarn Spinner, Ink, Adventure Creator, PrimeTween, the Input System, and other optional production tools through guided setup.
- Explore a ready-to-open Timeline sequencing sample with reveal clips, blended effects, control markers, guided Edit Mode preview, and Game view transport controls.
- Start quickly with a Welcome journey, searchable gallery, recipes, guided lessons, production examples, project health checks, migration tools, and a complete demo.
- Extend the same foundation with optional Text Studio 3D, Mechanical Displays, Terminal FX, and custom renderer, effect, action, timing, placement, and text-source integrations.
