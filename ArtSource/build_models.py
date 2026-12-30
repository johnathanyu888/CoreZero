"""Generates every CoreZero model from the traits in REFERENCES.md.
Runs inside Blender (MCP or -b -P). Only touches datablocks prefixed CZ_ and the CoreZero scene."""
import bpy, bmesh, math, random, sys
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

OUT = "C:/Users/Khali/CoreZero/ArtSource/corezero_models.blend"
TAU = math.tau

# colour, metallic, roughness, emission strength
PALETTE = {
    "Dark": ((0.008, 0.010, 0.016), 0.2, 0.7, 0), "Slate": ((0.022, 0.032, 0.050), 0.5, 0.5, 0),
    "Alloy": ((0.30, 0.33, 0.37), 0.9, 0.32, 0), "White": ((0.62, 0.64, 0.66), 0.1, 0.45, 0),
    "Rubber": ((0.035, 0.038, 0.042), 0.0, 0.85, 0), "Copper": ((0.55, 0.18, 0.05), 0.9, 0.35, 0),
    "Gold": ((0.70, 0.42, 0.06), 1.0, 0.3, 0), "Hazard": ((0.75, 0.22, 0.0), 0.2, 0.5, 0),
    "Cyan": ((0.0, 0.78, 1.0), 0, 0.4, 3), "Orange": ((1.0, 0.20, 0.0), 0, 0.4, 3),
    "Red": ((1.0, 0.02, 0.07), 0, 0.4, 3), "Plate": ((0.07, 0.07, 0.078), 0.2, 0.62, 0),
    "Paint": ((0.24, 0.24, 0.26), 0.0, 0.8, 0), "Plate2": ((0.049, 0.049, 0.055), 0.2, 0.62, 0), "Lamp": ((1.0, 0.82, 0.66), 0, 0.4, 3), "Ember": ((0.5, 0.09, 0.02), 0, 0.5, 1), "Frost": ((0.02, 0.22, 0.5), 0, 0.5, 1), "Violet": ((0.25, 0.08, 1.0), 0, 0.4, 3),
}
MAT_INDEX = {name: i for i, name in enumerate(PALETTE)}


def clean():
    scene = bpy.data.scenes.get("CoreZero")
    for coll in (bpy.data.objects, bpy.data.meshes, bpy.data.materials):
        for block in [b for b in coll if b.name.startswith("CZ_")]:
            coll.remove(block)
    if scene is None:
        scene = bpy.data.scenes.new("CoreZero")
    return scene


def make_materials():
    mats = []
    for name, (rgb, metal, rough, emit) in PALETTE.items():
        m = bpy.data.materials.new("CZ_" + name)
        m.use_nodes = True
        bsdf = m.node_tree.nodes["Principled BSDF"]
        bsdf.inputs["Base Color"].default_value = (*rgb, 1)
        bsdf.inputs["Metallic"].default_value = metal
        bsdf.inputs["Roughness"].default_value = rough
        if emit:
            bsdf.inputs["Emission Color"].default_value = (*rgb, 1)
            bsdf.inputs["Emission Strength"].default_value = emit
        mats.append(m)
    return mats


class Part:
    """Accumulates primitives into one mesh object."""
    def __init__(self):
        self.bm = bmesh.new()

    def _add(self, tmp, matrix, mat, bevel=0.0):
        if bevel > 0:
            bmesh.ops.bevel(tmp, geom=tmp.edges[:], offset=bevel, segments=1, affect="EDGES", profile=0.5)
        bmesh.ops.transform(tmp, matrix=matrix, verts=tmp.verts)
        for f in tmp.faces:
            f.material_index = MAT_INDEX[mat]
        me = bpy.data.meshes.new("CZ_tmp")
        tmp.to_mesh(me)
        tmp.free()
        self.bm.from_mesh(me)
        bpy.data.meshes.remove(me)

    def box(self, size, at=(0, 0, 0), mat="Slate", rot=(0, 0, 0), bevel=0.015, matrix=None):
        t = bmesh.new()
        bmesh.ops.create_cube(t, size=1)
        bmesh.ops.scale(t, vec=size, verts=t.verts)
        m = matrix or Matrix.Translation(at) @ Matrix.Rotation(rot[2], 4, "Z") @ Matrix.Rotation(rot[1], 4, "Y") @ Matrix.Rotation(rot[0], 4, "X")
        self._add(t, m, mat, min(bevel, min(size) * 0.3))

    def cyl(self, r, depth, at=(0, 0, 0), mat="Slate", axis=(0, 0, 1), r2=None, seg=24, caps=True, bevel=0.0):
        t = bmesh.new()
        bmesh.ops.create_cone(t, cap_ends=caps, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=depth)
        q = Vector((0, 0, 1)).rotation_difference(Vector(axis).normalized())
        self._add(t, Matrix.Translation(at) @ q.to_matrix().to_4x4(), mat, bevel)

    def rod(self, a, b, r, mat="Alloy", seg=8, r2=None):
        a, b = Vector(a), Vector(b)
        self.cyl(r, (b - a).length, (a + b) / 2, mat, b - a, r2, seg)

    def sphere(self, r, at=(0, 0, 0), mat="Slate", sub=3, scale=(1, 1, 1)):
        t = bmesh.new()
        bmesh.ops.create_icosphere(t, subdivisions=sub, radius=r)
        self._add(t, Matrix.Translation(at) @ Matrix.Diagonal((*scale, 1)), mat)

    def torus(self, R, r, at=(0, 0, 0), mat="Alloy", axis=(0, 0, 1), seg=48, sides=8, arc=TAU):
        t = bmesh.new()
        full = arc >= TAU - 1e-4
        rings = []
        for i in range(seg if full else seg + 1):
            a = arc * i / seg
            out = Vector((math.cos(a), math.sin(a), 0))
            rings.append([t.verts.new(out * (R + r * math.cos(b)) + Vector((0, 0, r * math.sin(b))))
                          for b in (TAU * j / sides for j in range(sides))])
        for i in range(seg):
            p, q = rings[i], rings[(i + 1) % len(rings)]
            for j in range(sides):
                t.faces.new((p[j], q[j], q[(j + 1) % sides], p[(j + 1) % sides]))
        rot = Vector((0, 0, 1)).rotation_difference(Vector(axis).normalized())
        self._add(t, Matrix.Translation(at) @ rot.to_matrix().to_4x4(), mat)

    def tube(self, r_out, r_in, depth, at=(0, 0, 0), mat="Slate", seg=32):
        """Closed thick-walled cylinder, so both walls face the right way in engine."""
        t = bmesh.new()
        rings = [[t.verts.new((r * math.cos(TAU * i / seg), r * math.sin(TAU * i / seg), z)) for i in range(seg)]
                 for r, z in ((r_out, -depth / 2), (r_out, depth / 2), (r_in, depth / 2), (r_in, -depth / 2))]
        for k in range(4):
            a, b = rings[k], rings[(k + 1) % 4]
            for i in range(seg):
                t.faces.new((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i]))
        self._add(t, Matrix.Translation(at), mat)

    def path(self, points, r, mat="Alloy", seg=8):
        for a, b in zip(points, points[1:]):
            self.rod(a, b, r, mat, seg)

    def object(self, name, scene, mats, parent=None, at=(0, 0, 0), recalc=True):
        """Geometry was authored in model space; `at` becomes the pivot."""
        bmesh.ops.translate(self.bm, vec=-Vector(at), verts=self.bm.verts)
        if recalc:
            bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        me = bpy.data.meshes.new("CZ_" + name)
        self.bm.to_mesh(me)
        self.bm.free()
        for m in mats:
            me.materials.append(m)
        ob = bpy.data.objects.new("CZ_" + name, me)
        scene.collection.objects.link(ob)
        ob.location = at
        if parent:
            ob.parent = parent
            ob.location = Vector(at) - Vector(parent.get("pivot", (0, 0, 0)))
        ob["pivot"] = tuple(at)
        return ob


# Blender convention here: +Z is up, -Y is forward (becomes Unity +Z).

def basis(at, up):
    """Frame lying on the shell at `at`: X right, Y up (towards `up`), Z into the arena."""
    n = -at.normalized()
    y = (up - n * up.dot(n)).normalized()
    x = y.cross(n)
    return Matrix((x, y, n)).transposed().to_4x4(), x, y, n


def numeral(part, text, at, up, height, mat):
    """Squared painted numbers, as on the Echo Arena walls: seven-segment strokes."""
    segments = {"0": "abcdef", "1": "bc", "2": "abged", "3": "abgcd"}
    frame, x, y, n = basis(at, up)
    w, h, t = height * 0.55, height, height * 0.18
    shapes = {"a": (0, h / 2, w, t), "g": (0, 0, w, t), "d": (0, -h / 2, w, t), "f": (-w / 2, h / 4, t, h / 2),
              "b": (w / 2, h / 4, t, h / 2), "e": (-w / 2, -h / 4, t, h / 2), "c": (w / 2, -h / 4, t, h / 2)}
    for i, char in enumerate(text):
        offset = (i - (len(text) - 1) / 2) * w * 1.7
        for key in segments[char]:
            sx, sy, sw, sh = shapes[key]
            part.box((sw, sh, 0.05), matrix=Matrix.Translation(at + x * (offset + sx) + y * sy) @ frame, mat=mat, bevel=0)


# Layout copied from Echo Arena screenshots (see REFERENCES.md). The pole axis is Y: +Y is the warm end.
def arena_shell(scene, mats):
    random.seed(4)
    ico = bmesh.new()
    bmesh.ops.create_icosphere(ico, subdivisions=3, radius=1.0)
    ico.faces.ensure_lookup_table()
    reach = 28.2 / min(f.calc_center_median().length for f in ico.faces)  # plate centres just outside the collision sphere
    bmesh.ops.scale(ico, vec=(reach, reach, reach), verts=ico.verts)
    octants, done = {}, set()
    seams = Part()
    for face in ico.faces:  # huge plates: most are two triangles with no join between them
        if face in done:
            continue
        group = [face]
        free = [f for e in face.edges for f in e.link_faces if f != face and f not in done]
        if free and random.random() < 0.75:
            group.append(random.choice(free))
        done.update(group)
        centre = sum((f.calc_center_median() for f in group), Vector()) / len(group)
        key = (centre.x > 0, centre.y > 0, centre.z > 0)
        part = octants.setdefault(key, Part())
        inward = -centre.normalized()
        depth = random.choice((0.0, 0.0, 0.14, 0.28))
        mat = random.choice(("Plate", "Plate", "Plate2"))
        for f in group:
            verts = [v.co.copy() for v in f.verts]
            outer = [centre + (v - centre) * 0.975 for v in verts]
            inner = [p + inward * depth for p in outer]
            t = bmesh.new()
            a = [t.verts.new(p) for p in outer]
            b = [t.verts.new(p) for p in inner]
            t.faces.new(b)
            for i in range(3):
                t.faces.new((a[i], a[(i + 1) % 3], b[(i + 1) % 3], b[i]))
            part._add(t, Matrix.Identity(4), mat)
    for edge in ico.edges:  # short light strips running part-way along a few joins
        if random.random() < 0.13:
            a, b = (v.co * 0.985 for v in edge.verts)
            start = random.uniform(0.0, 0.35)
            end = start + random.uniform(0.3, 0.62)
            seams.rod(a.lerp(b, start), a.lerp(b, end), 0.045, "Orange" if a.y > 0 else "Cyan", 5)
    ico.free()

    pole = Vector((0, 1, 0))
    for y in (-19.0, -9.0, 9.0, 19.0):  # broad dark bands with the distance to the end painted on them
        radius = math.sqrt(27.7 ** 2 - y * y)
        n = 56
        for i in range(n):
            a = TAU * (i + 0.5) / n
            at = Vector((math.cos(a) * radius, y, math.sin(a) * radius))
            frame = basis(at, pole)[0]
            seams.box((TAU * radius / n * 1.02, 4.2, 0.12), matrix=Matrix.Translation(at) @ frame, mat="Dark", bevel=0)
        for degrees in (-28, 28, 152, 208):  # on the side walls, upright, as painted there
            a = math.radians(degrees)
            at = Vector((math.cos(a) * radius, y, math.sin(a) * radius))
            numeral(seams, "10" if abs(y) > 15 else "20", at - at.normalized() * 0.1, Vector((0, 0, 1)), 2.9, "Paint")
            frame, x, z, inward = basis(at - at.normalized() * 0.12, Vector((0, 0, 1)))
            c = at - at.normalized() * 0.12
            seams.path([c - x * 3.1 - z * 1.9, c + x * 2.5 - z * 1.9, c + x * 3.1 - z * 1.3, c + x * 3.1 + z * 1.9,
                        c - x * 3.1 + z * 1.9, c - x * 3.1 - z * 1.9], 0.035, "Paint", seg=4)

    deco = Part()
    for i in range(14):  # dark framed pyramids standing on the wall
        d = Vector((random.gauss(0, 1), random.gauss(0, 0.6), random.gauss(0, 1))).normalized()
        frame, x, y, n = basis(d * 27.6, pole)
        size = random.uniform(1.6, 2.7)
        base = [d * 27.6 + (x * math.cos(TAU * k / 3) + y * math.sin(TAU * k / 3)) * size for k in range(3)]
        tip = d * 27.6 + n * size * 0.8
        t = bmesh.new()
        v = [t.verts.new(p) for p in base] + [t.verts.new(tip)]
        for k in range(3):
            t.faces.new((v[k], v[(k + 1) % 3], v[3]))
        t.faces.new((v[2], v[1], v[0]))
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        deco._add(t, Matrix.Identity(4), "Plate")
        for k in range(3):  # each face split into smaller triangles, as on the floating pyramids there
            a, b = base[k], base[(k + 1) % 3]
            mids = [(a + b) / 2, (b + tip) / 2, (tip + a) / 2]
            deco.path(mids + mids[:1], 0.022, "Orange" if d.y > 0 else "Cyan", seg=4)
        colour = "Orange" if d.y > 0 else "Cyan"
        deco.path(base + base[:1], 0.04, colour, seg=5)
        for k in range(3):
            deco.rod(base[k], tip, 0.04, colour, 5)

    for sign, colour, glow in ((1, "Orange", "Ember"), (-1, "Cyan", "Frost")):  # the ringed bay at each end
        axis = (0, -sign, 0)
        deco.cyl(6.6, 0.3, (0, sign * 27.8, 0), "Plate2", axis, seg=48)
        deco.torus(6.5, 0.7, (0, sign * 27.3, 0), "Plate", axis, seg=48, sides=8)  # thick stepped rims
        deco.torus(4.3, 0.55, (0, sign * 27.5, 0), "Plate", axis, seg=48, sides=8)
        deco.torus(3.45, 0.07, (0, sign * 27.35, 0), colour, axis, seg=64, sides=6)
        deco.cyl(2.9, 0.2, (0, sign * 27.6, 0), "Dark", axis, seg=48)
        deco.cyl(1.7, 0.2, (0, sign * 27.5, 0), glow, axis, seg=48)
        for k in range(8):  # heavy clamps bridging the two rims
            a = TAU * (k + 0.5) / 8
            out = Vector((math.cos(a), 0, math.sin(a)))
            deco.box((2.0, 0.7, 1.1), matrix=Matrix.Translation(out * 5.4 + Vector((0, sign * 27.3, 0))) @ Matrix.Rotation(-a, 4, "Y"), mat="Plate2", bevel=0.2)

    back = Part()
    t = bmesh.new()
    bmesh.ops.create_icosphere(t, subdivisions=4, radius=29.6)
    bmesh.ops.reverse_faces(t, faces=t.faces)
    back._add(t, Matrix.Identity(4), "Dark")
    root = Part().object("ArenaShell", scene, mats)
    back.object("ShellBacking", scene, mats, root, recalc=False)
    for i, part in enumerate(octants.values()):
        part.object(f"ShellOctant{i}", scene, mats, root)
    seams.object("ShellSeams", scene, mats, root)
    deco.object("ShellDecor", scene, mats, root)


def ring(scene, mats, radius, name):
    """Open truss, so it never walls off the view: two rails, zig-zag braces, short light strips."""
    p = Part()
    n = int(radius * 3)
    for i in range(n):
        a, b = TAU * i / n, TAU * (i + 1) / n
        mid = (a + b) / 2
        out = Vector((math.cos(mid), math.sin(mid), 0))
        length = 2 * radius * math.sin((b - a) / 2)
        frame = Matrix.Rotation(mid + math.pi / 2, 4, "Z")
        at = out * radius * math.cos((b - a) / 2)
        t = Vector((-out.y, out.x, 0))
        lean = 1 if i % 2 else -1
        p.rod(at - t * length * 0.5 + Vector((0, 0, -0.28 * lean)), at + t * length * 0.5 + Vector((0, 0, 0.28 * lean)), 0.03, "Slate", 6)
        for z in (-0.31, 0.31):
            p.box((length * 1.02, 0.11, 0.09), matrix=Matrix.Translation(at + Vector((0, 0, z))) @ frame, mat="Slate", bevel=0.02)
            if i % 4 == 1:
                p.box((length * 0.45, 0.02, 0.014), matrix=Matrix.Translation(at + out * 0.066 + Vector((0, 0, z))) @ frame, mat="Cyan", bevel=0)
                p.box((length * 0.45, 0.02, 0.014), matrix=Matrix.Translation(at - out * 0.066 + Vector((0, 0, z))) @ frame, mat="Cyan", bevel=0)
        if i % 6 == 0:  # orange grip block
            p.box((0.5, 0.3, 0.72), matrix=Matrix.Translation(at) @ frame, mat="Hazard", bevel=0.05)
    p.object(name, scene, mats)


def reactor(scene, mats):
    p = Part()
    n = 36
    for i in range(n):  # central column of tall narrow tiles
        a = TAU * i / n
        m = Matrix.Rotation(a, 4, "Z")
        for z, h in ((-1.55, 1.3), (0, 1.55), (1.55, 1.3)):
            p.box((0.30, 0.0001 + 0.27, h * 0.94), matrix=m @ Matrix.Translation((1.75, 0, z)) @ Matrix.Rotation(math.pi / 2, 4, "Z"),
                  mat="Alloy" if i % 3 else "Slate", bevel=0.03)
    p.cyl(1.68, 4.4, mat="Cyan", seg=36)  # glow seen through the tile gaps
    for z in (-0.78, 0.78):
        p.torus(1.95, 0.05, (0, 0, z), "Copper")
    coils = Part()
    for i in range(16):  # D-shaped coils: flat inner leg, round outer leg
        a = TAU * i / 16
        out = Vector((math.cos(a), math.sin(a), 0))
        pts = [out * 2.05 + Vector((0, 0, -2.6))]
        for k in range(13):
            th = -math.pi / 2 + math.pi * k / 12
            pts.append(out * (2.05 + 1.75 * math.cos(th)) + Vector((0, 0, 2.6 * math.sin(th))))
        pts.append(out * 2.05 + Vector((0, 0, -2.6)))
        coils.path(pts, 0.11, "Slate", seg=8)
        coils.sphere(0.13, out * 3.8, "Cyan", sub=1)
    for z, sign in ((-2.75, -1), (2.75, 1)):  # divertor rings of small tiles, plus caps
        for i in range(48):
            a = TAU * i / 48
            m = Matrix.Rotation(a, 4, "Z")
            p.box((0.55, 0.19, 0.16), matrix=m @ Matrix.Translation((1.9, 0, z)) @ Matrix.Rotation(sign * 0.45, 4, "Y"), mat="Dark" if i % 2 else "Alloy")
        p.cyl(1.7, 0.45, (0, 0, z + sign * 0.2), "Slate", r2=1.7 if sign < 0 else 1.0, seg=36)
        p.torus(1.3, 0.09, (0, 0, z + sign * 0.5), "Cyan")
    root = p.object("Reactor", scene, mats)
    coils.object("ReactorCoils", scene, mats, root)


def hardpoint(scene, mats):
    p = Part()
    p.cyl(0.62, 0.10, (0, 0, 0.05), "Dark", seg=36)
    p.torus(0.62, 0.07, (0, 0, 0.12), "White")
    p.torus(0.44, 0.04, (0, 0, 0.12), "Alloy")
    for i in range(18):
        a = TAU * i / 18
        p.cyl(0.022, 0.05, (0.53 * math.cos(a), 0.53 * math.sin(a), 0.12), "Alloy", seg=8)
    for i in range(3):  # inward-angled guide petals
        m = Matrix.Rotation(TAU * i / 3, 4, "Z")
        p.box((0.06, 0.22, 0.26), matrix=m @ Matrix.Translation((0.46, 0, 0.26)) @ Matrix.Rotation(-0.45, 4, "Y"), mat="White")
        p.box((0.14, 0.12, 0.09), matrix=m @ Matrix.Rotation(TAU / 6, 4, "Z") @ Matrix.Translation((0.60, 0, 0.15)), mat="Hazard")
    p.torus(0.30, 0.02, (0, 0, 0.11), "Cyan", sides=5)
    p.object("Hardpoint", scene, mats)


def repeater(scene, mats):
    base = Part()
    base.cyl(0.46, 0.22, (0, 0, 0.11), "Slate", seg=28, bevel=0.02)
    base.cyl(0.36, 0.20, (0, 0, 0.32), "White", seg=28, bevel=0.02)
    for i in range(10):
        a = TAU * i / 10
        base.box((0.06, 0.06, 0.12), (0.47 * math.cos(a), 0.47 * math.sin(a), 0.11), "Alloy", (0, 0, a))
    broot = base.object("Repeater", scene, mats)

    yaw = Part()  # trunnion arms
    for x in (-0.30, 0.30):
        yaw.box((0.08, 0.34, 0.46), (x, 0.04, 0.62), "White", bevel=0.03)
        yaw.rod((x, -0.12, 0.42), (x, 0.20, 0.82), 0.025)
        yaw.rod((x, 0.20, 0.42), (x, -0.12, 0.82), 0.025)
    yaw.box((0.66, 0.36, 0.08), (0, 0.04, 0.42), "Slate")
    yroot = yaw.object("Yaw", scene, mats, broot, (0, 0, 0.42))

    g = Part()
    piv = 0.72
    # tall radome: cylinder taller than the gun, rounded cap, sitting behind and above the barrels
    g.cyl(0.24, 0.78, (0, 0.06, piv + 0.52), "White", seg=28, bevel=0.02)
    g.sphere(0.24, (0, 0.06, piv + 0.91), "White", sub=4, scale=(1, 1, 0.85))
    g.torus(0.245, 0.016, (0, 0.06, piv + 0.20), "Alloy")
    g.box((0.16, 0.14, 0.20), (0.31, -0.02, piv + 0.42), "White", bevel=0.03)
    g.cyl(0.06, 0.08, (0.31, -0.12, piv + 0.42), "Dark", (0, 1, 0))
    g.box((0.40, 0.46, 0.20), (0, 0.02, piv), "Slate", bevel=0.04)
    for k in range(6):  # rotary barrels
        a = TAU * k / 6
        x, z = 0.055 * math.cos(a), 0.055 * math.sin(a)
        g.cyl(0.018, 0.82, (x, -0.60, piv + z), "Dark", (0, 1, 0), seg=8)
    for y in (-0.62, -0.99):
        g.torus(0.062, 0.02, (0, y, piv), "Alloy", (0, 1, 0), seg=18)
    g.cyl(0.10, 0.20, (0, -0.26, piv), "Alloy", (0, 1, 0))
    for k in range(9):  # ammunition belt
        t = k / 8
        g.box((0.09, 0.05, 0.035), (-0.24 - 0.05 * math.sin(t * math.pi), 0.0, piv - 0.34 + t * 0.34), "Gold", (0, t * 0.9, 0), 0.008)
    g.box((0.10, 0.05, 0.015), (0.0, -0.23, piv + 0.11), "Cyan")
    g.object("Pitch", scene, mats, yroot, (0, 0, piv))


def arc_pylon(scene, mats):
    p = Part()
    p.cyl(0.46, 0.16, (0, 0, 0.08), "Slate", seg=28, bevel=0.02)
    pts = []
    for i in range(121):  # flat spiral primary
        t = i / 120
        a = t * TAU * 4
        r = 0.16 + 0.26 * t
        pts.append((r * math.cos(a), r * math.sin(a), 0.20))
    p.path(pts, 0.016, "Copper", seg=6)
    p.cyl(0.11, 1.30, (0, 0, 0.85), "Copper", seg=20)  # column height ~6x diameter
    for i in range(24):
        p.torus(0.114, 0.008, (0, 0, 0.26 + i * 0.05), "Gold", seg=20, sides=4)
    p.torus(0.34, 0.11, (0, 0, 1.58), "Alloy", seg=36, sides=12)
    p.cyl(0.24, 0.05, (0, 0, 1.58), "Alloy", seg=28)
    p.sphere(0.07, (0, 0, 1.68), "Violet", sub=2)
    for i in range(3):
        a = TAU * i / 3
        p.rod((0.40 * math.cos(a), 0.40 * math.sin(a), 0.16), (0.13 * math.cos(a), 0.13 * math.sin(a), 0.55), 0.022, "White")
    p.object("ArcPylon", scene, mats)


def rail_lance(scene, mats):
    base = Part()
    base.cyl(0.44, 0.18, (0, 0, 0.09), "Slate", seg=24, bevel=0.02)
    base.cyl(0.16, 0.40, (0, 0, 0.38), "Alloy", r2=0.12)
    broot = base.object("RailLance", scene, mats)
    yaw = Part()
    for x in (-0.22, 0.22):
        yaw.box((0.07, 0.30, 0.34), (x, 0, 0.68), "White", bevel=0.03)
    yaw.box((0.50, 0.30, 0.08), (0, 0, 0.54), "Slate")
    yroot = yaw.object("Yaw", scene, mats, broot, (0, 0, 0.54))
    g = Part()
    z = 0.76
    for x in (-0.085, 0.085):
        g.box((0.09, 2.40, 0.24), (x, -0.65, z), "Alloy", bevel=0.01)
    g.box((0.08, 2.30, 0.04), (0, -0.65, z), "Cyan")
    for i in range(9):  # evenly spaced clamp frames
        y = 0.35 - i * 0.235
        g.box((0.31, 0.04, 0.31), (0, y - 0.1, z), "Slate" if i % 2 else "White", bevel=0.025)
    g.box((0.42, 0.55, 0.38), (0, 0.66, z), "Slate", bevel=0.06)  # breech block
    g.box((0.30, 0.12, 0.26), (0, 0.98, z), "Dark", bevel=0.03)
    for x in (-0.18, 0.18):
        g.rod((x, 0.9, z - 0.14), (x, 0.2, z - 0.17), 0.03, "Copper")
    g.object("Pitch", scene, mats, yroot, (0, 0, z))


def aegis(scene, mats):
    p = Part()
    p.cyl(0.55, 0.10, (0, 0, 0.05), "Slate", seg=32, bevel=0.015)
    p.torus(0.55, 0.03, (0, 0, 0.12), "Hazard")
    for i in range(8):
        a = TAU * i / 8
        p.rod((0.48 * math.cos(a), 0.48 * math.sin(a), 0.10), (0.30 * math.cos(a), 0.30 * math.sin(a), 0.46), 0.028, "White")
    p.cyl(0.36, 0.16, (0, 0, 0.50), "White", r2=0.46, seg=32)
    # shallow dome tiled with hexagons
    R, H = 0.46, 0.24
    hex_r = 0.072
    for q in range(-4, 5):
        for r in range(-4, 5):
            x, y = hex_r * 1.5 * q, hex_r * math.sqrt(3) * (r + q / 2)
            d = math.hypot(x, y)
            if d > R - hex_r * 0.7:
                continue
            h = 0.58 + H * (1 - (d / R) ** 2)
            normal = Vector((2 * H * x / R ** 2, 2 * H * y / R ** 2, 1)).normalized()
            p.cyl(hex_r * 0.93, 0.035, (x, y, h), "Cyan" if (q - r) % 5 == 0 else "Alloy", normal, seg=6)
    p.torus(0.47, 0.022, (0, 0, 0.59), "Cyan", sides=5)
    p.object("Aegis", scene, mats)


def siphon(scene, mats):
    p = Part()
    p.cyl(0.40, 0.14, (0, 0, 0.07), "Slate", seg=24, bevel=0.02)
    p.cyl(0.20, 0.22, (0, 0, 0.25), "Alloy")
    p.tube(0.38, 0.31, 0.48, (0, 0, 0.60), "White")
    p.cyl(0.34, 0.06, (0, 0, 0.38), "Dark", seg=32)
    p.tube(0.31, 0.29, 0.44, (0, 0, 0.61), "Dark")
    p.torus(0.35, 0.05, (0, 0, 0.85), "Alloy", sides=8)  # thick mouth rim
    for i in range(20):
        a = TAU * i / 20
        p.cyl(0.016, 0.016, (0.35 * math.cos(a), 0.35 * math.sin(a), 0.898), "Dark", seg=8)
    for i in range(3):  # three snare wires across the mouth
        a = TAU * i / 3
        b = a + TAU / 3
        p.rod((0.30 * math.cos(a), 0.30 * math.sin(a), 0.80 - i * 0.04), (0.30 * math.cos(b), 0.30 * math.sin(b), 0.80 - i * 0.04), 0.009, "Cyan", 6)
    for z in (0.46, 0.72):
        p.tube(0.392, 0.378, 0.07, (0, 0, z), "Gold")
    p.box((0.18, 0.16, 0.20), (0, -0.45, 0.62), "White", bevel=0.03)
    p.cyl(0.055, 0.06, (0, -0.54, 0.62), "Dark", (0, 1, 0))
    p.object("Siphon", scene, mats)


def seed_pod(scene, mats):
    p = Part()
    w, h = 0.11, 0.16
    p.box((w, w, h), mat="Slate", bevel=0.006)
    for x in (-w / 2, w / 2):
        for y in (-w / 2, w / 2):
            p.box((0.016, 0.016, h + 0.03), (x, y, 0), "Alloy", bevel=0.003)
    for side in range(4):
        m = Matrix.Rotation(side * math.pi / 2, 4, "Z")
        for cx in range(3):
            for cz in range(5):
                p.box((0.024, 0.004, 0.026), matrix=m @ Matrix.Translation(((cx - 1) * 0.027, w / 2 + 0.002, (cz - 2) * 0.029)), mat="Dark", bevel=0)
    p.box((0.05, 0.05, 0.006), (0, 0, h / 2 + 0.004), "Cyan")
    for x in (-0.03, 0.03):
        p.rod((x, 0, h / 2), (x * 2.6, 0, h / 2 + 0.07), 0.0025, "Alloy", 6)
    p.object("SeedPod", scene, mats)


def energy_cell(scene, mats):
    p = Part()
    R = 0.15
    for sign in (-1, 1):  # two shallow cones back to back
        p.cyl(R * 0.93, 0.030, (0, 0, sign * 0.015), "Orange", (0, 0, sign), r2=R * 0.42, seg=32)
        p.cyl(R * 0.30, 0.014, (0, 0, sign * 0.035), "Alloy", seg=24, bevel=0.004)
    p.torus(R * 0.94, 0.014, mat="Alloy", seg=40, sides=10)
    p.object("EnergyCell", scene, mats)


def flux(scene, mats):
    p = Part()
    R, r, h = 0.07, 0.033, 0.04
    t = bmesh.new()
    n = 24
    def pt(radius, i, z):
        a = TAU * i / n
        if radius == R:  # hexagonal outline
            a6 = (a % (TAU / 6)) - TAU / 12
            radius = R * math.cos(TAU / 12) / math.cos(a6)
        return t.verts.new((radius * math.cos(a), radius * math.sin(a), z))
    ob, ot = [pt(R, i, -h / 2) for i in range(n)], [pt(R, i, h / 2) for i in range(n)]
    ib, it = [pt(r, i, -h / 2) for i in range(n)], [pt(r, i, h / 2) for i in range(n)]
    for i in range(n):
        j = (i + 1) % n
        t.faces.new((ob[i], ob[j], ot[j], ot[i]))
        t.faces.new((ot[i], ot[j], it[j], it[i]))
        t.faces.new((it[i], it[j], ib[j], ib[i]))
        t.faces.new((ib[i], ib[j], ob[j], ob[i]))
    p._add(t, Matrix.Identity(4), "Alloy", 0.004)
    p.object("Flux", scene, mats)


def swarmer(scene, mats):
    p = Part()
    for sx in (-1, 1):
        for sy in (-1, 1):
            c = Vector((sx * 0.20, sy * 0.20, 0))
            p.torus(0.17, 0.028, c, "Dark", seg=28, sides=8)
            p.rod((0, 0, 0), c, 0.022, "Slate")
            p.cyl(0.032, 0.06, c, "Alloy", seg=10)
            for k in range(3):
                a = TAU * k / 3 + sx
                p.box((0.15, 0.028, 0.006), matrix=Matrix.Translation(c + Vector((0, 0, 0.03))) @ Matrix.Rotation(a, 4, "Z") @ Matrix.Translation((0.072, 0, 0)), mat="Slate", bevel=0.002)
    p.box((0.16, 0.22, 0.09), (0, 0, 0.02), "Slate", bevel=0.03)
    p.box((0.11, 0.15, 0.04), (0, 0.02, 0.085), "Dark", bevel=0.012)
    p.box((0.085, 0.06, 0.065), (0, -0.14, 0.04), "Dark", (-0.4, 0, 0), 0.012)
    p.cyl(0.028, 0.02, (0, -0.175, 0.055), "Red", (0, 1, -0.4), seg=16)
    p.box((0.05, 0.02, 0.012), (0, 0.115, 0.03), "Red")
    p.object("Swarmer", scene, mats)


def leech(scene, mats):
    p = Part()
    p.sphere(0.24, (0, 0.06, 0.09), "Dark", sub=3, scale=(0.85, 1.15, 0.40))  # teardrop abdomen
    p.sphere(0.15, (0, -0.12, 0.13), "Slate", sub=2, scale=(0.85, 0.85, 0.42))  # scutum plate
    p.box((0.10, 0.09, 0.06), (0, -0.27, 0.08), "Slate", bevel=0.015)
    for s in (-1, 1):
        p.path([(s * 0.03, -0.30, 0.08), (s * 0.05, -0.38, 0.07), (s * 0.012, -0.43, 0.05)], 0.012, "Alloy", seg=6)
        p.sphere(0.022, (s * 0.06, -0.24, 0.12), "Red", sub=1)
        for k, ang in enumerate((-55, -20, 18, 55)):  # four legs a side, splayed front to back
            a = math.radians(ang)
            d = Vector((s * math.cos(a), math.sin(a), 0))
            root = Vector((s * 0.12, -0.14 + k * 0.085, 0.08))
            knee = root + d * 0.17 + Vector((0, 0, 0.11))
            shin = knee + d * 0.13 + Vector((0, 0, -0.09))
            foot = shin + d * 0.08 + Vector((0, 0, -0.10))
            p.rod(root, knee, 0.022, "Slate", 8, 0.017)
            p.rod(knee, shin, 0.017, "Alloy", 8, 0.012)
            p.rod(shin, foot, 0.012, "Alloy", 8, 0.003)
            p.sphere(0.024, knee, "Dark", sub=1)
    p.torus(0.10, 0.008, (0, 0.10, 0.175), "Red", seg=20, sides=4)
    p.object("Leech", scene, mats)


def breacher(scene, mats):
    p = Part()
    # low angular hull with sloped glacis
    t = bmesh.new()
    profile = [(-0.95, -0.18), (-0.70, -0.32), (0.85, -0.32), (0.95, 0.05), (0.75, 0.24), (-0.35, 0.24), (-0.95, 0.0)]
    left = [t.verts.new((-0.55, y, z)) for y, z in profile]
    right = [t.verts.new((0.55, y, z)) for y, z in profile]
    t.faces.new(left)
    t.faces.new(right)
    for i in range(len(profile)):
        j = (i + 1) % len(profile)
        t.faces.new((left[i], left[j], right[j], right[i]))
    bmesh.ops.recalc_face_normals(t, faces=t.faces)
    bmesh.ops.bevel(t, geom=t.edges[:], offset=0.03, segments=1, affect="EDGES", profile=0.5)
    p._add(t, Matrix.Identity(4), "Slate")
    for s in (-1, 1):
        for k in range(5):  # side skirt plates
            p.box((0.08, 0.34, 0.30), (s * 0.63, -0.66 + k * 0.36, -0.17), "Dark", bevel=0.025)
        for k in range(4):  # thrusters where the wheels would be
            p.cyl(0.11, 0.10, (s * 0.68, -0.55 + k * 0.38, -0.34), "Alloy", (s, 0, -0.6), r2=0.07, seg=14)
            p.cyl(0.06, 0.02, (s * 0.73, -0.55 + k * 0.38, -0.37), "Red", (s, 0, -0.6), seg=14)
    p.box((0.46, 0.50, 0.18), (0, 0.18, 0.34), "Slate", bevel=0.05)  # remote turret
    for x in (-0.07, 0.07):
        p.cyl(0.03, 0.55, (x, -0.28, 0.35), "Dark", (0, 1, 0), seg=10)
    p.rod((0.34, 0.6, 0.22), (0.34, 0.6, 0.75), 0.022, "Alloy")
    p.box((0.14, 0.09, 0.10), (0.34, 0.6, 0.80), "Dark")
    p.box((0.10, 0.012, 0.035), (0.34, 0.551, 0.80), "Red", bevel=0)
    root = p.object("Breacher", scene, mats)
    sh = Part()  # front shield, its own object so it can be cracked off
    for x, tilt in ((-0.62, -0.42), (0, 0), (0.62, 0.42)):
        y = -1.24 + abs(x) * 0.22
        sh.box((0.60, 0.07, 1.05), (x, y, 0), "Alloy", (0, 0, tilt), 0.025)
        sh.box((0.46, 0.02, 0.06), (x, y - 0.05, 0.40), "Red", (0, 0, tilt))
        sh.box((0.46, 0.02, 0.06), (x, y - 0.05, -0.40), "Red", (0, 0, tilt))
    sh.object("Shield", scene, mats, root)


def disruptor(scene, mats):
    p = Part()
    p.sphere(0.42, mat="Slate", sub=4)
    p.torus(0.425, 0.030, mat="Alloy", seg=40)  # seam flange
    for i in range(24):
        a = TAU * i / 24
        p.sphere(0.018, (0.45 * math.cos(a), 0.45 * math.sin(a), 0), "Alloy", sub=1)
    horns = [(0, 0, 1)] + [(math.cos(TAU * i / 5), math.sin(TAU * i / 5), 0.75) for i in range(5)] + [(math.cos(TAU * i / 4), math.sin(TAU * i / 4), -0.75) for i in range(4)]
    for d in horns:
        d = Vector(d).normalized()
        p.cyl(0.065, 0.07, d * 0.43, "Alloy", d, seg=12)
        p.cyl(0.038, 0.16, d * 0.53, "Dark", d, r2=0.022, seg=10)
        p.sphere(0.030, d * 0.62, "Red", sub=1)
    p.torus(0.06, 0.014, (0, 0, -0.47), "Alloy", (1, 0, 0), seg=16, sides=6)  # lifting eye
    p.torus(0.34, 0.012, (0, 0, 0.255), "Violet", seg=36, sides=5)
    p.object("Disruptor", scene, mats)


def hijacker(scene, mats):
    p = Part()
    for z, r, mat in ((0.0, 0.48, "Slate"), (0.17, 0.40, "Dark")):  # two octagonal decks
        p.cyl(r, 0.07, (0, 0, z), mat, seg=8, bevel=0.012)
    for i in range(4):
        a = TAU * i / 4 + TAU / 8
        p.rod((0.3 * math.cos(a), 0.3 * math.sin(a), 0.03), (0.3 * math.cos(a), 0.3 * math.sin(a), 0.15), 0.025)
    p.cyl(0.14, 0.11, (0, 0, 0.26), "Dark", seg=20, bevel=0.012)  # sensor puck
    p.torus(0.142, 0.012, (0, 0, 0.27), "Red", sides=5)
    p.sphere(0.05, (0, -0.47, 0.03), "Red", sub=2)
    for s in (-1, 1):
        for ang in (-48, 0, 48):
            a = math.radians(ang)
            d = Vector((s * math.cos(a), math.sin(a), 0))
            hip = d * 0.46
            knee = hip + d * 0.34 + Vector((0, 0, 0.32))
            ankle = knee + d * 0.30 + Vector((0, 0, -0.34))
            foot = ankle + d * 0.08 + Vector((0, 0, -0.34))
            for joint in (hip, knee, ankle):  # servo blocks at each joint
                p.box((0.13, 0.11, 0.11), joint, "Dark", (0, 0, a * s), 0.02)
            p.rod(hip, knee, 0.042, "Alloy", 8, 0.038)
            p.rod(knee, ankle, 0.038, "Slate", 8, 0.032)
            p.rod(ankle, foot, 0.030, "Alloy", 8, 0.004)
    p.object("Hijacker", scene, mats)


def glove(scene, mats, side, name):
    """side = 1 right, -1 left. Origin is the grip centre, fingers point forward (-Y)."""
    p = Part()
    p.sphere(0.05, (0, 0.035, 0), "White", sub=3, scale=(0.95, 1.05, 0.55))  # padded palm
    for i in range(4):
        x = side * (-0.033 + i * 0.022)
        length = (0.95, 1.05, 1.0, 0.82)[i]
        pts = [Vector((x, 0.0, 0.006)), Vector((x, -0.033 * length, 0.004)), Vector((x, -0.058 * length, -0.008)), Vector((x, -0.075 * length, -0.024))]
        for k, (a, b) in enumerate(zip(pts, pts[1:])):
            p.rod(a, b, 0.0115 - k * 0.0006, "White", 10)
            p.torus(0.0115 - k * 0.0006, 0.0025, a, "Alloy" if k == 0 else "White", b - a, seg=10, sides=4)
        p.sphere(0.0105, pts[-1], "Rubber", sub=2)
    thumb = [Vector((-side * 0.038, 0.04, -0.004)), Vector((-side * 0.064, 0.012, -0.012)), Vector((-side * 0.070, -0.018, -0.026))]
    p.rod(thumb[0], thumb[1], 0.0165, "White", 10)
    p.rod(thumb[1], thumb[2], 0.0135, "White", 10)
    p.sphere(0.0135, thumb[2], "Rubber", sub=2)
    p.cyl(0.040, 0.06, (0, 0.10, 0), "White", (0, 1, 0), seg=24)
    p.torus(0.046, 0.011, (0, 0.135, 0), "Alloy", (0, 1, 0), seg=28)  # wrist bearing ring
    p.torus(0.047, 0.0025, (0, 0.152, 0), "Cyan", (0, 1, 0), seg=28, sides=4)
    p.cyl(0.040, 0.075, (0, 0.185, 0), "White", (0, 1, 0), seg=24, r2=0.046)
    p.box((0.042, 0.042, 0.010), (0, 0.04, 0.030), "Slate", bevel=0.003)
    p.box((0.022, 0.022, 0.004), (0, 0.04, 0.037), "Cyan", bevel=0)
    p.object(name, scene, mats)


def lever(scene, mats):
    p = Part()
    p.box((0.22, 0.34, 0.07), (0, 0, 0.035), "Slate", bevel=0.015)
    for s in (-0.055, 0.055):  # notched quadrant plates
        p.path([(s, 0.17 * math.cos(math.pi * k / 12), 0.06 + 0.17 * math.sin(math.pi * k / 12)) for k in range(13)], 0.012, "Alloy", seg=6)
        for k in range(1, 12, 2):
            p.box((0.02, 0.016, 0.03), (s, 0.17 * math.cos(math.pi * k / 12), 0.06 + 0.17 * math.sin(math.pi * k / 12)), "Dark", (math.pi * k / 12 - math.pi / 2, 0, 0), 0.003)
    root = p.object("Lever", scene, mats)
    h = Part()
    h.box((0.045, 0.022, 0.62), (0, 0, 0.37), "Hazard", bevel=0.006)
    h.cyl(0.026, 0.15, (0, 0, 0.74), "Rubber", seg=14, bevel=0.004)
    h.box((0.016, 0.014, 0.17), (0, -0.042, 0.70), "Alloy", bevel=0.004)  # trigger handle alongside
    h.rod((0, -0.04, 0.62), (0, -0.01, 0.56), 0.006)
    h.cyl(0.04, 0.09, (0, 0, 0.07), "Alloy", (1, 0, 0))
    h.object("Handle", scene, mats, root, (0, 0, 0.07))


def handrail(scene, mats):
    p = Part()
    for x in (-0.34, 0.34):
        p.cyl(0.022, 0.11, (x, 0, 0.055), "Alloy", seg=12)
        p.cyl(0.04, 0.012, (x, 0, 0.006), "Alloy", seg=12)
    t = Part()
    t.cyl(0.024, 0.80, (0, 0, 0.12), "Hazard", (1, 0, 0), seg=14, bevel=0.006)
    bmesh.ops.scale(t.bm, vec=(1, 1.45, 0.85), space=Matrix.Translation((0, 0, -0.12)), verts=t.bm.verts)  # flat-oval tube
    me = bpy.data.meshes.new("CZ_tmp")
    t.bm.to_mesh(me)
    p.bm.from_mesh(me)
    bpy.data.meshes.remove(me)
    p.object("Handrail", scene, mats)


def bake_ao(scene, rays=20, reach=0.7):
    """Cavity occlusion into vertex colours, so rotating parts keep their depth at any angle."""
    random.seed(1)
    dirs = []
    while len(dirs) < rays:
        d = Vector((random.uniform(-1, 1), random.uniform(-1, 1), random.uniform(-1, 1)))
        if 0.05 < d.length <= 1:
            dirs.append(d.normalized())
    for ob in scene.collection.objects:
        me = ob.data
        bvh = BVHTree.FromPolygons([v.co for v in me.vertices], [p.vertices for p in me.polygons])
        colours = me.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
        cache = {}
        for poly in me.polygons:
            n = poly.normal
            for li in poly.loop_indices:
                co = me.vertices[me.loops[li].vertex_index].co
                start = co.lerp(poly.center, 0.04) + n * 0.004
                key = (me.loops[li].vertex_index, round(n.x, 1), round(n.y, 1), round(n.z, 1))
                if key not in cache:
                    hits = sum(1 for d in dirs if bvh.ray_cast(start, d if d.dot(n) > 0 else -d, reach)[0] is not None)
                    cache[key] = 1 - hits / rays
                a = cache[key]
                colours.data[li].color = (a, a, a, 1)


def build():
    scene = clean()
    mats = make_materials()
    arena_shell(scene, mats)
    for radius, name in ((10, "RingInner"), (18, "RingMid"), (22, "RingOuter")):
        ring(scene, mats, radius, name)
    for fn in (reactor, hardpoint, repeater, arc_pylon, rail_lance, aegis, siphon, seed_pod, energy_cell, flux,
               swarmer, leech, breacher, disruptor, hijacker, lever, handrail):
        fn(scene, mats)
    glove(scene, mats, 1, "GloveRight")
    glove(scene, mats, -1, "GloveLeft")
    bake_ao(scene)
    bpy.data.libraries.write(OUT, {scene}, fake_user=True)
    tris = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in scene.collection.objects}
    return tris


result = build()
print(len(result), "objects;", sum(result.values()), "tris")
print({k: v for k, v in result.items() if v > 3000})
