"""Turns the downloads in Assets/external/models~ into game-ready files in Assets/CoreZero/Art/Hero: joined, real-world metres,
-Y forward and +Z up (Unity +Z and +Y), grip or axle at the origin, reduced to budget. Shapes no weapon, hand or drone itself.
Runs inside Blender, by MCP (execute_code) or blender -b -P. Works in its own scene and removes only what it imported."""
import bpy, bmesh, math, os, random, re
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

ROOT = "C:/Users/Khali/CoreZero"
RAW, HERO = ROOT + "/Assets/external/models~/", ROOT + "/Assets/CoreZero/Art/Hero/"
ONLY = set(filter(None, os.environ.get("CZ_ONLY", "").split(","))) or globals().get("CZ_ONLY")


class Bench:
    """A private scene: everything imported into it is removed again, and the user's scene is put back."""
    def __enter__(self):
        self.old = bpy.context.window.scene if bpy.context.window else bpy.context.scene
        self.kinds = [getattr(bpy.data, k) for k in ("objects", "meshes", "materials", "images", "armatures", "actions", "textures", "node_groups", "cameras", "lights", "collections")]
        self.had = [set(b.name for b in k) for k in self.kinds]
        self.scene = bpy.data.scenes.new("CoreZero Assets")
        if bpy.context.window:
            bpy.context.window.scene = self.scene
        return self

    def __exit__(self, *_):
        if bpy.context.window:
            bpy.context.window.scene = self.old
        for kind, had in zip(self.kinds, self.had):
            for block in [b for b in kind if b.name not in had]:
                kind.remove(block)
        bpy.data.scenes.remove(self.scene)


def load(name):
    before = set(bpy.data.objects)
    if name.endswith(".fbx"):
        bpy.ops.import_scene.fbx(filepath=RAW + name)
    elif name.endswith(".obj"):
        bpy.ops.wm.obj_import(filepath=RAW + name)
    else:
        bpy.ops.import_scene.gltf(filepath=RAW + name)
    bpy.context.view_layer.update()
    return [o for o in bpy.data.objects if o not in before]


def join(objects, keep=lambda o: True, name="Mesh"):
    """One bmesh in world space from the posed, modified shape of each kept object."""
    graph = bpy.context.evaluated_depsgraph_get()
    bm, mats = bmesh.new(), []
    for o in objects:
        if o.type != "MESH" or o.name.startswith("UCX") or not keep(o):
            continue
        me = bpy.data.meshes.new_from_object(o.evaluated_get(graph), depsgraph=graph)
        me.transform(o.matrix_world)
        if o.matrix_world.determinant() < 0:
            me.flip_normals()
        if me.uv_layers and me.uv_layers[0].name != "UVMap":
            me.uv_layers[0].name = "UVMap"
        slot = {}
        for i, m in enumerate(me.materials):
            key = m.name.split(".")[0] if m else ""
            if key not in mats:
                mats.append(key)
            slot[i] = mats.index(key)
        for p in me.polygons:
            p.material_index = slot.get(p.material_index, 0)
        bm.from_mesh(me)
    return bm, mats


def clip(bm, at, normal, cap=True, paint=None):
    """Cut away what lies on the normal's side and close the hole."""
    geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
    cut = bmesh.ops.bisect_plane(bm, geom=geom, plane_co=at, plane_no=normal, clear_outer=True)["geom_cut"]
    if cap:  # a plate the shape of the cut, 4 mm thick, in the paint found at its edge
        uv = bm.loops.layers.uv.active
        rim = [v for v in cut if isinstance(v, bmesh.types.BMVert)]
        face = max((f for v in rim for f in v.link_faces), key=lambda f: f.calc_area())
        paint = Vector(paint) if paint else sum((l[uv].uv for l in face.loops), Vector((0, 0))) / len(face.loops)
        across = Vector(normal).orthogonal().normalized()
        along = Vector(normal).normalized().cross(across)
        made = [bm.verts.new(v.co + Vector(normal) * k) for v in rim for k in (0.0, 0.004)]
        hull = bmesh.ops.convex_hull(bm, input=made)
        bmesh.ops.delete(bm, geom=list({v for v in hull["geom_interior"] + hull["geom_unused"] if isinstance(v, bmesh.types.BMVert) and v.is_valid}), context="VERTS")
        for f in {f for v in made if v.is_valid for f in v.link_faces}:
            for l in f.loops:
                l[uv].uv = paint + Vector((l.vert.co.dot(across), l.vert.co.dot(along))) * 0.05  # a speck of it, but not a point: that has no tangent, and lights up white


def drop_islands(bm, doomed):
    """Delete whole loose pieces whose bounds satisfy doomed(lo, hi)."""
    seen = set()
    for v in list(bm.verts):
        if v in seen:
            continue
        stack, island = [v], []
        seen.add(v)
        while stack:
            a = stack.pop()
            island.append(a)
            for e in a.link_edges:
                b = e.other_vert(a)
                if b not in seen:
                    seen.add(b)
                    stack.append(b)
        lo = Vector([min(p.co[i] for p in island) for i in range(3)])
        hi = Vector([max(p.co[i] for p in island) for i in range(3)])
        if doomed(lo, hi):
            bmesh.ops.delete(bm, geom=island, context="VERTS")


def write(bm, name, mats, budget=None, parent=None, matrix=None, crease=38):
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(0) < math.radians(crease)
    if matrix is not None:
        bm.transform(matrix)
        if matrix.determinant() < 0:
            bmesh.ops.reverse_faces(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    for m in mats or ["Body"]:
        me.materials.append(bpy.data.materials.get(m) or bpy.data.materials.new(m))
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    if budget and tris > budget:
        mod = o.modifiers.new("d", "DECIMATE")
        mod.ratio = budget / tris
        o.modifiers.new("n", "WEIGHTED_NORMAL").keep_sharp = True
    if parent:
        o.parent = parent
    return o


def export(objects, name):
    for o in bpy.context.scene.objects:
        o.select_set(o in objects)
    bpy.context.view_layer.objects.active = objects[0]
    # the files carry no textures: ArenaBuilder.HeroMaterial puts those on
    bpy.ops.export_scene.fbx(filepath=f"{HERO}{name}.fbx", use_selection=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
                             axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, bake_anim=False, path_mode="STRIP", colors_type="LINEAR")
    graph = bpy.context.evaluated_depsgraph_get()
    tris, pts = 0, []
    for o in objects:
        if o.type != "MESH":
            continue
        e = o.evaluated_get(graph)
        tris += sum(len(p.vertices) - 2 for p in e.data.polygons)
        pts += [o.matrix_world @ v.co for v in e.data.vertices]
    size = [round(max(p[i] for p in pts) - min(p[i] for p in pts), 3) for i in range(3)]
    print(f"MADE {name}: {tris} tris, {size[0]} x {size[2]} x {size[1]} m")


def spelled(name):
    """As fetch_models.py and ArenaBuilder spell a material's name."""
    name = re.sub(r"\.\d{3}$", "", name)  # Blender counts up names it has seen before
    return "".join(ch for ch in name if ch.isascii() and ch.isalnum()) or "Body"


def real(name, way=Matrix(), keep=lambda o: True, least=False):
    """A textured model from fetch_models.py, turned: one bmesh, and its material slots by the names its textures have."""
    mats = []
    graph = bpy.context.evaluated_depsgraph_get()
    bm = bmesh.new()
    found = [o for o in load(f"real_{name}.glb") if o.type == "MESH" and not o.name.startswith(("Icosphere", "Plane.005")) and len(o.data.polygons) and keep(o)]
    for o in [min(found, key=lambda o: len(o.data.polygons))] if least else found:
        me = bpy.data.meshes.new_from_object(o.evaluated_get(graph), depsgraph=graph)
        world = way @ o.matrix_world
        me.transform(world)
        if world.determinant() < 0:
            me.flip_normals()
        while len(me.uv_layers) > 1:
            me.uv_layers.remove(me.uv_layers[-1])
        if me.uv_layers:
            me.uv_layers[0].name = "UVMap"
        for a in list(me.color_attributes):
            me.color_attributes.remove(a)
        slot = []
        for m in me.materials:
            key = spelled(m.name) if m else "Body"
            if key not in mats:
                mats.append(key)
            slot.append(mats.index(key))
        for p in me.polygons:
            p.material_index = slot[p.material_index] if slot else 0
        bm.from_mesh(me)
    return bm, mats


def named(name, mats):
    """Slots as HeroMaterial looks for them: the model's own textures when it has one material, else one set for each."""
    return [name] if len(mats) == 1 else mats


def islands(bm):
    """Every loose piece: its vertices and its bounds."""
    seen = set()
    for v in list(bm.verts):
        if v in seen:
            continue
        stack, piece = [v], []
        seen.add(v)
        while stack:
            a = stack.pop()
            piece.append(a)
            for e in a.link_edges:
                b = e.other_vert(a)
                if b not in seen:
                    seen.add(b)
                    stack.append(b)
        yield piece, Vector([min(p.co[i] for p in piece) for i in range(3)]), Vector([max(p.co[i] for p in piece) for i in range(3)])


def only(bm, wanted):
    """Keep the loose pieces whose bounds are wanted."""
    doomed = [v for piece, lo, hi in list(islands(bm)) if not wanted(lo, hi) for v in piece]
    bmesh.ops.delete(bm, geom=doomed, context="VERTS")


def split(bm, chosen):
    """Move the loose pieces whose bounds are chosen into a bmesh of their own."""
    apart = bm.copy()
    only(apart, chosen)
    only(bm, lambda lo, hi: not chosen(lo, hi))
    return apart


def solid(bm, low, high):
    """A closed stand-in for the part of a gun between two corners, for a hand to close on."""
    hull = bmesh.new()
    for v in bm.verts:
        if all(low[i] <= v.co[i] <= high[i] for i in range(3)):
            hull.verts.new(v.co)
    bmesh.ops.convex_hull(hull, input=hull.verts[:])
    bmesh.ops.delete(hull, geom=[v for v in hull.verts if not v.link_faces], context="VERTS")
    bmesh.ops.recalc_face_normals(hull, faces=hull.faces)
    return hull


# ---- guns. Grip middle at the origin, barrel along -Y.

FORWARD = Matrix.Rotation(-math.pi / 2, 4, "Z")  # the weapon pack points along +X
ABOUT = Matrix.Rotation(math.pi / 2, 4, "Z")      # and these along -X


def sidearm():
    return real("Sidearm", ABOUT @ Matrix.Scale(0.0092, 4) @ Matrix.Translation(-Vector((4.1, 2.91, -3.3))))


def rifle():
    """DJMaesen's short carbine. Its tall iron sights go, and an open reflex sight stands on the rail: a thin hoop, nothing else."""
    bm, mats = real("Rifle", Matrix.Scale(0.0046, 4) @ Matrix.Translation(-Vector((-0.2, 4.0, -6.9))))
    clip(bm, (0, 0, 0.1833), (0, 0, 1))  # down to the flat of the rail
    clip(bm, (0, -0.030, 0.1833), (0, 0.46, 0.89), paint=(0.484, 0.761))  # its notched tail slopes away behind the sight, or it stands in the eye like a post; in matte black, or it mirrors the sky
    return bm, mats


def reflex():
    """Only the hoop of the sight and the plate it stands on, where the rifle's rail is: its battery drum would fill the lower half of
    the eye, and its painted lens gives way to Reflex.shader."""
    bm, mats = real("Reflex", Matrix.Scale(0.00052, 4))
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if mats[f.material_index] == "08Default"], context="FACES")
    only(bm, lambda lo, hi: not (hi.z < 0.0136 and lo.z > 0.0055 and hi.y < 0.0256))
    clip(bm, (0, -0.004, 0), (0, -1, 0))
    clip(bm, (0, 0, -0.003), (0, 0, -1))
    bm.transform(Matrix.Translation((0.001, -0.10, 0.1835)) @ Matrix.Scale(1.55, 4) @ Matrix.Translation((0, 0, 0.003)))
    return bm, ["01Default"]


def rail():
    bm, mats = real("RailCarbine", ABOUT @ Matrix.Scale(0.0019, 4) @ Matrix.Translation(-Vector((111, 1021.35, -41))))
    clip(bm, (0, 0.082, 0), (0, 1, 0))  # no stock: it would stand in the forearm
    return bm, mats


def scattergun():
    """Will Dudley's pump gun, its stock cut down to a grip. The fore-end comes off as a piece of its own."""
    bm, mats = real("Scattergun", Matrix.Scale(0.0074, 4) @ Matrix.Translation(-Vector((0, 33.5, -2.4))))
    clip(bm, (0, 0.050, 0), (0, 1, -0.35))
    return bm, mats


PUMP = lambda lo, hi: hi.y < -0.20 and lo.y > -0.60 and lo.z < 0.018 and hi.y - lo.y > 0.05  # the fore-end and what rides on it


def body(name):
    """Closed stand-ins for what a hand holds of each gun: the grip, and the receiver over it."""
    if name == "Saber":
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, segments=24, radius1=0.017, radius2=0.017, depth=0.27, matrix=Matrix.Rotation(math.pi / 2, 4, "X"))
        return [bm]
    bm, _ = dict(Sidearm=sidearm, Rifle=rifle, Rail=rail, Scattergun=scattergun)[name]()
    if name == "Scattergun":
        return [solid(bm, (-1, -0.06, -1), (1, 0.09, 1))]
    return [solid(bm, (-0.03, -0.035, -0.09), (0.03, 0.06, 0.028)), solid(bm, (-0.04, -0.10, 0.030), (0.04, 0.07, 0.14))]


# ---- hands: Valve's rigged glove, posed on the thing it holds.

def rotate(rig, bone, axis, degrees):
    p = rig.pose.bones[bone]
    head = (rig.matrix_world @ p.matrix).translation
    turn = Matrix.Translation(head) @ Matrix.Rotation(math.radians(degrees), 4, axis) @ Matrix.Translation(-head)
    p.matrix = rig.matrix_world.inverted() @ turn @ rig.matrix_world @ p.matrix
    bpy.context.view_layer.update()


def solids(held):
    """Trees of the closed bodies a hand meets: one bmesh or several."""
    return [BVHTree.FromBMesh(b) for b in (held if isinstance(held, list) else [held])]


def nearest(trees, p):
    return min(t.find_nearest(p)[3] for t in trees)


def inside(trees, p):
    return any(within(t, p) for t in trees)


def within(tree, p):
    """Odd number of walls above and beside it: within the solid."""
    votes = 0
    for way in (Vector((0.13, 0.02, 1)), Vector((1, 0.11, 0.07)), Vector((-0.05, 1, 0.09))):
        at, hits = Vector(p), 0
        while hits < 40:
            hit = tree.ray_cast(at, way)
            if hit[0] is None:
                break
            hits += 1
            at = hit[0] + way.normalized() * 1e-5
        votes += hits % 2
    return votes >= 2


def hand(held=None, place=Matrix(), rest=None):
    """The left glove. held: bmesh in the game's hand space; place: where the glove's own space sits in it."""
    rig = next(o for o in load("glove_left.fbx") if o.type == "ARMATURE")
    skin = next(o for o in rig.children if o.type == "MESH")
    back = place.inverted()
    tree = None
    if held:
        copies = [b.copy() for b in (held if isinstance(held, list) else [held])]
        for copy in copies:
            copy.transform(back)
        tree = solids(copies)
    names = {g.index: g.name for g in skin.vertex_groups}
    main = [max(v.groups, key=lambda g: g.weight).group if v.groups else -1 for v in skin.data.vertices]
    main = [names.get(g, "") for g in main]

    def skin_points(bones):
        graph = bpy.context.evaluated_depsgraph_get()
        e = skin.evaluated_get(graph)
        return [skin.matrix_world @ v.co for v, b in zip(e.data.vertices, main) if b in bones]

    def depth(bones):  # how many skin points are inside the held thing
        return sum(inside(tree, p) for p in skin_points(bones)[::2])

    for finger, limit in rest or ():
        chain = [f"finger_{finger}_{k}_l" for k in range(3)]
        if tree:  # open it clear of the thing first, then close on it
            rotate(rig, chain[0], "Z", 30)
        for k, most in enumerate(limit):
            most += 30 if tree and k == 0 else 0
            own = set(chain[k:] + [f"finger_{finger}_l_end", f"finger_{finger}_l_aux"])
            turned, step = 0, 6
            while turned < most:
                rotate(rig, chain[k], "Z", -step)
                turned += step
                if tree and depth(own) > 1:
                    rotate(rig, chain[k], "Z", step)
                    turned -= step
                    if step == 1:
                        break
                    step = 1 if step == 2 else 2
    clash = depth(set(main)) if tree else 0
    bm, mats = join([skin])
    # The cuff ends in a deep cup that catches the light: seat a plate 7 mm inside it, in the darkest paint of the palm.
    uv = bm.loops.layers.uv.active
    end = max(v.co.y for v in bm.verts)
    rim = [v.co.copy() for v in bm.verts if v.co.y > end - 0.012]
    dark = next(f for f in bm.faces if max(v.co.y for v in f.verts) < 0).loops[0][uv].uv.copy()
    c = sum(rim, Vector()) / len(rim)
    made = [bm.verts.new((c.x + (q.x - c.x) * 0.93, end - back_by, c.z + (q.z - c.z) * 0.93)) for q in rim for back_by in (0.007, 0.010)]
    hull = bmesh.ops.convex_hull(bm, input=made)
    bmesh.ops.delete(bm, geom=list({v for v in hull["geom_interior"] + hull["geom_unused"] if isinstance(v, bmesh.types.BMVert) and v.is_valid}), context="VERTS")
    for f in {f for v in made if v.is_valid for f in v.link_faces}:
        for l in f.loops:
            l[uv].uv = dark
    bm.transform(place)
    wrist = depth({"wrist_l"}) if tree else 0
    reach = 0
    if tree:
        tips = skin_points({f"finger_{f}_{k}_l" for f in ("middle", "ring", "pinky") for k in (1, 2)})
        reach = sum(nearest(tree, p) for p in tips) / len(tips)
    return bm, mats, clash, wrist, reach


# The thumb closes last, over the far side.
CURL = [("index", (70, 75, 45)), ("middle", (85, 95, 60)), ("ring", (85, 95, 60)), ("pinky", (85, 95, 60)), ("thumb", (30, 30, 30))]
TRIGGER = [("index", (14, 30, 24))] + CURL[1:]
RELAX = [("index", (0, 2, 2)), ("middle", (4, 5, 4)), ("ring", (8, 8, 6)), ("pinky", (10, 10, 8))]


def grip(x, y, z, yaw, pitch=0):
    """Where the glove sits round a handle at the origin: its palm beside it, its heel behind."""
    return Matrix.Rotation(math.radians(pitch), 4, "X") @ Matrix.Rotation(math.radians(-yaw), 4, "Z") @ Matrix.Translation((x, y, z))


GRIPS = dict(Saber=grip(0.042, 0.090, -0.005, 15, 50), Sidearm=grip(0.042, 0.074, -0.012, 12, 20), Rifle=grip(0.048, 0.066, -0.024, 12, 10),
             Rail=grip(0.048, 0.058, -0.024, 12, 20), Scattergun=grip(0.048, 0.078, 0.01, 4, 42))  # found by CZ_FIT below


CUFF = Vector((0, 0.055, 0))  # middle of the glove's cuff in its own space
EYE = Vector((-0.35, 0.7, 0.61))  # from the left hand to the head


def hands():
    arm, _ = forearm()
    for pose, held, place, curl in (
            ("", None, Matrix.Translation((0, 0.05, 0)) @ Matrix.Rotation(math.radians(-62), 4, "Y"), RELAX),
            *((name, body(name), GRIPS[name], TRIGGER) for name in ("Sidearm", "Rifle", "Rail", "Scattergun")), ("Saber", body("Saber"), GRIPS["Saber"], CURL)):
        bm, mats, clash, wrist, reach = hand(held, place, curl)
        # Arm space to the glove's own: straight on from the cuff, rolled so that its top, and so the readout, faces the eye.
        along = (place.to_3x3() @ Vector((0, 1, 0))).normalized()
        top = (EYE - EYE.dot(along) * along).normalized()
        lift = Matrix.Translation(CUFF) @ (place.to_3x3().inverted() @ Matrix((along.cross(top), along, top)).transposed()).to_4x4()
        print(f"HAND {pose or 'Open'}: {clash} of about 1200 skin points inside the grip, {wrist} at the wrist, fingers {reach * 1000:.1f} mm off it")
        if held:
            solid = solids(held)
            points = [place @ lift @ v.co for v in arm.verts]
            print(f"HAND   forearm: {sum(inside(solid, p) for p in points)} points inside the {pose}, {min(nearest(solid, p) for p in points) * 1000:.0f} mm clear of it")
        for side, mirror in (("Left", Matrix()), ("Right", Matrix.Scale(-1, 4, (1, 0, 0)))):
            root = write(bm.copy(), f"Glove{side}{pose}", ["Glove"], matrix=mirror, crease=75)
            marks = []
            for mark, at in (("WristAt", Vector()), ("WristFront", Vector((0, -0.1, 0))), ("WristUp", Vector((0, 0, 0.1)))):  # the forearm is set by these
                e = bpy.data.objects.new(mark, None)
                bpy.context.scene.collection.objects.link(e)
                e.parent, e.location = root, mirror @ place @ lift @ at
                marks.append(e)
            export([root, *marks], f"Glove{side}{pose}")
            for e in marks:  # or the next glove's would be called WristAt.001
                bpy.data.objects.remove(e)


def guns():
    for name, make in (("Sidearm", sidearm), ("Rifle", rifle), ("RailCarbine", rail), ("Reflex", reflex)):
        bm, mats = make()
        export([write(bm, name, named(name, mats) if name != "Reflex" else ["Reflex_01Default"], 14000)], name)
    bm, mats = scattergun()
    pump = split(bm, PUMP)
    gun = write(bm, "Scattergun", named("Scattergun", mats), 14000)
    export([gun, write(pump, "Pump", named("Scattergun", mats), parent=gun)], "Scattergun")  # the pump slides on its own
    bm, mats = saber()
    export([write(bm, "Saber", mats, 8000)], "Saber")
    painted("Forearm", *forearm(), budget=5000)
    sleeve()


# ---- flat-coloured models: repainted from ArenaBuilder's palette, edges broken, cavities shaded.

def seen_colour(obj_mats, uv, images):
    """Linear colour of a face: its texture at the middle of the face, or its plain colour."""
    m = obj_mats
    bsdf = next((n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None) if m and m.node_tree else None
    if not bsdf:
        return (0.3, 0.3, 0.3)
    link = bsdf.inputs["Base Color"].links
    node = link[0].from_node if link else None
    while node and node.type != "TEX_IMAGE":
        node = next((l.from_node for i in node.inputs for l in i.links), None)
    if not node or not node.image:
        return tuple(bsdf.inputs["Base Color"].default_value[:3])
    im = node.image
    if im.name not in images:
        images[im.name] = (im.size[0], im.size[1], im.pixels[:])
    w, h, px = images[im.name]
    k = (int(uv[1] % 1 * h) * w + int(uv[0] % 1 * w)) * 4
    return tuple(px[k:k + 3])


def paint(c, accent, lit):
    """Nearest finish by brightness; the model's own accent colour lights up, or turns to trim if there is a lot of it."""
    top, low = max(c), min(c)
    if top > 0.12 and (top - low) / top > 0.72 and accent(c):
        return lit
    grey = 0.3 * c[0] + 0.59 * c[1] + 0.11 * c[2]
    return "Dark" if grey < 0.03 else "Slate" if grey < 0.16 else "White" if grey < 0.45 else "Trim"


def bounds(bm):
    return [Vector([f(v.co[i] for v in bm.verts) for i in range(3)]) for f in (min, max)]


def repaint(source, accent=None, lit="Red", keep=lambda o: True, turn=Matrix(), bevel=0.008, size=1.0, axis=None, most=0.15):
    """One bmesh scaled so that its longest side, or the given axis, is size metres, with palette finishes as materials."""
    accent = accent or (lambda c: c[0] > 3.5 * c[1] and c[0] > 3.5 * c[2])
    graph = bpy.context.evaluated_depsgraph_get()
    images, finishes, bm = {}, [], bmesh.new()
    for o in load(source + ".glb"):
        if o.type != "MESH" or o.name.startswith("Icosphere") or not keep(o):
            continue
        graph.update()
        me = bpy.data.meshes.new_from_object(o.evaluated_get(graph), depsgraph=graph)
        uv, old = me.uv_layers.active, list(me.materials)
        for p in me.polygons:
            at = sum((uv.data[li].uv for li in p.loop_indices), Vector((0, 0))) / len(p.loop_indices) if uv else (0, 0)
            finish = paint(seen_colour(old[p.material_index] if old else None, at, images), accent, lit)
            if finish not in finishes:
                finishes.append(finish)
            p.material_index = finishes.index(finish)
        world = turn @ o.matrix_world
        me.transform(world)
        if world.determinant() < 0:
            me.flip_normals()
        bm.from_mesh(me)
    if lit in finishes and sum(f.calc_area() for f in bm.faces if f.material_index == finishes.index(lit)) > most * sum(f.calc_area() for f in bm.faces):
        finishes[finishes.index(lit)] = "Trim"  # a light, not a paint job
    for kind in (bm.loops.layers.uv, bm.loops.layers.color, bm.loops.layers.float_color):
        while len(kind):
            kind.remove(kind[0])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4 * (bounds(bm)[1] - bounds(bm)[0]).length)
    lo, hi = bounds(bm)
    bm.transform(Matrix.Scale(size / (max(hi - lo) if axis is None else (hi - lo)[axis]), 4))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    worn = bm.faces.layers.int.new("worn")
    hard = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > 0.6 and min(f.calc_area() for f in e.link_faces) > (bevel * 3) ** 2]
    if bevel:
        for f in bmesh.ops.bevel(bm, geom=hard, offset=bevel, segments=1, affect="EDGES", profile=0.5, clamp_overlap=True, material=-1)["faces"]:
            f[worn] = 1
    return bm, ["CZ_" + f for f in finishes]


def shade(ob, rays=20, reach=0.5):
    """Cavity occlusion and worn edges into vertex colours, as build_models.bake_ao does."""
    random.seed(1)
    dirs = [Vector((random.gauss(0, 1), random.gauss(0, 1), random.gauss(0, 1))).normalized() for _ in range(rays)]
    me = ob.data
    tree = BVHTree.FromPolygons([v.co for v in me.vertices], [p.vertices for p in me.polygons])
    colours = me.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    worn, cache = me.attributes.get("worn"), {}
    for p in me.polygons:
        for li in p.loop_indices:
            n, v = me.corner_normals[li].vector, me.loops[li].vertex_index
            key = (v, round(n.x, 1), round(n.y, 1), round(n.z, 1))
            if key not in cache:
                start = me.vertices[v].co.lerp(p.center, 0.04) + n * 0.004
                cache[key] = 1 - sum(tree.ray_cast(start, d if d.dot(n) > 0 else -d, reach)[0] is not None for d in dirs) / rays
            colours.data[li].color = (cache[key], worn.data[p.index].value if worn else 0, 0, 1)


def place(bm, pivot="middle"):
    """Move the origin: the middle, or the middle of the foot."""
    lo, hi = bounds(bm)
    c = (lo + hi) / 2
    bmesh.ops.translate(bm, verts=bm.verts, vec=-Vector((c.x, c.y, lo.z if pivot == "foot" else c.z)))
    return bm


def painted(name, bm, mats, budget=6000):
    ob = write(bm, name, mats, budget, crease=50)
    shade(ob)
    export([ob], name)


def turn(x=0, y=0, z=0):
    return Matrix.Rotation(math.radians(z), 4, "Z") @ Matrix.Rotation(math.radians(y), 4, "Y") @ Matrix.Rotation(math.radians(x), 4, "X")


def textured(name, size, budget, keep=lambda o: True, source=None, way=Matrix(), pivot=None):
    bm, _ = join(load(source or name.lower() + ".glb"), keep)
    bm.transform(way)
    lo, hi = bounds(bm)
    bm.transform(Matrix.Scale(size / max(hi - lo), 4))
    place(bm)
    if pivot:
        bmesh.ops.translate(bm, verts=bm.verts, vec=-Vector(pivot))
    return write(bm, name, [name], budget)


def drones():
    export([textured("Warden", 1.35, 5000, source="robot_head.glb")], "Warden")
    # The walker, folded behind its two shields; they come off as one piece (DefenseView.Enemies).
    parts = load("robot.glb")
    body, _ = join(parts, lambda o: o.name.startswith("EvilRoboBody"))
    guard, _ = join(parts, lambda o: o.name.startswith("EvilRoboShield"))
    lo, hi = bounds(body)
    fit = Matrix.Scale(1.9 / max(hi - lo), 4) @ Matrix.Translation(-(lo + hi) / 2)
    root = write(body, "Breacher", ["Breacher"], 6000, matrix=fit)
    export([root, write(guard, "Shield", ["Breacher"], 1500, parent=root, matrix=fit)], "Breacher")
    export([textured("Carrier", 2.4, 6000, lambda o: o.name == "RedFlyingForklift", "forklift.glb")], "Carrier")
    for name, size, way, accent in (
            ("Swarmer", 0.8, turn(), None), ("Leech", 0.95, turn(), lambda c: c[0] > 2.5 * c[2] and c[1] > 1.5 * c[2]), ("Phantom", 1.2, turn(z=-90), None),
            ("Disruptor", 1.3, turn(z=90), None), ("Bomber", 0.95, turn(), None), ("Hijacker", 1.6, turn(x=-90), None), ("Mender", 1.1, turn(), None),
            ("Splitter", 1.25, turn(), None)):
        bm, mats = repaint(name.lower(), accent, "Red", turn=way, size=size)
        painted(name, place(bm), mats, 4000)


def heavy(name, size, budget, way=Matrix(), palette=None):
    """A textured drone or ship: turned to face -Y, its longest side so many metres, its middle at the origin. One whose materials are
    flat colours takes the palette's instead, so it draws in one go."""
    bm, mats = real(name, way)
    lo, hi = bounds(bm)
    bm.transform(Matrix.Scale(size / max(hi - lo), 4))
    place(bm)
    export([write(bm, name, [palette(m) for m in mats] if palette else named(name, mats), budget)], name)


def heavies():
    """The gunner, the wasp, the walking bomb and the last boss."""
    heavy("Artillery", 1.75, 9000, turn(z=-90))
    heavy("Dart", 1.7, 7000, palette=lambda m: dict(Color004="CZ_Slate", material="CZ_Slate", Color001="CZ_Steel", ColorA062="CZ_Dark", auto3="CZ_Dark", ColorA07="CZ_Red", ColorA06="CZ_Red").get(m, "CZ_Trim"))
    heavy("Bruiser", 1.55, 7000)
    heavy("Dreadnought", 20.0, 34000)


def heads():
    """Turret heads: axle at the origin and barrel along -Y for the gimbal, or middle of the foot at the origin facing up."""
    bm, mats = real("ArcPylon", FORWARD @ Matrix.Scale(0.72, 4) @ Matrix.Translation(-Vector((-0.006, 0, 1.29))))
    only(bm, lambda lo, hi: lo.z > -0.235 and hi.z < 0.262 and abs(lo.x + hi.x) < 0.25 and hi.z > -0.19 and lo.z < 0.19)  # its own yoke and tripod stay behind
    export([write(bm, "ArcPylon", named("ArcPylon", mats), 9000)], "ArcPylon")
    bm, mats = real("Flak", Matrix.Scale(0.00275, 4) @ Matrix.Translation(-Vector((0, 6, 112))))
    only(bm, lambda lo, hi: lo.z > -0.20)
    export([write(bm, "Flak", named("Flak", mats), 9000)], "Flak")
    bm, mats = real("MineLayer")
    only(bm, lambda lo, hi: lo.z > 0.10)
    bm.transform(turn(x=-90))
    lo, hi = bounds(bm)
    bm.transform(Matrix.Scale(0.86 / (hi - lo).x, 4))
    export([write(place(bm, "foot"), "MineLayer", named("MineLayer", mats), 6000)], "MineLayer")
    bm, mats = real("Siphon")
    only(bm, lambda lo, hi: lo.z > 0.72 and hi.z > 0.95 and max(abs(lo.x), abs(hi.x), abs(lo.y), abs(hi.y)) < 1.15)
    lo, hi = bounds(bm)
    bm.transform(Matrix.Scale(1.15 / (hi - lo).y, 4))
    export([write(place(bm, "foot"), "Siphon", named("Siphon", mats), 7000)], "Siphon")
    bm, mats = real("DroneBay", turn(x=-90))
    lo, hi = bounds(bm)
    bm.transform(Matrix.Scale(1.12 / (hi - lo).y, 4))
    export([write(place(bm, "foot"), "DroneBay", named("DroneBay", mats), 5000)], "DroneBay")


def plating():
    """Bulkhead modules for the hall, 1 m tall faces along -Y, and the pipes of the pit."""
    for name in ("PanelA", "PanelB", "PanelC", "PanelD"):
        bm, mats = real(name, least=True)  # the file holds the same plate in several sizes of sheet
        lo, hi = bounds(bm)
        thin = min(range(3), key=lambda i: (hi - lo)[i])
        if thin == 2:
            bm.transform(turn(x=90))
        elif thin == 0:
            bm.transform(turn(z=-90))
        lo, hi = bounds(bm)
        bm.transform(Matrix.Scale(1 / (hi - lo).z, 4))
        lo, hi = bounds(bm)
        print("INFO2", name, [round(v, 3) for v in hi - lo])
        export([write(place(bm), name, [name], 900)], name)


def bosses():
    """The two lesser boss hulls and the engine pods that guard their cores."""
    bm, mats = repaint("boss_hull", lambda c: c[0] > 1.4 * c[1] and c[0] > 2 * c[2], "Red", turn=turn(z=-90), size=5.2, bevel=0.0)
    painted("BossHull", place(bm), mats, 12000)
    bm, mats = repaint("boss_tank", None, "Red", turn=turn(z=180), size=5.0, bevel=0.035)
    painted("BossTank", place(bm), mats, 6000)
    bm, mats = repaint("boss_pod", lambda c: False, "Red", size=2.0, bevel=0.0)
    place(bm)
    mats.append("CZ_Red")
    for f in bm.faces:  # the bell glows inside
        c = f.calc_center_median()
        if c.y > 0.15 and f.normal.x * c.x + f.normal.z * c.z < -0.25 * math.hypot(c.x, c.z):
            f.material_index = len(mats) - 1
    painted("BossPod", bm, mats, 3000)


def turrets():
    """Guns: axle at the origin, barrel along -Y. Fixed weapons: middle of the foot at the origin."""
    def heavy(source, length, axle, keep=lambda o: True, cut=None):
        bm, _ = join(load(source), lambda o: "Glass" not in o.name and keep(o))
        bm.transform(FORWARD)
        if cut is not None:
            clip(bm, (0, cut, 0), (0, 1, 0))
        lo, hi = bounds(bm)
        k = length / (hi - lo).y
        return bm, Matrix.Scale(k, 4) @ Matrix.Translation(-Vector(axle))
    for name, source, length, axle, cut, floor in (
            ("Repeater", "M6_Tempest_LOD1.fbx", 1.5, (0, 0.06, 0.02), None, -0.075), ("RailLance", "PX3_Nova_LOD1.fbx", 2.0, (0, 0, 0.03), 0.12, -0.02),
            ("Laser", "LR9_Helios_LOD1.fbx", 1.35, (0, -0.02, 0.04), 0.07, -0.012), ("Mortar", "RL84_Hammerfall_LOD1.fbx", 1.15, (0, 0, 0.05), None, 0.0)):
        bm, fit = heavy(source, length, axle, lambda o: "Belt" not in o.name and "Rocket" not in o.name, cut)
        if name == "Mortar":
            fit = turn(x=-51.5) @ fit
        if floor is not None:  # a mounted gun has no pistol grip or ammunition box
            clip(bm, (0, 0, floor), (0, 0, -1))
        export([write(bm, name, [name], 9000, matrix=fit)], name)
    for name, source, size, keep in (("Missile", "missile", 0.95, lambda o: "Base" not in o.name and "Middle" not in o.name),):
        bm, mats = repaint(source, lambda c: False, "Cyan", keep, size=size)
        painted(name, place(bm), mats)
    for name, size, lit in (("Aegis", 1.0, lambda c: c[2] > 1.3 * c[0] and c[2] > 0.3),
                            ("Stasis", 1.0, lambda c: c[2] > 1.25 * c[0] and c[2] > 0.25), ("NaniteBay", 0.62, lambda c: c[0] > 2.5 * c[2] and c[1] > 0.3), ("Pulse", 1.05, lambda c: c[0] > 1.8 * c[2])):
        source = "".join("_" + ch.lower() if ch.isupper() and k else ch.lower() for k, ch in enumerate(name))
        bm, mats = repaint(source, lit, "Cyan", size=size, axis=0)
        painted(name, place(bm, "foot"), mats)
    for name, source, size in (("Drone", "swarmer", 0.42), ("Mine", "bomber", 0.46), ("EmpMine", "emp_mine", 0.24)):  # your own small ones, lit cyan
        bm, mats = repaint(source, None, "Cyan", size=size, bevel=0.003)
        painted(name, place(bm), mats, 1500)
    bm, mats = repaint("turret_double", lambda c: False, "Cyan", lambda o: "Base" in o.name, size=0.96, axis=0)
    painted("TurretFoot", place(bm, "foot"), mats)


def saber():
    """The hilt is the rifle's scope body: a stepped shroud with a slanted emitter and a lit lens, slimmed to fit a fist, with
    a knurled sleeve where the fist goes. 27 cm."""
    bm, mats = join(load("rifle.glb"), lambda o: o.name.startswith("Part_View_Finder"))
    bm.transform(FORWARD)
    lo, hi = bounds(bm)
    c, r = (lo + hi) / 2, (hi.x - lo.x) / 2
    c.z = hi.z - r  # the round body's axis: its mounting feet hang below
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if math.hypot(v.co.x - c.x, v.co.z - c.z) > r * 1.04 and v.co.z < c.z], context="VERTS")
    bm.transform(Matrix.Diagonal((0.19, 0.27 / (hi.y - lo.y), 0.19, 1)) @ Matrix.Translation(-c))
    uv = bm.loops.layers.uv.active
    dark = Vector(GRIP_TEXEL)
    across, along, r = 36, 20, 0.0158
    rings = [[bm.verts.new(((r + 0.0011 * ((i + j) % 2)) * math.cos(math.tau * i / across), 0.046 - 0.084 * j / along, (r + 0.0011 * ((i + j) % 2)) * math.sin(math.tau * i / across))) for i in range(across)] for j in range(along + 1)]
    for a, b in zip(rings, rings[1:]):
        for i in range(across):
            f = bm.faces.new((a[i], a[(i + 1) % across], b[(i + 1) % across], b[i]))
            f.material_index = 0
            for l in f.loops:
                l[uv].uv = dark
    return bm, mats


GRIP_TEXEL = (0.34, 0.33)  # a flat dark spot of the rifle's metal sheet


def forearm():
    """The armoured forearm shell of the robot in Godot's TPS demo, wrist lugs and all, Origin in the
    middle of the glove's cuff, hand along -Y, the slot that carries the readout on top."""
    robot = [o for o in load("player.glb") if o.type == "MESH" and o.name.startswith("Robot_Arms")]
    source = next(o for o in robot if o.name.split(".")[0] == "Robot_Arms" and "forearm.R.003" in o.vertex_groups)
    bm = bmesh.new()
    for groups, finish, place_ in ((("forearm.R.003",), 0, None), (("forearmslider.R",), 1, None)):
        part = bmesh.new()
        part.from_mesh(source.data)
        ids, layer = {source.vertex_groups[g].index for g in groups}, part.verts.layers.deform.active
        bmesh.ops.delete(part, geom=[v for v in part.verts if max(v[layer].items(), key=lambda x: x[1], default=(-1, 0))[0] not in ids], context="VERTS")
        part.transform(source.matrix_world)
        if finish == 0:
            shell = bounds(part)
        for f in part.faces:
            f.material_index = finish
        me = bpy.data.meshes.new("part")
        part.to_mesh(me)
        bm.from_mesh(me)
    c = (shell[0] + shell[1]) / 2
    bm.transform(Matrix.Rotation(math.pi / 2, 4, "Z") @ Matrix.Scale(ARM, 4) @ Matrix.Translation((0.765, -c[1], -c[2])))
    bm.transform(Matrix.Translation((0, ARM_BACK, 0)))
    for kind in (bm.loops.layers.uv, bm.loops.layers.color, bm.loops.layers.float_color):
        while len(kind):
            kind.remove(kind[0])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    lo, hi = bounds(bm)  # fill the cuff, whose end is cut at a slant: the sleeve comes out through this
    mid, plug = (lo + hi) / 2, bmesh.new()
    for v in bm.verts:
        if v.co.y > lo.y + (hi.y - lo.y) * 0.5:
            plug.verts.new((mid.x + (v.co.x - mid.x) * 0.955, v.co.y - 0.006, mid.z + (v.co.z - mid.z) * 0.955))
    bmesh.ops.convex_hull(plug, input=plug.verts[:])
    bmesh.ops.delete(plug, geom=[v for v in plug.verts if not v.link_faces], context="VERTS")
    bmesh.ops.recalc_face_normals(plug, faces=plug.faces)
    me = bpy.data.meshes.new("plug")
    plug.to_mesh(me)
    bm.from_mesh(me)
    return bm, ["CZ_Dark", "CZ_Steel"]


def sleeve():
    """The suit's cloth from under the forearm's armour to past the elbow: gathered folds, widening as an arm does. v runs along
    it, and Sleeve.shader fades it out with v, so there is never an end to see."""
    arm, _ = forearm()
    lo, hi = bounds(arm)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    around, along, start, length = 28, 46, lo.y + (hi.y - lo.y) * 0.55, 0.44
    cx, cz = (lo.x + hi.x) / 2, (lo.z + hi.z) / 2
    rings = []
    for j in range(along + 1):
        t = j / along
        r = 0.036 + 0.013 * min(1, t / 0.15) + 0.005 * math.sin(min(1, max(0, (t - 0.45) / 0.3)) * math.pi)
        ring = []
        for i in range(around):
            a = math.tau * i / around
            fold = 0.0016 * math.sin(t * 74 + 1.3 * math.sin(a * 2 + t * 5)) + 0.0011 * math.sin(t * 131 + 2 * math.sin(a * 3 + 1))
            ring.append(bm.verts.new((cx + (r + fold) * 1.02 * math.cos(a), start + length * t, cz - 0.004 * t + (r + fold) * 0.94 * math.sin(a))))
        rings.append(ring)
    for j, (a, b) in enumerate(zip(rings, rings[1:])):
        for i in range(around):
            k = (i + 1) % around
            f = bm.faces.new((a[i], b[i], b[k], a[k]))
            for l, (u, v) in zip(f.loops, ((i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j))):
                l[uv].uv = (u / around, v / along)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    export([write(bm, "Sleeve", ["Sleeve"], crease=180)], "Sleeve")


def generator():
    """The reactor's power units: nisu's model, 1.5 m long, standing on its base."""
    ob = textured("Generator", 1.5, 6000, source="generator.obj")
    for v in ob.data.vertices:
        v.co.z += 0.36
    export([ob], "Generator")


ARM, ARM_BACK = 0.46, -0.014  # the shell's scale, and how far its lugs reach over the cuff


def fit():
    """Search for the best place for a hand: CZ_FIT=Sidearm blender -b -P process_assets.py"""
    which = os.environ["CZ_FIT"]
    held = body(which)
    found = []
    k, n = map(int, os.environ.get("CZ_PART", "0/1").split("/"))
    spots = [(x, y, z, yaw, pitch) for x in (0.036, 0.042, 0.048) for y in (0.058, 0.066, 0.074, 0.082) for z in (-0.024, -0.012, 0.0) for yaw in (-8, 2, 12, 22) for pitch in (0, 10, 20)]
    if which == "Scattergun":  # its grip slopes back like a stock's
        spots = [(x, y, z, yaw, pitch) for x in (0.036, 0.042, 0.048) for y in (0.058, 0.068, 0.078) for z in (-0.02, -0.005, 0.01) for yaw in (4, 14) for pitch in (30, 42, 54)]
    if which == "Saber":
        spots = [(x, y, z, yaw, 50) for x in (0.030, 0.036, 0.042) for y in (0.070, 0.080, 0.090) for z in (-0.02, -0.005) for yaw in (0, 15)]
    for spot in spots[k::n]:
        before = set(bpy.data.objects)
        _, _, clash, wrist, reach = hand(held, grip(*spot), CURL if which == "Saber" else TRIGGER)
        found.append((clash + wrist * 20 + reach * 4000, clash, wrist, round(reach * 1000, 1), spot))
        for o in set(bpy.data.objects) - before:
            bpy.data.objects.remove(o)
    for f in sorted(found)[:3]:
        print("FIT", which, f)


STEPS = dict(fit=fit) if os.environ.get("CZ_FIT") else dict(guns=guns, hands=hands, drones=drones, bosses=bosses, turrets=turrets, heavies=heavies, heads=heads, plating=plating, generator=generator)
with Bench():
    for name, step in STEPS.items():
        if not ONLY or name in ONLY:
            step()
