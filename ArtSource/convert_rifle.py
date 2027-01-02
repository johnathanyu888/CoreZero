"""SatySaty's rifle comes as a .blend with its cutters and sketches still in it. This keeps the finished, textured pieces, modifiers
applied, as Assets/external/models~/rifle.glb. Run: blender -b --factory-startup -Y -P ArtSource/convert_rifle.py"""
import bpy, os

RAW = os.path.dirname(os.path.dirname(os.path.abspath(__file__))) + "/Assets/external/models~/"
bpy.ops.wm.open_mainfile(filepath=RAW + "scifi_weapon.blend", use_scripts=False)
skip = {o.name for n in ("inserts", "reference") for o in bpy.data.collections[n].objects}
stock = {o.name for o in bpy.data.collections["stock"].objects}
graph, scene = bpy.context.evaluated_depsgraph_get(), bpy.data.scenes.new("out")
for o in list(bpy.data.objects):
    if o.type != "MESH" or o.name in skip or not any(m and m.name in ("canon matel", "paint") for m in o.data.materials):
        continue
    me = bpy.data.meshes.new_from_object(o.evaluated_get(graph), depsgraph=graph)
    me.transform(o.matrix_world)
    scene.collection.objects.link(bpy.data.objects.new(("Stock_" if o.name in stock else "Part_") + o.name.replace(".", "_").replace(" ", "_"), me))
for m in bpy.data.materials:
    m.name = {"canon matel": "Metal", "paint": "Paint"}.get(m.name, m.name)
bpy.context.window.scene = scene
bpy.ops.export_scene.gltf(filepath=RAW + "rifle.glb", use_active_scene=True, export_materials="EXPORT")
