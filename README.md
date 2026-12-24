# Angry Koala Models

Editor tooling that turns a generated 3D model into a prefab a game can use. It takes an FBX with its textures, as Tripo and other generators deliver them, and sets up the import settings, a real size in metres, a material for the project's look (URP Lit, or cel shading with an outline), a Humanoid avatar for a character, the settings of its animation clips with an animator controller, and a wrapper prefab that code and scenes refer to. A person runs it from one window. An agent runs it through static methods that take text and return text.

Everything is Editor code. The one thing that reaches a build is the toon outline shader.

**Use it for**

- Models from a generator that arrive as one FBX plus a folder of textures.
- Setting the same model up again after it was regenerated. The prefab, its GUID, whatever was added to its root and whatever was added under the model stay.
- Placeholders: a box of the right size under the prefab that the model later replaces.

**Do not use it for**

- Models whose parts need different materials. The whole model gets one material.
- Built-in or HDRP projects. The materials are URP materials.
- Loading models at runtime. It works on assets, in the Editor.

## Install

Add the package to the project's `Packages/manifest.json`:

```json
"com.angrykoala.models": "https://github.com/Falcotte/Model-Importer.git?path=/Assets/Models#v1.0.0"
```

The project must use the Universal Render Pipeline. The package needs no other AngryKoala module.

Minimum Unity version: 6000.3 (from `package.json`). Developed on Unity 6000.6.4f1.

## What a setup does

`ModelSetup.SetUp` on `Assets/Models3D/Chest/Chest.fbx`:

1. Checks the model path, the options, the shader, the material and the prefab. Nothing is changed when a check fails.
2. Measures the model from its vertices.
3. Sets the import settings: no imported materials, cameras, lights or visibility. A prop gets no rig and no animation. A character gets a Humanoid avatar made from the model. Its bone mapping is worked out from the file at every setup, so a regenerated model with another skeleton gets an avatar that fits it. A mapping corrected by hand in the avatar's configuration is replaced by the next setup.
4. With a `size`, sets the importer's scale factor so that the model measures that many metres. The prefab keeps a scale of 1.
5. For the `cel` look with an outline, writes the outline bake settings into the importer's user data. The bake then runs on every import of that model.
6. Imports the model again. For a character it then checks the avatar. Without a valid human avatar the setup fails here: the import settings stay changed, and no material or prefab is written.
7. Finds the textures by the end of their names and builds `Chest.mat` beside the model, or changes it in place when it is there.
8. Builds the wrapper prefab `Chest.prefab` beside the model: an empty root with the model as its child `Model`. A prefab that is there already is kept, see below.
9. Returns a report.

`ModelSetup.SetUpClips` does the same for a file that holds the character with its animation clips: Humanoid, the avatar copied from the character's model, the root motion settings of each clip, a controller with one state per clip, and that controller on the prefab's `Animator`. A clips file takes the model's skeleton again at every run, and one that makes its own avatar has it worked out from the file at every run, so a regenerated clips file is put right by running the setup again. A mapping corrected by hand in such a file's avatar is replaced by the next run, as for a model.

### A prefab that is there already

What a setup does with the prefab depends on its child `Model`:

| `Model` is | The setup |
|---|---|
| this model | Keeps it. Its position, rotation and scale are set again from the model and the pivot, and its renderers get the material. Objects and components added under it, references into it and its animator controller stay. |
| a placeholder box | Puts the model in its place. |
| another model file, or a model whose file is gone | Puts the model in its place and carries the animator controller over. What had been added under the old model goes with it, and the report warns about it. |
| anything else, such as a placeholder that got a collider | Fails and changes nothing. |

A prefab without a child `Model` is taken only when it is empty. The prefab's root, and what was added to it, is never touched.

## Public interface

```csharp
// Every method returns a report and fails in it. Only a required argument that is null throws.
public static class ModelSetup
{
    // Sets a model up as the options say and builds or updates its material and wrapper prefab.
    public static ModelSetupReport SetUp(string modelPath, ModelSetupOptions options);

    // Sets up a file of animation clips. avatarModelPath is the character's model; null or empty lets the clips
    // file make its own avatar. prefabPath is the wrapper prefab that gets the controller; null or empty for none.
    public static ModelSetupReport SetUpClips(string clipModelPath, string avatarModelPath, ClipOptions options,
        string prefabPath);

    // Makes a wrapper prefab that holds a box of this size, standing on its origin. Never replaces a prefab.
    public static ModelSetupReport CreatePlaceholder(string prefabPath, Vector3 size);

    // Copies a file from anywhere on disk into a folder under Assets. A model file brings its <name>.fbm folder.
    // newName renames both; null or empty keeps the name. A file that is there with other bytes stops the copy.
    public static ModelSetupReport CopyIntoProject(string sourceFilePath, string targetFolder, string newName);
}

// The same four as text in, text out, for an agent. They never throw. The returned text is the report: its last
// line is "RESULT: DONE ..." or "RESULT: FAILED ...". reportPath also writes that text to a file; null for none.
public static class ModelCommands
{
    public static string SetUpModel(string modelPath, string options, string reportPath);

    public static string SetUpClips(string clipModelPath, string avatarModelPath, string clipOptions,
        string prefabPath, string reportPath);

    // size is "x,y,z" in metres: width, height, depth.
    public static string CreatePlaceholder(string prefabPath, string size, string reportPath);

    public static string CopyIntoProject(string sourceFilePath, string targetFolder, string newName,
        string reportPath);
}

public sealed class ModelSetupOptions
{
    public const float DefaultOutlineWidth = 0.008f;

    public ModelKind Kind { get; set; }                  // Prop, Character
    public ModelLook Look { get; set; }                  // Lit, Cel
    public float Size { get; set; }                      // metres along SizeAxis; 0 keeps the file's size
    public SizeAxis SizeAxis { get; set; }               // Height (default), Width, Depth, Largest
    public ModelPivot Pivot { get; set; }                // Keep (default), Bottom, Centre, Top, Custom
    public Vector3 PivotPoint { get; set; }              // for Custom: metres from the file's origin, at final size
    public float OutlineWidth { get; set; }              // metres, only for Cel; 0 for no outline
    public string BaseColorPath { get; set; }            // a texture to use as base colour instead of the found one
    public string PrefabPath { get; set; }               // the wrapper prefab; default is beside the model

    public static bool TryParse(string text, out ModelSetupOptions options, out string error);
    public bool TryValidate(out string error);
    public string ToText();
}

public sealed class ClipOptions
{
    public IReadOnlyList<string> ClipNames { get; }
    public bool TryGetFlags(string clipName, out ClipFlags flags);
    public bool TryGetFirstFrame(string clipName, out float firstFrame);   // false when there is no such value
    public bool TryGetLastFrame(string clipName, out float lastFrame);
    public bool TryGetSpeed(string clipName, out float speed);
    public void Set(string clipName, ClipFlags flags);                     // keeps the clip's values
    public void SetFrames(string clipName, float? firstFrame, float? lastFrame);   // null takes a value away
    public void SetSpeed(string clipName, float? speed);
    public static bool TryParse(string text, out ClipOptions options, out string error);
    public string ToText();
}

[Flags]
public enum ClipFlags { None, Loop, InPlace, Blend, Centred }

public sealed class ModelSetupReport
{
    public bool Succeeded { get; }
    public string Failure { get; }                       // the first failure, null when there is none
    public string Summary { get; }
    public IReadOnlyList<string> Lines { get; }
    public IReadOnlyList<string> Warnings { get; }
    public string ModelPath { get; }
    public string PrefabPath { get; }
    public string MaterialPath { get; }
    public string ControllerPath { get; }
    public Vector3 Size { get; }                         // width, height, depth in metres after the setup
    public float ImportScale { get; }
    public int MeshCount { get; }
    public int VertexCount { get; }
    public int TriangleCount { get; }
    public int BoneCount { get; }
    public int MaterialSlotCount { get; }
    public bool HasAvatar { get; }
    public bool IsAvatarValid { get; }
    public bool IsAvatarHuman { get; }
    public int HumanBoneCount { get; }
    public IReadOnlyList<ClipReport> Clips { get; }      // Name, Length, FrameRate, IsHumanMotion, IsLooping, Flags,
                                                         // FirstFrame, LastFrame, Speed (float?, as asked for)
    public IReadOnlyList<string> CopiedPaths { get; }

    // Every line, then every warning as "warning: ...", then one last line: "RESULT: DONE <summary>" or
    // "RESULT: FAILED <failure>".
    public string ToText();

    // Writes ToText() to a file, as UTF-8 without a byte order mark.
    public void WriteTo(string filePath);
}

public static class WrapperPrefab
{
    public const string ModelChildName = "Model";

    // <model folder>/<model name>.prefab
    public static string GetDefaultPath(string modelPath);
}
```

`OutlineBakeSettings` is public too. It is the text the outline bake reads from the importer's user data; see Outline below.

## Options text

`ModelSetupOptions.TryParse` and `ModelCommands.SetUpModel` read `key=value;key=value`. Keys and values are case-sensitive. An unknown key, a key given twice or a bad value is an error.

| Key | Values | Meaning |
|---|---|---|
| `kind` | `prop`, `character` | Required. A character gets a Humanoid avatar. |
| `look` | `lit`, `cel` | Required. There is no default look. |
| `size` | a number above 0 | Metres. Without it the file's size is kept. |
| `sizeAxis` | `height`, `width`, `depth`, `largest` | Which measure `size` is. Default `height`. Only with `size`. |
| `pivot` | `bottom`, `centre`, `top`, or `x,y,z` | Where the prefab's origin is. Without it the file's own origin stays. The three names are taken from the bounds. `x,y,z` is in metres from the file's origin, at the final size. |
| `outlineWidth` | a number, 0 or above | Metres, only with `look=cel`. Default `0.008`. `0` means no outline. |
| `baseColor` | an asset path | Use this texture as the base colour instead of the one found by name. |
| `prefab` | an asset path ending in `.prefab` | The wrapper prefab. Default `<model folder>/<model name>.prefab`. |

Width is X, height is Y and depth is Z, as Unity shows the model.

## Clip options text

`ClipOptions.TryParse` and `ModelCommands.SetUpClips` read `clip=flag,key:value|clip=flag|clip`, for example `idle=loop|slash=from:40,to:88,speed:1.5|walk=loop,inPlace,centred|jump`. Flags and values are separated by commas, in any order. A clip that is not listed gets no flag. A listed clip that the file does not hold gives a warning.

| Flag | Meaning |
|---|---|
| `loop` | The clip loops (Loop Time). |
| `blend` | The end is blended into the start (Loop Pose). For a clip whose last pose is not its first. |
| `inPlace` | The forward and sideways movement is taken out of the pose and becomes root motion. The prefab's `Animator` does not apply root motion, so the character plays the clip on the spot and code moves it. Without the flag the movement stays in the pose. |
| `centred` | The clip's forward and sideways position is based on the centre of mass and not on where the file has it. Use it with `inPlace` when a walk or run plays beside its object. |

Turning and height always stay in the pose.

| Value | Meaning |
|---|---|
| `from:<frame>` | The first frame of the take that the clip keeps. 0 or above. |
| `to:<frame>` | The last frame of the take that the clip keeps. Above `from` when both are given. |
| `speed:<number>` | The speed of the clip's state in the controller. Above 0. |

Numbers are written with a dot for decimals. An unknown key, a key given twice in one entry or a bad value is an error.

The frames are those of the clip's import settings, and they have to lie inside the take's own range; a frame may be off that range by up to 0.001 of a frame. A run that asks for frames outside it fails: the clip settings and the stored options are unchanged, the rig settings stay changed. Each of the two bounds is handled by itself. A bound that is given is set. A bound that the last run gave and this run does not goes back to the take's own. Any other bound is left as it is, so a take that was split or trimmed by hand stays that way. Options that hold `[` or `]` are not stored, so the frames of such a run are not put back by a later one.

When the take that a clip was cut from is no longer in the file, there is no range to check against. A run that gives frames for such a clip, or would put them back, then warns that they are left as they are, and changes neither.

After the clips file was made again, for example with another length, a run that gives only one of `from` and `to` is checked together with the other bound that the clip already has (the take's own when the last run gave that one). It can then fail, or cut differently than you expect. Giving both avoids it.

A speed is only set when the options ask for one. A run without `speed` leaves the state's speed as it is, also one that an earlier run set.

The report line of each clip ends with its frames, such as `frames 40 to 88 of the take's 0 to 158`, and with `speed 1.5` only when the options of that run asked for a speed. A speed that the state kept from an earlier run is not named.

The controller is `<clips file name>.controller` beside the clips file: one state per clip, named after it, and no transitions. The default state is `idle` when there is such a clip, otherwise the first clip. A controller that is there is kept. Missing states are added, and a state named like a clip gets that clip when it is empty or holds a clip of this same file. A state that holds something else is left alone and named in the report: a blend tree, or a clip from another file such as an edited copy.

The text of the last run is kept in the clips file's import settings, and the window offers it again. A run replaces the flags of every clip: one that is not listed gets none. Frames and speeds follow the rules above.

## Calling it from an agent

With the Unity CLI and an open Editor:

```
unity command script eval --code "return AngryKoala.Models.ModelCommands.SetUpModel(\"Assets/Models3D/Chest/Chest.fbx\", \"kind=prop;look=lit;size=0.6\", null);"
```

The answer is the report text:

```
model: Assets/Models3D/Chest/Chest.fbx
import: globalScale 1, animation type None
size: 0.8 x 0.6 x 1.06 m (width, height, depth)
meshes: 1
vertices: 48
triangles: 24
bones: 0
material slots: 1
textures: base colour '...', normal '...', metallic and smoothness '...'
material: Assets/Models3D/Chest/Chest.mat, shader Universal Render Pipeline/Lit
outline: none
avatar: none
pivot: the prefab's origin is at 0, 0, -0.03 m (x, y, z) from the bottom centre of the bounds
prefab: Assets/Models3D/Chest/Chest.prefab
warning: the file's origin, which is the pivot, is 0.03 m from the bottom centre of the bounds: give pivot=bottom to have it there
RESULT: DONE Chest set up as prop, look lit, 0.6 m high, prefab Assets/Models3D/Chest/Chest.prefab
```

Read the last line: `RESULT: DONE ...` or `RESULT: FAILED ...`. Lines that start with `warning:` are things to pass on. A mesh the outline bake left out is one of them.

A whole character, from files outside the project:

1. `CopyIntoProject` the model file, then the clips file, into one folder under `Assets`.
2. `SetUpModel` on the model with `kind=character`.
3. `SetUpClips` on the clips file, with the model as the avatar model and the model's prefab as the prefab.

## The window

**Angry Koala > Models > Model Setup** has the same three jobs as sections: Model, Clips and Placeholder. Choosing a model that was set up before fills the fields from the options of that run, and choosing a clips file fills its clip options the same way. When a stored prefab or base colour path no longer leads to a file, the window says so, and what the setup will use in its place. The Clips section uses the model and the prefab of the Model section. The last report is shown at the bottom.

## Looks

`look=lit` builds a material with `Universal Render Pipeline/Lit`: base colour, normal map, and metallic with smoothness.

`look=cel` builds a material with the package's shader `Angry Koala/Models/Toon Outline`: two tones from the main light, shadows, fog, and an outline. Its base colour is the found picture, or the one given with `baseColor` (a flat-coloured version of the texture suits this look better than a painted one).

The material is `<model name>.mat` beside the model. When it is there it is changed in place: its shader when the look changed, and the values listed above. Everything else on it is kept, so a colour or threshold set by hand survives the next setup.

### Textures

Textures are found by the end of their file name, in `<model name>.fbm` beside the model, then in the model's own folder, then in `Textures` beside the model:

| Ending | Used as |
|---|---|
| `_basecolor` | Base colour |
| `_normal` | Normal map. Its import type is set to normal map. |
| `_metallic` and `_roughness` | Packed into `<model name>_MetallicSmoothness.png`: metallic in red, one minus roughness in alpha. |
| `_metallicsmoothness` | Used as it is, in place of packing. |

Other pictures are left alone.

- Keep each model in a folder of its own. In a folder that several models share, the pictures of another model are found by the same endings.
- The packed picture is written again by every lit setup while the two pictures it is made from are there. Retouch those, not the packed one.
- A map that was set on the material by hand is taken off again when no picture is found for it by name.

### Outline

The outline is an inverted hull: the mesh drawn a second time, pushed outward, showing its back faces. Two things are baked into each mesh when the model is imported, in UV channel 3:

- A direction that is the same for every vertex at one place, so the hull does not split open along hard edges and UV seams. It is stored against the vertex's own normal and tangent, so it follows the bones of an animated character.
- A width scale that thins the line where the model is thin, or where another part of it is close, so the hull does not poke through.

The bake reads its settings from the model importer's user data. `ModelSetup.SetUp` writes them for `look=cel` and removes them for `look=lit` or `outlineWidth=0`. All meshes of one model are baked together, at the size the model shows at.

The width is in world units: `outlineWidth` in metres at setup, `_OutlineWidth` in centimetres on the material. On screen it is kept between `_OutlineMinScreen` and `_OutlineMaxScreen` thousandths of the screen height, so it stays visible far away and does not grow without end close up.

What it needs and what it does not do:

- Anti-aliasing. MSAA 4x looks best. Without any, the line is jagged.
- Depth priming off on the URP renderer.
- UV channel 3 free. A mesh that already has data there is not baked, with a warning.
- Tangents on the mesh. Without them only the width scale is of use, with a warning.
- Mesh compression off on the model.
- A changed size or outline width needs a new bake. `SetUp` does that; changing `_OutlineWidth` on the material alone changes the width but not where it thins.
- Models over 200,000 triangles are not baked, with a warning.
- Parts that touch and share positions while facing opposite ways get an averaged direction there.
- No motion vectors for the hull, and the hull is not in the depth prepass.
- The shader has no variant for URP's Screen Space Shadows renderer feature. With that feature on, cel models should get no shadow from the main light. Not tried.
- Not tried in XR, with the deferred renderer, or in a player build.

## Rules

- Refer to the wrapper prefab, never to the model file. The model comes in with a rotation and gets replaced when it is regenerated.
- Put components and children on the prefab's root where you can. What is added under `Model`, such as a socket under a hand bone, stays while the model keeps its file. It goes when the model is set up from a file with another name. Not tried: an object under a bone that the regenerated model no longer has.
- After a model was regenerated, put the new file where the old one was, under the same name and with its `.meta` kept, and run the setup again with the same options. The window and the importer's user data remember them. For a character the setup is what makes the avatar fit the new file: until it has run, Unity may still build the avatar from the skeleton of the old one.
- After changing a character's size, set its clips up again. The clips file takes its scale from the character's model. The setup warns about it.
- A model under `Packages/` is read-only and cannot be set up. Copy it under `Assets` first.
- A prefab variant cannot be the wrapper.
- A second setup with the same options changes nothing.

## What it needs

- Unity 6000.3 or newer.
- The Universal Render Pipeline package.
- For `ModelCommands` from a shell: the Unity CLI and the Pipeline package (`com.unity.pipeline`) in the project. The package itself does not depend on them.

## Tests

Edit Mode tests in `Assets/Models/Tests/Editor`, assembly `AngryKoala.Models.Tests.Editor`. They import small models from `Tests/Editor/Fixtures~` into a temporary folder under `Assets` and delete it again. The fixtures are made with Blender by `Fixtures~/make_fixtures.py`; `Fixtures~/README.txt` says what each one is.

## Demo

`Assets/Demo` is outside the package and is not distributed with it. `Assets/Demo/Scenes/Demo.unity` shows three prefabs made by the package from the test fixtures: a crate with the lit look, the same crate with the cel look, and a character with the cel look whose controller holds the clips `idle` and `walk`. The models are boxes with smooth shading, there to show the steps and not to look good.

`Assets/Demo/Models/<name>` holds what one setup leaves: the model, its `.fbm` folder, the material, the packed picture and the prefab.
