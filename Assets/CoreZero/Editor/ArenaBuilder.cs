using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CoreZero.EditorTools
{
    /// <summary>Generates the defense arena from the Blender models. Re-run to rebuild; hand edits are lost.</summary>
    public static class ArenaBuilder
    {
        public const string ScenePath = "Assets/CoreZero/Scenes/Arena.unity";
        const string Models = "Assets/CoreZero/Art/Models", Generated = "Assets/CoreZero/Generated", Meshes = Generated + "/ArenaMeshes.asset";

        // Mirrors PALETTE in ArtSource/build_models.py: colour (sRGB), metallic, roughness, emission.
        static readonly (string name, string colour, float metallic, float roughness, float emission)[] Palette =
        {
            ("Dark", "#161A23", 0.1f, 0.72f, 0f), ("Slate", "#2A3344", 0.45f, 0.5f, 0f), ("Alloy", "#959CA5", 0.9f, 0.32f, 0f),
            ("White", "#CFD3D6", 0.1f, 0.45f, 0f), ("Rubber", "#34373A", 0f, 0.85f, 0f), ("Copper", "#C4763F", 0.9f, 0.35f, 0f),
            ("Gold", "#DBAD45", 1f, 0.3f, 0f), ("Hazard", "#E07F00", 0.2f, 0.5f, 0f), ("Cyan", "#6FDDE6", 0f, 0.4f, 1.6f),
            ("Orange", "#FF7A00", 0f, 0.4f, 1.6f), ("Red", "#FF294A", 0f, 0.4f, 1.6f), ("Violet", "#8A55FF", 0f, 0.4f, 1.6f),
            ("Plate", "#596063", 0.3f, 0.55f, 0f), ("Plate2", "#3B4144", 0.3f, 0.6f, 0f), ("Trim", "#8B9092", 0.6f, 0.4f, 0f),
            ("Steel", "#27455C", 0.4f, 0.45f, 0f), ("Lamp", "#EAF4F6", 0f, 0.4f, 1.3f),
        };

        static readonly Dictionary<Mesh, Mesh> baked = new Dictionary<Mesh, Mesh>();
        static Material hull;

        [MenuItem("CoreZero/Rebuild Defense Arena")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(Meshes); // fully regenerated below
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<BakedMeshes>(), Meshes);
            baked.Clear();
            var maps = SurfaceMaps.Build();
            hull = Material("Hull", "CoreZero/Hull");
            var gloves = Material("Gloves", "CoreZero/Hull");
            foreach (var material in new[] { hull, gloves })
            {
                material.SetTexture("_Maps", maps);
                material.SetTexture("_Env", null);
                material.SetFloat("_EnvStrength", 0f); // the reflection is baked from the scene below
            }
            gloves.renderQueue = 4100;
            var soft = Material("Soft", "CoreZero/Glow");
            soft.SetFloat("_Round", 1f);
            var glow = Material("Glow", "CoreZero/Glow");

            var sun = new GameObject("Key Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.None;
            sun.intensity = 0.8f;
            sun.color = new Color(0.9f, 0.95f, 1f);
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.4f, 0.45f, 0.55f);

            var shell = new GameObject("Shell").AddComponent<Surface>();
            shell.shape = Surface.Shape.InsideSphere;
            shell.radius = Balance.ShellRadius;
            Model("ArenaShell", shell.transform);

            var core = new GameObject("Reactor Core").AddComponent<Surface>();
            core.shape = Surface.Shape.Sphere;
            core.radius = Balance.CoreRadius;
            Model("Reactor", core.transform);

            var ringData = new[]
            {
                ("Inner Ring", "RingInner", 10f, 7f, new Vector3(0.25f, 1f, 0f)),
                ("Mid Ring", "RingMid", 18f, 5f, new Vector3(0f, 1f, 0.3f)),
                ("Outer Ring", "RingOuter", 22f, 3.5f, new Vector3(1f, 0.5f, 0.2f)),
            };
            var rings = new Surface[ringData.Length];
            for (int i = 0; i < rings.Length; i++)
            {
                var (name, model, radius, speed, axis) = ringData[i];
                var ring = new GameObject(name).AddComponent<Surface>();
                ring.shape = Surface.Shape.Ring;
                ring.radius = radius;
                ring.tubeRadius = 0.4f;
                ring.spinSpeed = speed;
                ring.spinAxis = axis;
                if (i == 2) ring.transform.rotation = Quaternion.Euler(0f, 0f, 55f);
                Model(model, ring.transform);
                rings[i] = ring;
            }

            // Sockets come from the simulation so art and logic cannot disagree.
            var layout = new Sim(rings, 1);
            for (int i = 0; i < layout.Sockets.Length; i++)
            {
                var socket = layout.Sockets[i];
                var point = Model("Hardpoint", rings[socket.Ring].transform);
                point.transform.localPosition = socket.Local - socket.LocalUp * 0.05f;
                point.transform.localRotation = Quaternion.FromToRotation(Vector3.up, socket.LocalUp);
            }

            for (int i = 0; i < rings.Length; i++) Merge(rings[i].transform, "Ring" + i);

            var levers = new Transform[rings.Length];
            for (int i = 0; i < rings.Length; i++)
            {
                var lever = Model("Lever", rings[i].transform);
                float a = -90f * Mathf.Deg2Rad + 0.12f;
                lever.transform.localPosition = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * rings[i].radius + Vector3.up * 0.34f;
                lever.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                levers[i] = lever.transform;
            }

            // Grab rails around the outer shell.
            for (int i = 0; i < 24; i++)
            {
                var direction = Quaternion.Euler((i % 3 - 1) * 34f, i * 45f + (i % 3) * 15f, 0f) * Vector3.forward;
                var rail = Model("Handrail", shell.transform);
                rail.transform.position = direction * (Balance.ShellRadius - 0.5f);
                rail.transform.rotation = Quaternion.FromToRotation(Vector3.up, -direction);
            }

            var cells = new EnergyCell[4];
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = new GameObject("Energy Cell " + i).AddComponent<EnergyCell>();
                Model("EnergyCell", cell.transform);
                cell.transform.position = Quaternion.Euler(0f, i * 90f + 180f, 0f) * new Vector3(0f, 0.3f, 1f).normalized * (Balance.CoreRadius + 0.6f);
                cells[i] = cell;
            }
            cells[0].transform.position = new Vector3(0.45f, -0.25f, -18.75f); // one within reach at the start

            // Player, just outside the mid ring, looking at the core.
            var rig = new GameObject("Player").AddComponent<PlayerRig>();
            rig.transform.position = new Vector3(0f, 0f, -18.75f - 0.7f);
            var camera = new GameObject("Head").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.SetParent(rig.transform, false);
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 100f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.gameObject.AddComponent<AudioListener>();
            var pose = camera.gameObject.AddComponent<TrackedPoseDriver>();
            pose.positionInput = new InputActionProperty(new InputAction("position", binding: "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
            pose.rotationInput = new InputActionProperty(new InputAction("rotation", binding: "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
            rig.head = camera.transform;
            for (int i = 0; i < 2; i++)
            {
                var hand = new GameObject(i == 0 ? "Left Hand" : "Right Hand").transform;
                hand.SetParent(rig.transform, false);
                // Gloves draw after the menus, so a hand is never hidden behind a panel.
                foreach (var renderer in Model(i == 0 ? "GloveLeft" : "GloveRight", hand).GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.sharedMaterial = gloves;
                    renderer.sortingOrder = 10;
                }
                rig.handVisuals[i] = hand;
            }

            var hud = rig.gameObject.AddComponent<ComfortHud>();
            hud.player = rig;
            hud.vignette = GymBuilder.BuildVignette(camera.transform);
            hud.readout = GymBuilder.BuildReadout(camera.transform);
            hud.readout.transform.localPosition += Vector3.down * 0.22f; // clear of the build palette

            var templates = new GameObject("Templates").transform;
            GameObject Template(string name)
            {
                var go = Model(name, templates);
                go.SetActive(false);
                return go;
            }

            var match = new GameObject("Match").AddComponent<Match>();
            var view = new GameObject("View").AddComponent<DefenseView>();
            var defense = match.gameObject.AddComponent<Defense>();
            // In TurretKind and EnemyKind order.
            view.turretModels = new[] { "Repeater", "ArcPylon", "RailLance", "Aegis", "Siphon", "Mortar", "Laser", "Missile", "Flak", "MineLayer", "Pulse", "DroneBay" }.Select(Template).ToArray();
            view.bandModel = Template("CoreBand");
            view.droneModel = Template("Drone");
            view.mineModel = Template("Mine");
            view.enemyModels = new[] { "Swarmer", "Leech", "Breacher", "Disruptor", "Hijacker", "Dart", "Splitter", "Carrier", "Mender", "Bomber", "Warden", "Phantom" }.Select(Template).ToArray();
            view.fluxModel = Template("Flux");
            view.podModel = Template("SeedPod");
            view.levers = levers;
            view.glow = glow;
            view.soft = soft;
            view.leftHand = rig.handVisuals[0];
            view.head = camera.transform;

            defense.match = match;
            defense.player = rig;
            defense.view = view;
            defense.rings = rings;
            defense.levers = levers;
            defense.cells = cells;
            match.player = rig;
            match.defense = defense;
            match.surfaces = new[] { shell, core }.Concat(rings).ToArray();
            match.cells = cells;

            BuildReflection(new[] { hull, gloves }, core.gameObject, templates.gameObject);
            BuildBloom();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("CoreZero arena rebuilt.");
        }

        /// <summary>
        /// The station's lamps and plates, baked into a prefiltered cubemap the hull reflects. The reactor
        /// stays out: the shader draws it live so it follows the alarm colour.
        /// </summary>
        static void BuildReflection(Material[] materials, GameObject core, GameObject templates)
        {
            const string path = Generated + "/Station.exr";
            var probe = new GameObject("Probe").AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Custom;
            probe.resolution = 128;
            probe.size = Vector3.one * 100f;
            probe.hdr = true;
            probe.cullingMask = ~0;
            core.SetActive(false);
            var statics = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            foreach (var renderer in statics) GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, StaticEditorFlags.ReflectionProbeStatic);
            AssetDatabase.DeleteAsset(path);
            bool baked = Lightmapping.BakeReflectionProbe(probe, path);
            foreach (var renderer in statics) GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, 0);
            core.SetActive(true);
            Object.DestroyImmediate(probe.gameObject);
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
            if (!baked || cube == null) throw new System.InvalidOperationException("Reflection bake failed.");
            foreach (var material in materials)
            {
                material.SetTexture("_Env", cube);
                material.SetFloat("_EnvStrength", 1f);
                EditorUtility.SetDirty(material);
            }
        }

        static GameObject Model(string name, Transform parent)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/{name}.fbx");
            if (asset == null) throw new System.IO.FileNotFoundException($"Model {name}.fbx is missing; run ArtSource/render_export.py.");
            var go = (GameObject)Object.Instantiate(asset, parent, false);
            go.name = name;
            foreach (var filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var source = filter.sharedMesh;
                if (!baked.TryGetValue(source, out var mesh))
                    baked[source] = mesh = Bake($"{name}_{filter.name}", name == "Reactor", new[] { (filter, Matrix4x4.identity) });
                Assign(filter, mesh, filter.GetComponent<MeshRenderer>());
            }
            // Blender's FBX export leaves a grandchild's transform in Blender axes: barrels hung below their mounts.
            var yaw = go.transform.Find("Yaw");
            var pitch = yaw != null ? yaw.Find("Pitch") : null;
            if (pitch != null)
            {
                pitch.localPosition = new Vector3(0f, pitch.localPosition.z - yaw.localPosition.y, 0f);
                pitch.localRotation = Quaternion.identity;
            }
            return go;
        }

        /// <summary>Fold everything that moves as one under root into a single mesh: one draw call.</summary>
        static void Merge(Transform root, string name)
        {
            var parts = root.GetComponentsInChildren<MeshFilter>()
                .Select(f => (f, root.worldToLocalMatrix * f.transform.localToWorldMatrix)).ToArray();
            var mesh = Bake(name, false, parts, rebake: true);
            var objects = root.Cast<Transform>().Select(t => t.gameObject).ToArray();
            foreach (var child in objects) Object.DestroyImmediate(child);
            Assign(root.gameObject.AddComponent<MeshFilter>(), mesh, root.gameObject.AddComponent<MeshRenderer>());
        }

        static void Assign(MeshFilter filter, Mesh mesh, MeshRenderer renderer)
        {
            filter.sharedMesh = mesh;
            renderer.sharedMaterials = new[] { hull };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>Write each material's look into the vertices, so one material serves every model.</summary>
        static Mesh Bake(string name, bool reactor, (MeshFilter filter, Matrix4x4 matrix)[] parts, bool rebake = false)
        {
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var colours = new List<Color>();
            var surfaces = new List<Vector3>(); // metallic, roughness, texture layer
            var emissions = new List<Vector4>();
            var triangles = new List<int>();
            foreach (var (filter, matrix) in parts)
            {
                var source = filter.sharedMesh;
                var vertices = source.vertices;
                var sourceNormals = source.normals;
                if (rebake) // already baked: copy straight through
                {
                    var c = source.colors;
                    var m = new List<Vector3>();
                    source.GetUVs(0, m);
                    var e = new List<Vector4>();
                    source.GetUVs(1, e);
                    int offset = positions.Count;
                    for (int v = 0; v < vertices.Length; v++)
                    {
                        positions.Add(matrix.MultiplyPoint3x4(vertices[v]));
                        normals.Add(matrix.MultiplyVector(sourceNormals[v]).normalized);
                        colours.Add(c[v]);
                        surfaces.Add(m[v]);
                        emissions.Add(e[v]);
                    }
                    foreach (int index in source.triangles) triangles.Add(offset + index);
                    continue;
                }
                var occlusion = source.colors;
                var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
                for (int sub = 0; sub < source.subMeshCount; sub++)
                {
                    string key = materials[sub].name.Replace("CZ_", "");
                    var look = Palette.FirstOrDefault(p => p.name == key);
                    if (look.name == null) look = Palette[1];
                    ColorUtility.TryParseHtmlString(look.colour, out var colour);
                    colour = colour.linear;
                    var map = new Dictionary<int, int>();
                    foreach (int old in source.GetTriangles(sub))
                    {
                        if (!map.TryGetValue(old, out int index))
                        {
                            map[old] = index = positions.Count;
                            positions.Add(matrix.MultiplyPoint3x4(vertices[old]));
                            normals.Add(matrix.MultiplyVector(sourceNormals[old]).normalized);
                            colours.Add(new Color(colour.r, colour.g, colour.b, occlusion.Length > 0 ? occlusion[old].r : 1f));
                            int layer = look.name == "Rubber" || look.name == "Dark" ? 3 : look.name == "Alloy" || look.name == "Gold" || look.name == "Copper" ? 1
                                : look.name == "Plate2" ? 2 : 0;
                            surfaces.Add(new Vector3(look.metallic, look.roughness, layer));
                            Vector4 glow = (Vector4)(colour * look.emission);
                            glow.w = reactor && look.name == "Cyan" ? 1f : 0f;
                            emissions.Add(glow);
                        }
                        triangles.Add(index);
                    }
                }
            }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetColors(colours);
            mesh.SetUVs(0, surfaces);
            mesh.SetUVs(1, emissions);
            mesh.SetTriangles(triangles, 0);
            AssetDatabase.AddObjectToAsset(mesh, Meshes);
            return mesh;
        }

        static Material Material(string name, string shader)
        {
            string path = $"{Generated}/CZ_{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) AssetDatabase.CreateAsset(material = new Material(Shader.Find(shader)), path);
            material.shader = Shader.Find(shader);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>HDR bloom for PCVR. ProjectSetup strips post-processing from the Quest renderer.</summary>
        static void BuildBloom()
        {
            const string path = Generated + "/Bloom.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
                var bloom = profile.Add<Bloom>(true);
                bloom.threshold.Override(1.15f);
                bloom.intensity.Override(0.6f);
                bloom.scatter.Override(0.55f);
                AssetDatabase.AddObjectToAsset(bloom, profile);
            }
            var volume = new GameObject("Bloom").AddComponent<Volume>();
            volume.sharedProfile = profile;
            Camera.main.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }
    }
}
