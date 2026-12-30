"""blender -b ArtSource/corezero_models.blend -P ArtSource/render_export.py -- [render|export] [names...]"""
import bpy, sys, math
from mathutils import Vector

ROOT = "C:/Users/Khali/CoreZero"
args = sys.argv[sys.argv.index("--") + 1:]
scene = bpy.data.scenes["CoreZero"]
bpy.context.window.scene = scene
roots = {o.name[3:]: o for o in scene.collection.objects if o.parent is None}
tree = lambda o: [o] + [d for c in o.children for d in tree(c)]
names = args[1:] or sorted(roots)

if args[0] == "export":
    for name in names:
        bpy.ops.object.select_all(action="DESELECT")
        objs = tree(roots[name])
        originals = [o.name for o in objs]
        for o in objs:
            # Unity finds parts by plain name, so drop the prefix and Blender's ".001" duplicates.
            o.name = o.name[3:].split(".")[0]
            o.select_set(True)
        bpy.ops.export_scene.fbx(filepath=f"{ROOT}/Assets/CoreZero/Art/Models/{name}.fbx", use_selection=True,
                                 apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
                                 object_types={"MESH", "EMPTY"}, use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False,
                                 axis_forward="-Z", axis_up="Y", colors_type="LINEAR")
        for o, original in zip(objs, originals):
            o.name = original
else:
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = scene.render.resolution_y = 480
    scene.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("w")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.09, 0.11, 0.14, 1)
    scene.world = world
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    for energy, rot in ((3.0, (50, 0, 35)), (1.2, (60, 0, -110)), (0.8, (-40, 0, 160))):
        sun = bpy.data.objects.new("s", bpy.data.lights.new("s", "SUN"))
        sun.data.energy = energy
        sun.rotation_euler = [math.radians(a) for a in rot]
        scene.collection.objects.link(sun)
    for name in names:
        show = set(tree(roots[name]))
        for o in scene.collection.objects:
            if o.type == "MESH":
                o.hide_render = o not in show
        bpy.context.view_layer.update()
        pts = [o.matrix_world @ Vector(c) for o in show for c in o.bound_box]
        lo = Vector(map(min, *[p for p in pts]))
        hi = Vector(map(max, *[p for p in pts]))
        centre, size = (lo + hi) / 2, (hi - lo).length
        if name == "ArenaShell":  # seen from inside
            cam.location = (0, -12, 3)
            look = Vector((0, 20, 0))
            cam.data.lens = 18
        else:
            d = Vector((0.75, -1.0, 0.55)).normalized()
            cam.location = centre + d * size * 1.55
            look = centre
            cam.data.lens = 60
        cam.data.clip_end = 500
        cam.rotation_euler = (look - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = f"{ROOT}/Logs/renders/{name}.png"
        bpy.ops.render.render(write_still=True)
