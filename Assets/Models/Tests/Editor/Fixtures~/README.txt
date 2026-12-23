Model fixtures for the Edit Mode tests
======================================

All content here is made by make_fixtures.py (CrateYUp by the normalise tool from the script's Crate.fbx). It
holds nothing from Tripo or any other third party. The files only copy the form of Tripo's FBX files.

Sizes are in metres in Blender's axes: width X, depth Y, height Z. The front is -Y, a character's left is +X.

Form of the FBX files written by the script: FBX 7.4, header Y-up with UnitScaleFactor 100, top objects turned
(-90, 0, 0) over Z-up data, so Blender reads them back as z_up with no rotation. The rigged mesh is a top object
beside the Armature, not a child of it (Blender parents it to the rig on import). Smooth shading, one UV map.

Crate.fbx
  One mesh "Crate", one material "Crate". 16 vertices, 24 triangles.
  A box 0.8 wide, 1.0 deep, 0.6 high, and a block 0.2 x 0.06 x 0.2 on the middle of its front face.
  The origin is the bottom centre of the big box. All of it together is 0.8 x 1.06 x 0.6, so the bottom centre
  of the bounds lies at y = -0.03 and inspect reports pivot_at_bottom_centre false.
  In the base colour picture the box shows the left colour and the block the right one.

CrateYUp.fbx
  Crate.fbx through the normalise tool: Y-up data, no rotation or scale on the object, same size and counts.
  The tool moves the pivot to the bottom centre of the whole bounds, 0.03 toward the front compared with
  Crate.fbx. (Its option --keep-pivot would leave the pivot; it was not used.) Textures in CrateYUp.fbm, the
  same pictures under the same names.

Figure.fbx
  One mesh "Figure" of 15 boxes, one armature "Armature", one material "Figure". 120 vertices, 180 triangles.
  T-pose, 0.94 wide, 0.16 deep, 1.0 high, pivot at the bottom centre.
  Every box is weighted 1.0 to one bone: Hips, Spine2 (chest), Head, and on each side Arm, ForeArm, Hand, UpLeg,
  Leg, Foot. The other bones carry no box.
  Bones (22), root Hips:
    Hips, Spine, Spine1, Spine2, Neck, Head, LeftShoulder, LeftArm, LeftForeArm, LeftHand, LeftUpLeg, LeftLeg, LeftFoot, LeftToeBase, RightShoulder, RightArm, RightForeArm, RightHand, RightUpLeg, RightLeg, RightFoot, RightToeBase

FigureClips.fbx
  The same mesh and armature with two takes at 30 frames per second, 30 frames (1.0 s), frames 1 to 31:
    idle: both arms swing 5 degrees down, up past the start and back.
    walk: upper legs swing 25 degrees against each other, arms 25 degrees the other way, and Hips moves 0.5 m
          forward in a straight line. Apart from that offset the last pose is the first.
  Curves that do not change are left out and the keys reduced, to keep the file small.
  It uses the pictures in Figure.fbm.

TwoParts.fbx
  No textures, no material. Two meshes "PartA" and "PartB", 16 vertices, 24 triangles together.
  Each shows as 0.4 wide, 0.4 deep, 0.6 high on the ground, at x = -0.21 and x = +0.21, with a gap of 0.02.
  PartB's object has scale (2, 2, 2) over mesh data of half the size. Together 0.82 x 0.4 x 0.6.

Pictures (64 x 64 PNG, 8-bit RGB, values as stored)
  Crate.fbm/crate_basecolor.png: left half (200, 120, 60), right half (60, 120, 200)
  Crate.fbm/crate_normal.png: (128, 128, 255)
  Crate.fbm/crate_metallic.png: (51, 51, 51)
  Crate.fbm/crate_roughness.png: (204, 204, 204)
  Figure.fbm/figure_basecolor.png: (90, 160, 90)
  Figure.fbm/figure_normal.png: (128, 128, 255)
  Figure.fbm/figure_metallic.png: (26, 26, 26)
  Figure.fbm/figure_roughness.png: (178, 178, 178)

The vertex counts are Blender's. Unity splits vertices at UV seams, so it shows more.

Regenerating (PowerShell, in this folder)
  $blender = "$env:ProgramFiles\Blender Foundation\Blender 4.4\blender.exe"
  & $blender --background --factory-startup --disable-autoexec --python-exit-code 1 `
      --python "$PWD\make_fixtures.py" -- "$PWD"

  CrateYUp, from the Crate.fbx written above. The output folder has to be new or empty:
  $out = "$env:TEMP\crate-yup"
  $tool = "$env:USERPROFILE\ClaudeConfig\dot-agents\skills\model-generation\scripts\run-blender.ps1"
  & $tool normalise "$PWD\Crate.fbx" $out --name CrateYUp
  Copy-Item "$out\CrateYUp.fbx" "$PWD" -Force
  Copy-Item "$out\CrateYUp.fbm" "$PWD" -Recurse -Force

  The script writes the same bytes each run into the same folder (the length of its path shows in the FBX). The normalise tool does not: its file holds the time of writing.
