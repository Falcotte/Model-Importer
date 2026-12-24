# Changelog

All notable changes to this package are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [1.0.0] - Unreleased

### Added

- `ModelSetup.SetUp(string modelPath, ModelSetupOptions options)`: import settings, a size in metres through the importer's scale factor, a material, a Humanoid avatar for a character and a wrapper prefab. A prefab that is there already keeps its model when it is the same file, with what was added under it. A character's bone mapping is worked out from the file at every setup.
- `ModelSetup.SetUpClips(string clipModelPath, string avatarModelPath, ClipOptions options, string prefabPath)`: the avatar copied from the character's model, the loop and root motion settings of each clip, and an animator controller with one state per clip. The clip options text of the last run is kept in the clips file's import settings.
- `ModelSetup.CreatePlaceholder(string prefabPath, Vector3 size)`: a wrapper prefab with a box that a model later replaces.
- `ModelSetup.CopyIntoProject(string sourceFilePath, string targetFolder, string newName)`: copies a file into the project, with the `.fbm` folder of a model.
- `ModelCommands` with `SetUpModel`, `SetUpClips`, `CreatePlaceholder` and `CopyIntoProject`: the same four with text in and text out, for an agent. They never throw, and the last line of what they return is `RESULT: DONE ...` or `RESULT: FAILED ...`.
- `ModelSetupOptions` with the text form `key=value;key=value` (`kind`, `look`, `size`, `sizeAxis`, `pivot`, `outlineWidth`, `baseColor`, `prefab`), and the enums `ModelKind`, `ModelLook`, `SizeAxis` and `ModelPivot`.
- `ClipOptions` with the text form `clip=flag,key:value|clip=flag|clip`, and `ClipFlags` (`Loop`, `InPlace`, `Blend` and `Centred`).
- The clip values `from`, `to` and `speed` in the clip options text: a clip keeps only that part of its take, and its state in the controller gets that speed. A frame that the last run gave and this one does not goes back to the take's own. `ClipReport` carries `FirstFrame`, `LastFrame` and `Speed`.
- `ModelSetupReport` and the `ClipReport` readonly struct: what a setup did, its warnings, and `ToText()` and `WriteTo(string filePath)`.
- `WrapperPrefab.GetDefaultPath(string modelPath)` and `WrapperPrefab.ModelChildName`.
- Editor window `Angry Koala/Models/Model Setup`, with the sections Model, Clips and Placeholder and the last report. It offers the options of the last run again and says when a stored path no longer leads to a file.
- Shader `Angry Koala/Models/Toon Outline`: two-tone cel shading with an inverted-hull outline whose width is in world units.
- Outline bake during import, for a model whose importer user data holds `OutlineBakeSettings`: a smoothed outline direction and a width scale in UV channel 3.
- Materials for the looks `lit` (`Universal Render Pipeline/Lit`) and `cel`, with textures found by the end of their names and metallic and roughness packed into one picture.
- Edit Mode tests in `Tests/Editor`, with Blender-made fixtures in `Tests/Editor/Fixtures~`.
- Assembly definitions `AngryKoala.Models.Editor` and `AngryKoala.Models.Tests.Editor`.
- `package.json` for distribution as a UPM package from `Assets/Models`.
