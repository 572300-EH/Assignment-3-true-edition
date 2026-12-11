# Changelog

## [1.0.0]

### Added

- `ImageUtils.ResizeImage` decodes PNG, JPEG, BMP, GIF, TGA, TIFF, PSD, EXR, HDR and ICO files with the decoder behind Unity's texture import, on any thread and without an import, before the platform decoders. It scales with an alpha-correct area average of 8 to 16 samples per axis, encodes linear EXR and HDR pixels to sRGB and keeps the rows upright. TGA, PSD, EXR and HDR files outside the system formats keep alpha only when the `.meta` beside them marks it as transparency, matching Unity's texture previews. `ImageUtils.CanDecodeWithUnity` and `ImageUtils.CanResizeImage` report which types resize without an import. Unity keeps the decoder internal; it is resolved once by signature and the existing decoders remain the fallback.
- `ImageUtils.TryRenderDdsPreview` renders previews of BC1 to BC7, 8-bit, half and float DDS files on the GPU without importing them (main thread). Data formats such as BC4 and BC5 keep their values, HDR formats are clamped and sRGB encoded like the decoder path, and DXT3/BC2 files are rejected.
- `ImageUtils.TryGetHeaderDimensions` reads the pixel size of PNG, JPEG, BMP, GIF, TGA, TIFF, PSD, PSB, EXR, HDR, WebP, DDS and ICO files from their headers without decoding, also on background threads. `GetDimensions` tries it before decoding, and warnings about invalid headers appear only with `LogImageOperations`.

### Fixed

- Stage exact TextMesh Pro asset and shader GUIDs for `RegisterAssets`, which replaces `IncludeFolder`. Healthy materials and verified writable conversions skip atlas loading, and shared packages keep their repairs in memory.
- Accept uGUI 7's installed shader names when saving repaired TextMeshPro material references.
- Normalize directory separators when combining extended Windows filesystem paths.
- Image preview resizing checks the source header before invoking a native or optional decoder. The 1 GiB per-image limit accounts for RGBA channel depth and works on extensionless package cache files.
- Size searchable line-list status labels to fit the current count or filter summary on one line.
- Centralized the light-priority setting used by previews and samples for Unity 7 compiler compatibility. It retains per-pixel lighting on Built-in and priority in URP Forward when the per-object limit is reached.
- Calculate a depth of zero for bare Windows drive roots such as C: regardless of the editor’s current directory.
- Made Sample Lit import on Unity 7 and render with every URP rendering path. Its URP SubShaders reuse every installed URP Lit pass per URP version band: the GBuffer pass from URP 14, so Deferred and Deferred+ no longer skip Sample Lit objects on Unity 2022.3 through 6.7, motion vectors from URP 16 and XR motion vectors from URP 17. Replaced the removed surface shader syntax with explicit Built-in lighting, shadow, and baking passes for Unity 2022.3 through Unity 6.7.
