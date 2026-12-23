"""Writes the model files that the Edit Mode tests read, in the form Tripo writes its FBX files.

Run it with Blender 4.4, giving the folder to write into (normally the folder this script is in):

    & "$env:ProgramFiles\\Blender Foundation\\Blender 4.4\\blender.exe" --background --factory-startup `
        --disable-autoexec --python-exit-code 1 --python make_fixtures.py -- <output folder>

It writes Crate.fbx, Figure.fbx, FigureClips.fbx, TwoParts.fbx, their textures and README.txt. CrateYUp.fbx is
not written here: it is made from Crate.fbx by the normalise tool, see README.txt.

Everything is built from the numbers in this file. Nothing is random, and two runs into the same folder write the same bytes.
"""
import datetime
import math
import os
import struct
import sys
import zlib

import addon_utils
import bpy
from mathutils import Matrix, Vector

FRAMES_PER_SECOND = 30
CLIP_FRAMES = 30
WALK_DISTANCE = 0.5
TEXTURE_SIZE = 64

# 8-bit values of the pictures. Two colours in a row mean: left half, right half.
CRATE_TEXTURES = {
    'basecolor': ((200, 120, 60), (60, 120, 200)),
    'normal': ((128, 128, 255),),
    'metallic': ((51, 51, 51),),
    'roughness': ((204, 204, 204),),
}
FIGURE_TEXTURES = {
    'basecolor': ((90, 160, 90),),
    'normal': ((128, 128, 255),),
    'metallic': ((26, 26, 26),),
    'roughness': ((178, 178, 178),),
}

# Corners of the six faces of a box, wound so that each face points outward. 0 is the low side, 1 the high side.
BOX_FACES = (
    ((0, 0, 0), (0, 1, 0), (1, 1, 0), (1, 0, 0)),
    ((0, 0, 1), (1, 0, 1), (1, 1, 1), (0, 1, 1)),
    ((0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1)),
    ((1, 1, 0), (0, 1, 0), (0, 1, 1), (1, 1, 1)),
    ((0, 1, 0), (0, 0, 0), (0, 0, 1), (0, 1, 1)),
    ((1, 0, 0), (1, 1, 0), (1, 1, 1), (1, 0, 1)),
)

# Name, parent, head, tail. The character faces -Y, so its own left is +X. The right side is mirrored from the left.
CENTRE_BONES = (
    ('Hips', None, (0, 0, 0.50), (0, 0, 0.57)),
    ('Spine', 'Hips', (0, 0, 0.57), (0, 0, 0.64)),
    ('Spine1', 'Spine', (0, 0, 0.64), (0, 0, 0.71)),
    ('Spine2', 'Spine1', (0, 0, 0.71), (0, 0, 0.79)),
    ('Neck', 'Spine2', (0, 0, 0.79), (0, 0, 0.83)),
    ('Head', 'Neck', (0, 0, 0.83), (0, 0, 0.98)),
)
SIDE_BONES = (
    ('Shoulder', 'Spine2', (0.03, 0, 0.76), (0.13, 0, 0.76)),
    ('Arm', 'Shoulder', (0.13, 0, 0.76), (0.27, 0, 0.76)),
    ('ForeArm', 'Arm', (0.27, 0, 0.76), (0.40, 0, 0.76)),
    ('Hand', 'ForeArm', (0.40, 0, 0.76), (0.47, 0, 0.76)),
    ('UpLeg', 'Hips', (0.07, 0, 0.50), (0.07, 0, 0.27)),
    ('Leg', 'UpLeg', (0.07, 0, 0.27), (0.07, 0, 0.05)),
    ('Foot', 'Leg', (0.07, 0, 0.05), (0.07, -0.045, 0.015)),
    ('ToeBase', 'Foot', (0.07, -0.045, 0.015), (0.07, -0.08, 0.015)),
)

# Bone, low corner, high corner. The side boxes are those of the left side.
CENTRE_BOXES = (
    ('Hips', (-0.12, -0.06, 0.49), (0.12, 0.06, 0.57)),
    ('Spine2', (-0.13, -0.06, 0.57), (0.13, 0.06, 0.81)),
    ('Head', (-0.08, -0.08, 0.81), (0.08, 0.08, 1.00)),
)
SIDE_BOXES = (
    ('Arm', (0.13, -0.035, 0.725), (0.27, 0.035, 0.795)),
    ('ForeArm', (0.27, -0.03, 0.73), (0.40, 0.03, 0.79)),
    ('Hand', (0.40, -0.035, 0.74), (0.47, 0.035, 0.78)),
    ('UpLeg', (0.03, -0.04, 0.27), (0.11, 0.04, 0.49)),
    ('Leg', (0.035, -0.035, 0.05), (0.105, 0.035, 0.27)),
    ('Foot', (0.03, -0.08, 0.0), (0.11, 0.045, 0.05)),
)


class FixedTime(datetime.datetime):
    """Stands in for the clock in Blender's FBX writer, so that two runs write the same bytes."""

    @classmethod
    def now(cls, tz=None):
        return cls(2000, 1, 1)


class FixedDatetimeModule:
    datetime = FixedTime


def fix_exporter():
    """The writer takes the time of day, and makes the ids in the file with Python's hash, which differs per run."""
    addon_utils.enable('io_scene_fbx')
    from io_scene_fbx import export_fbx_bin, fbx_utils

    export_fbx_bin.datetime = FixedDatetimeModule
    fbx_utils.hash = lambda key: zlib.crc32(repr(key).encode('utf-8'))


def new_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = FRAMES_PER_SECOND
    scene.render.fps_base = 1.0
    fix_exporter()
    return scene


def write_png(path, colours):
    """An RGB picture of one colour, or of two halves side by side. Written by hand, so no colour is converted."""
    row = b''.join(bytes(colours[column * len(colours) // TEXTURE_SIZE]) for column in range(TEXTURE_SIZE))
    data = (b'\x00' + row) * TEXTURE_SIZE

    def chunk(kind, content):
        return struct.pack('>I', len(content)) + kind + content + struct.pack('>I', zlib.crc32(kind + content))

    header = struct.pack('>IIBBBBB', TEXTURE_SIZE, TEXTURE_SIZE, 8, 2, 0, 0, 0)
    with open(path, 'wb') as handle:
        handle.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', header) + chunk(b'IDAT', zlib.compress(data, 9))
                     + chunk(b'IEND', b''))


def check_png(path, colours):
    image = bpy.data.images.load(path, check_existing=False)
    image.colorspace_settings.name = 'Non-Color'
    found = []
    for column in (0, TEXTURE_SIZE - 1):
        start = column * image.channels
        found.append(tuple(int(round(image.pixels[start + channel] * 255)) for channel in range(3)))

    print('PIXELS %s left %s right %s' % (os.path.basename(path), found[0], found[1]))
    bpy.data.images.remove(image)
    if found != [colours[0], colours[-1]]:
        raise RuntimeError('wrong pixel values in ' + path)


def make_material(folder, name, textures):
    """A material whose four pictures lie in <name>.fbm."""
    texture_folder = os.path.join(folder, name + '.fbm')
    os.makedirs(texture_folder, exist_ok=True)
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    nodes = material.node_tree.nodes
    links = material.node_tree.links
    shader = nodes['Principled BSDF']
    sockets = {'basecolor': 'Base Color', 'normal': 'Normal', 'metallic': 'Metallic', 'roughness': 'Roughness'}
    for role, colours in textures.items():
        path = os.path.join(texture_folder, '%s_%s.png' % (name.lower(), role))
        write_png(path, colours)
        check_png(path, colours)
        node = nodes.new('ShaderNodeTexImage')
        node.image = bpy.data.images.load(path)
        if role != 'basecolor':
            node.image.colorspace_settings.name = 'Non-Color'

        if role == 'normal':
            normal_map = nodes.new('ShaderNodeNormalMap')
            links.new(node.outputs['Color'], normal_map.inputs['Color'])
            links.new(normal_map.outputs['Normal'], shader.inputs['Normal'])
        else:
            links.new(node.outputs['Color'], shader.inputs[sockets[role]])

    return material


def add_mesh(name, boxes, rects):
    """One mesh object made of boxes. The six faces of each box get their own places inside its UV rectangle."""
    vertices = []
    faces = []
    uvs = []
    for (low, high), (left, bottom, right, top) in zip(boxes, rects):
        first = len(vertices)
        corners = [(x, y, z) for x in (0, 1) for y in (0, 1) for z in (0, 1)]
        vertices.extend(tuple(high[axis] if corner[axis] else low[axis] for axis in range(3)) for corner in corners)
        width = (right - left) / 3
        height = (top - bottom) / 2
        for index, face in enumerate(BOX_FACES):
            faces.append([first + corners.index(corner) for corner in face])
            u = left + (index % 3) * width
            v = bottom + (index // 3) * height
            for du, dv in ((0, 0), (1, 0), (1, 1), (0, 1)):
                uvs.append((u + width * (0.05 + 0.9 * du), v + height * (0.05 + 0.9 * dv)))

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    layer = mesh.uv_layers.new(name='UVMap')
    for index, uv in enumerate(uvs):
        layer.data[index].uv = uv

    mesh.shade_smooth()
    mesh.update()
    item = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(item)
    return item


def hide_folder_path(path, folder):
    """Blender writes the full path of every texture into the file. Blanks the folder, keeping the length."""
    with open(path, 'rb') as handle:
        data = handle.read()

    for spelling in (folder + '\\', folder.replace('\\', '/') + '/'):
        needle = spelling.encode('utf-8')
        data = data.replace(needle, b'_' * (len(needle) - 1) + needle[-1:])

    with open(path, 'wb') as handle:
        handle.write(data)


def export(folder, file_name, with_clips=False):
    """Writes the scene as Tripo's files are: a Y-up header in metres, and Z-up data under objects turned -90."""
    path = os.path.join(folder, file_name)
    bpy.ops.export_scene.fbx(
        filepath=path,
        check_existing=False,
        use_selection=False,
        object_types={'MESH', 'ARMATURE'},
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_UNITS',
        axis_forward='-Z',
        axis_up='Y',
        use_space_transform=True,
        bake_space_transform=False,
        use_mesh_modifiers=False,
        mesh_smooth_type='OFF',
        use_tspace=False,
        use_custom_props=False,
        add_leaf_bones=False,
        primary_bone_axis='Y',
        secondary_bone_axis='X',
        use_armature_deform_only=False,
        armature_nodetype='NULL',
        bake_anim=with_clips,
        # Curves that do not change are left out and the keys reduced: with every bone keyed on every frame the
        # clip file is five times as large, and the motion is the same.
        bake_anim_use_all_bones=False,
        bake_anim_use_nla_strips=True,
        bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=False,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=1.0,
        path_mode='RELATIVE',
        embed_textures=False,
    )
    hide_folder_path(path, folder)


def make_crate(folder):
    new_scene()
    boxes = (
        ((-0.4, -0.5, 0.0), (0.4, 0.5, 0.6)),
        # The block on the front face (-Y), so that the front can be told from the back.
        ((-0.1, -0.56, 0.2), (0.1, -0.5, 0.4)),
    )
    # The box uses the left half of the pictures and the block the right half, so their colours differ.
    crate = add_mesh('Crate', boxes, ((0.02, 0.02, 0.48, 0.98), (0.52, 0.02, 0.98, 0.98)))
    crate.data.materials.append(make_material(folder, 'Crate', CRATE_TEXTURES))
    export(folder, 'Crate.fbx')
    return crate


def make_two_parts(folder):
    new_scene()
    part_a = add_mesh('PartA', (((-0.2, -0.2, 0.0), (0.2, 0.2, 0.6)),), ((0.02, 0.02, 0.48, 0.98),))
    part_a.location = (-0.21, 0.0, 0.0)
    # Half the size in the mesh and twice the size on the object: a scaled node that looks like PartA.
    part_b = add_mesh('PartB', (((-0.1, -0.1, 0.0), (0.1, 0.1, 0.3)),), ((0.52, 0.02, 0.98, 0.98),))
    part_b.location = (0.21, 0.0, 0.0)
    part_b.scale = (2.0, 2.0, 2.0)
    export(folder, 'TwoParts.fbx')
    return part_a, part_b


def mirrored(point):
    return (-point[0], point[1], point[2])


def figure_bones():
    bones = list(CENTRE_BONES)
    for side, place in (('Left', tuple), ('Right', mirrored)):
        for name, parent, head, tail in SIDE_BONES:
            if parent not in ('Hips', 'Spine2'):
                parent = side + parent

            bones.append((side + name, parent, place(head), place(tail)))

    return bones


def figure_boxes():
    boxes = list(CENTRE_BOXES)
    for name, low, high in SIDE_BOXES:
        boxes.append(('Left' + name, low, high))
    for name, low, high in SIDE_BOXES:
        boxes.append(('Right' + name, (-high[0], low[1], low[2]), (-low[0], high[1], high[2])))

    return boxes


def build_figure(folder, material_folder):
    """The mesh and its rig. The mesh is not a child of the rig, as in Tripo's files: only the modifier ties them."""
    scene = new_scene()
    armature = bpy.data.armatures.new('Armature')
    rig = bpy.data.objects.new('Armature', armature)
    scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    for name, parent, head, tail in figure_bones():
        bone = armature.edit_bones.new(name)
        bone.head = head
        bone.tail = tail
        if parent:
            bone.parent = armature.edit_bones[parent]

    bpy.ops.object.mode_set(mode='OBJECT')

    boxes = figure_boxes()
    # Each box has its own cell of a 4 by 4 grid in the pictures.
    rects = [((index % 4) / 4, (index // 4) / 4, (index % 4 + 1) / 4, (index // 4 + 1) / 4)
             for index in range(len(boxes))]
    figure = add_mesh('Figure', [(low, high) for _, low, high in boxes], rects)
    for index, (bone, _, _) in enumerate(boxes):
        group = figure.vertex_groups.new(name=bone)
        group.add(list(range(index * 8, index * 8 + 8)), 1.0, 'REPLACE')

    figure.modifiers.new('Armature', 'ARMATURE').object = rig
    # Both files use the same pictures in Figure.fbm.
    figure.data.materials.append(make_material(material_folder, 'Figure', FIGURE_TEXTURES))
    return rig, figure


def add_clip(rig, name, pose):
    """One clip as one strip on a track of its own. pose(t) gives, for t from 0 to 1, the turns and the offset.

    Both are given in the armature's axes, and turned here into each bone's own.
    """
    data = rig.animation_data or rig.animation_data_create()
    action = bpy.data.actions.new(name)
    data.action = action
    for frame in range(CLIP_FRAMES + 1):
        turns, offset = pose(frame / CLIP_FRAMES)
        for bone_name, (axis, degrees) in turns.items():
            bone = rig.pose.bones[bone_name]
            rest = bone.bone.matrix_local.to_3x3()
            turn = rest.inverted() @ Matrix.Rotation(math.radians(degrees), 3, axis) @ rest
            bone.rotation_mode = 'QUATERNION'
            bone.rotation_quaternion = turn.to_quaternion()
            bone.keyframe_insert('rotation_quaternion', frame=frame + 1)

        hips = rig.pose.bones['Hips']
        hips.location = hips.bone.matrix_local.to_3x3().inverted() @ Vector(offset)
        hips.keyframe_insert('location', frame=frame + 1)

    data.action = None
    track = data.nla_tracks.new()
    track.name = name
    strip = track.strips.new(name, 1, action)
    strip.name = name
    strip.action_slot = action.slots[0]
    track.mute = True
    for bone in rig.pose.bones:
        bone.matrix_basis = Matrix.Identity(4)


def idle_pose(t):
    sway = 5.0 * math.sin(2 * math.pi * t)
    return {'LeftArm': ('Y', sway), 'RightArm': ('Y', -sway)}, (0.0, 0.0, 0.0)


def walk_pose(t):
    swing = 25.0 * math.sin(2 * math.pi * t)
    turns = {
        # A turn around X moves a hanging leg backward (+Y) when positive.
        'LeftUpLeg': ('X', -swing),
        'RightUpLeg': ('X', swing),
        # A turn around Z moves the left arm backward and the right arm forward when positive.
        'LeftArm': ('Z', swing),
        'RightArm': ('Z', swing),
    }
    return turns, (0.0, -WALK_DISTANCE * t, 0.0)


def make_figure(folder):
    build_figure(folder, folder)
    export(folder, 'Figure.fbx')


def make_figure_clips(folder):
    rig, figure = build_figure(folder, folder)
    add_clip(rig, 'idle', idle_pose)
    add_clip(rig, 'walk', walk_pose)
    for track in rig.animation_data.nla_tracks:
        track.mute = False

    bpy.context.scene.frame_set(1)
    export(folder, 'FigureClips.fbx', with_clips=True)


def counts(*items):
    vertices = sum(len(item.data.vertices) for item in items)
    triangles = sum(len(polygon.vertices) - 2 for item in items for polygon in item.data.polygons)
    return '%d vertices, %d triangles' % (vertices, triangles)


def picture_lines(name, textures):
    lines = []
    for role, colours in textures.items():
        values = ', '.join('(%d, %d, %d)' % colour for colour in colours)
        if len(colours) == 2:
            values = 'left half %s, right half %s' % tuple('(%d, %d, %d)' % colour for colour in colours)

        lines.append('  %s.fbm/%s_%s.png: %s' % (name, name.lower(), role, values))

    return '\n'.join(lines)


README = """Model fixtures for the Edit Mode tests
======================================

All content here is made by make_fixtures.py (CrateYUp by the normalise tool from the script's Crate.fbx). It
holds nothing from Tripo or any other third party. The files only copy the form of Tripo's FBX files.

Sizes are in metres in Blender's axes: width X, depth Y, height Z. The front is -Y, a character's left is +X.

Form of the FBX files written by the script: FBX 7.4, header Y-up with UnitScaleFactor 100, top objects turned
(-90, 0, 0) over Z-up data, so Blender reads them back as z_up with no rotation. The rigged mesh is a top object
beside the Armature, not a child of it (Blender parents it to the rig on import). Smooth shading, one UV map.

Crate.fbx
  One mesh "Crate", one material "Crate". {crate}.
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
  One mesh "Figure" of 15 boxes, one armature "Armature", one material "Figure". {figure}.
  T-pose, 0.94 wide, 0.16 deep, 1.0 high, pivot at the bottom centre.
  Every box is weighted 1.0 to one bone: Hips, Spine2 (chest), Head, and on each side Arm, ForeArm, Hand, UpLeg,
  Leg, Foot. The other bones carry no box.
  Bones (22), root Hips:
    {bones}

FigureClips.fbx
  The same mesh and armature with two takes at {fps} frames per second, {frames} frames (1.0 s), frames 1 to 31:
    idle: both arms swing 5 degrees down, up past the start and back.
    walk: upper legs swing 25 degrees against each other, arms 25 degrees the other way, and Hips moves {walk} m
          forward in a straight line. Apart from that offset the last pose is the first.
  Curves that do not change are left out and the keys reduced, to keep the file small.
  It uses the pictures in Figure.fbm.

TwoParts.fbx
  No textures, no material. Two meshes "PartA" and "PartB", {parts} together.
  Each shows as 0.4 wide, 0.4 deep, 0.6 high on the ground, at x = -0.21 and x = +0.21, with a gap of 0.02.
  PartB's object has scale (2, 2, 2) over mesh data of half the size. Together 0.82 x 0.4 x 0.6.

Pictures ({size} x {size} PNG, 8-bit RGB, values as stored)
{crate_pictures}
{figure_pictures}

The vertex counts are Blender's. Unity splits vertices at UV seams, so it shows more.

Regenerating (PowerShell, in this folder)
  $blender = "$env:ProgramFiles\\Blender Foundation\\Blender 4.4\\blender.exe"
  & $blender --background --factory-startup --disable-autoexec --python-exit-code 1 `
      --python "$PWD\\make_fixtures.py" -- "$PWD"

  CrateYUp, from the Crate.fbx written above. The output folder has to be new or empty:
  $out = "$env:TEMP\\crate-yup"
  $tool = "$env:USERPROFILE\\ClaudeConfig\\dot-agents\\skills\\model-generation\\scripts\\run-blender.ps1"
  & $tool normalise "$PWD\\Crate.fbx" $out --name CrateYUp
  Copy-Item "$out\\CrateYUp.fbx" "$PWD" -Force
  Copy-Item "$out\\CrateYUp.fbm" "$PWD" -Recurse -Force

  The script writes the same bytes each run into the same folder (the length of its path shows in the FBX). The normalise tool does not: its file holds the time of writing.
"""


def main():
    folder = os.path.abspath(sys.argv[sys.argv.index('--') + 1]).rstrip('\\/')
    os.makedirs(folder, exist_ok=True)

    crate = make_crate(folder)
    crate_counts = counts(crate)
    make_figure(folder)
    figure_counts = counts(bpy.data.objects['Figure'])
    make_figure_clips(folder)
    part_counts = counts(*make_two_parts(folder))

    text = README.format(
        crate=crate_counts, figure=figure_counts, parts=part_counts,
        bones=', '.join(bone[0] for bone in figure_bones()),
        fps=FRAMES_PER_SECOND, frames=CLIP_FRAMES, walk=WALK_DISTANCE, size=TEXTURE_SIZE,
        crate_pictures=picture_lines('Crate', CRATE_TEXTURES),
        figure_pictures=picture_lines('Figure', FIGURE_TEXTURES))
    with open(os.path.join(folder, 'README.txt'), 'w', encoding='ascii', newline='\r\n') as handle:
        handle.write(text)

    print('FIXTURES DONE')


if __name__ == '__main__':
    main()
