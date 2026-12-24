# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Development Workflow

This is a Unity project. Building, running, and testing all happen inside the Unity Editor (6000.6.4f1, from `ProjectSettings/ProjectVersion.txt`). Open the project in Unity, or drive the open editor with `unity command` (see the global editor automation rules). Open the solution in your IDE for code editing with IntelliSense.

Work happens on the `development` branch. `main` is the release branch.

To open the setup window: **Angry Koala > Models > Model Setup**.

Tests live in `Assets/Models/Tests/Editor` (Edit Mode). Run them from the Test Runner, or with `unity command test run --mode editor --filter AngryKoala.Models.Tests`. They import models, so the whole set takes about a minute.

## Repository Layout

- `Assets/Models/` is the package. It holds `package.json` (`com.angrykoala.models`, version 1.0.0), the Editor code in `Scripts/Editor/`, the shader in `Shaders/`, and the tests in `Tests/Editor/`. Consumers install it from git with `?path=/Assets/Models#<tag>`.
- `Assets/Models/Tests/Editor/Fixtures~/` holds the test models. Unity does not import a folder whose name ends in `~`; the tests copy what they need into `Assets/__ModelsTests_<n>` and delete it again.
- `Assets/Demo/` is the demo scene and three models set up by the package. It is outside the package and is not distributed with it.
- `Assets/Settings/` holds the project's URP assets. MSAA is 4x there, for the outline.
- `README.md` at the root is the user guide. `Assets/Models/CHANGELOG.md` is the changelog.

## Distribution

The module is a UPM package whose root is `Assets/Models`. It depends on the Universal RP package and on Unity's animation and image conversion modules, and on no other AngryKoala module. The minimum Unity version is 6000.3 (`package.json`); it has only been run on 6000.6.4f1.

Nothing made by Tripo or another generator belongs in this repository, and nothing from Mixamo. Test and demo models are made with Blender by `Fixtures~/make_fixtures.py`.

## Architecture

The package lives entirely under `Assets/Models/`. Its namespace is `AngryKoala.Models`.

### Assemblies

- `AngryKoala.Models.Editor`: `Scripts/Editor/`, Editor only. There is no runtime assembly: the shader is the only part that reaches a build.
- `AngryKoala.Models.Tests.Editor`: `Tests/Editor/`, Edit Mode tests, namespace `AngryKoala.Models.Tests`.

`AssemblyInfo.cs` makes the internals visible to the tests.

### Public API

**`ModelSetup`**: `SetUp`, `SetUpClips`, `CreatePlaceholder`, `CopyIntoProject`. Each returns a `ModelSetupReport` and fails in it; only a required argument that is null throws.

**`ModelCommands`**: the same four with text in and text out, for an agent through `unity command script eval`. They never throw.

**`ModelSetupOptions`**, **`ClipOptions`**: the options, each with `TryParse` and `ToText`. **`ModelKind`**, **`ModelLook`**, **`SizeAxis`**, **`ModelPivot`**, **`ClipFlags`**: their enums.

**`ModelSetupReport`**, **`ClipReport`**: the result. `ToText()` ends in exactly one `RESULT: DONE ...` or `RESULT: FAILED ...` line.

**`WrapperPrefab`**: `GetDefaultPath` and `ModelChildName` are public, the rest is internal.

**`OutlineBakeSettings`**: the text the outline bake reads from the importer's user data.

**`ModelSetupEditorWindow`**: the window.

### Structure

- `Scripts/Editor/` root: the entry points `ModelSetup`, `ModelCommands`, `ModelSetupEditorWindow`.
- `Setup/`: options, report, `KeyValueText` (the `key=value;key=value` text and invariant numbers), `ImporterUserData` (the `[AngryKoala.Models.<Key>:<text>]` parts in an importer's user data), `ModelMeasurement`, `ModelImportSettings`, `WrapperPrefab`, `ModelFiles`.
- `Materials/`: `TextureSet` (finds textures by suffix), `MetallicSmoothnessPacker`, `ModelShaders`, `ModelMaterialBuilder`.
- `Outline/`: `OutlineBakeSettings`, `OutlineBakeTarget`, `OutlineBaker`, `OutlinePostprocessor`.
- `Animation/`: `ClipFlags`, `ClipOptions`, `AvatarSetup`, `ClipSetup`, `ClipControllerBuilder`.

### A model setup

`ModelSetup.SetUp` checks everything it can first (the model path, the options, the shader, the base colour, the material path, the prefab), then measures the model, applies `ModelImportSettings`, writes the user data, reimports, builds the material with `ModelMaterialBuilder`, and puts the model into the prefab with `WrapperPrefab.SetModel`. The report lines are added as each step finishes. For a character the avatar is checked right after the reimport: without a valid human avatar the setup fails there, with the import settings changed and no material or prefab written.

A model importer's user data holds up to two parts: `Setup` is the options text of the last setup, which the window reads back, and `Outline` is the bake settings, present only for the cel look with a width above 0. A clips file's importer holds `Clips`, the clip options text of the last run, and the packed metallic and smoothness picture's importer holds `Packed`. Other text in the user data is kept.

### The outline bake

`OutlinePostprocessor.OnPostprocessModel` runs for every model whose user data has an `Outline` part. It collects one `OutlineBakeTarget` per distinct mesh, with the mesh's world matrix during import, and `OutlineBaker.Bake` works on all of them in that one shared space. It welds positions across meshes with a small tolerance, averages a direction per position, ray casts inward and outward for a width scale, and writes direction and scale into UV channel 3, with the direction stored against the vertex's own normal and tangent. The shader's outline pass decodes it.

`OutlinePostprocessor.LastReport` and `LastWarnings` hold what the last bake said. `ModelSetup` clears them before the reimport and copies them into the report after it.

### Clips

`ClipSetup.Run` sets a clips file to Humanoid with the avatar copied from the character's model and the same scale factor, applies the flags and the frames of each clip, and has `ClipControllerBuilder` make or update `<clips file name>.controller`, with the speeds that the options give. The frames are checked against the take's own range (the importer's `defaultClipAnimations`, by `takeName`) before any clip setting or the stored options change. `WrapperPrefab.SetController` puts it on the `Animator` of the prefab's `Model`. The prefab and the controller path are checked before the importer is touched. A state keeps a motion that is not a clip of this file, and a run in which no clip is human motion fails before the controller is built.

## Conventions and gotchas

- `OutlinePostprocessor.GetVersion()` must be raised whenever the baked output changes. Unity otherwise reports an inconsistent import result for models it has cached.
- A model's size is set through the importer's `globalScale`, never through a transform. The wrapper prefab's root and `Model` keep a scale of 1.
- Tripo's FBX files are Z-up, so the mesh node comes in rotated by (270, 0, 0). Measure through `ModelMeasurement`, which works on what is shown, not on the mesh's own bounds. The fixtures have the same form.
- `WrapperPrefab.SetModel` keeps the child `Model` when it is an instance of the same model file, and only sets its transform, material and root motion again, so that what was added under it and what refers into it survives. It replaces a placeholder, an instance of another model file and a model whose file is gone, and carries the animator controller over. Any other `Model` child is refused in `CheckModelTarget`, before anything changes. The prefab's root is never touched.
- The pivot is applied from the model asset's own transform and a fresh measurement every time, never on top of what the prefab holds. Otherwise it drifts when a setup is repeated.
- Unity stores the bone mapping and the skeleton it worked out in the model's `.meta` the second time the import settings are saved, and from then on builds the avatar from that copy, also when the file got another skeleton. `ModelImportSettings.ClearBoneMapping` empties both for a character and for a clips file that makes its own avatar, so every setup works them out from the file. After a model setup the `.meta` holds neither; a clips file is saved twice in a run, so its `.meta` holds the copy worked out in that run. A clips file with a copied avatar takes the model's skeleton again at every run. A changed `globalScale` alone does not make a stored copy stale (measured). `AvatarSetup.Describe` counts the human bones on the avatar, because the importer holds the mapping only while it is in memory from an import.
- The material is changed in place, and only the values the builder owns. Do not recreate it: scenes and people hold on to it.
- Check before changing. A failure that could have been found before the importer was touched belongs in the checks at the top of `SetUp` or `ClipSetup.Run`.
- The `Clips` text that the previous run stored decides whether a clip's first or last frame is put back to the take's own, so `ClipSetup` reads it before it stores the new one. A bound that no run asked for is never touched: it may have been set by hand.
- `ModelCommands` must not throw, whatever it is given. `ModelCommandsTests` pins its signatures down through reflection, because agents call it by name with strings.
- After `SaveAndReimport`, get the importer and the assets again. The old references are stale.
- Numbers in text are written and read with the invariant culture, through `KeyValueText`.
- Tests that provoke a Unity error on purpose (a box imported as Humanoid) expect it with `LogAssert.Expect`. Those errors still show in the console after a run.
- `TestAssets.AssertNoneLeft` in a teardown fails the test that left a temporary folder behind.
- The demo's models are the fixtures, copied and set up through `ModelCommands`. To rebuild them, delete `Assets/Demo/Models` and run the same commands again; the scene refers to the prefabs by GUID, so keep the `.meta` files if the scene should keep its objects.
- Documentation must match the code and the tests. If behaviour changes, update `README.md`, `CHANGELOG.md` and the tests together.
