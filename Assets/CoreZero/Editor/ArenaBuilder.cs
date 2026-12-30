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
        const string Models = "Assets/CoreZero/Art/Models", Generated = "Assets/CoreZero/Generated";

        // Mirrors PALETTE in ArtSource/build_models.py: colour (sRGB), metallic, roughness, emission.
        static readonly (string name, string colour, float metallic, float roughness, float emission)[] Palette =
        {
            ("Dark", "#161A23", 0.1f, 0.72f, 0f), ("Slate", "#2A3344", 0.45f, 0.5f, 0f), ("Alloy", "#959CA5", 0.9f, 0.32f, 0f),
            ("White", "#CFD3D6", 0.1f, 0.45f, 0f), ("Rubber", "#34373A", 0f, 0.85f, 0f), ("Copper", "#C4763F", 0.9f, 0.35f, 0f),
            ("Gold", "#DBAD45", 1f, 0.3f, 0f), ("Hazard", "#E07F00", 0.2f, 0.5f, 0f), ("Cyan", "#00E5FF", 0f, 0.4f, 1.6f),
            ("Orange", "#FF7A00", 0f, 0.4f, 1.6f), ("Red", "#FF294A", 0f, 0.4f, 1.6f), ("Violet", "#8A55FF", 0f, 0.4f, 1.6f),
        };

        static Dictionary<string, Material> materials;

        [MenuItem("CoreZero/Rebuild Defense Arena")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            materials = BuildMaterials();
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
            var reactor = Model("Reactor", core.transform);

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
            var hardpoints = new Transform[layout.Sockets.Length];
            for (int i = 0; i < hardpoints.Length; i++)
            {
                var socket = layout.Sockets[i];
                var point = Model("Hardpoint", rings[socket.Ring].transform);
                point.transform.localPosition = socket.Local - socket.LocalUp * 0.05f;
                point.transform.localRotation = Quaternion.FromToRotation(Vector3.up, socket.LocalUp);
                hardpoints[i] = point.transform;
            }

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
                rail.transform.position = direction * (Balance.ShellRadius - 0.14f);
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
                Model(i == 0 ? "GloveLeft" : "GloveRight", hand);
                rig.handVisuals[i] = hand;
            }

            var hud = rig.gameObject.AddComponent<ComfortHud>();
            hud.player = rig;
            hud.vignette = GymBuilder.BuildVignette(camera.transform);
            hud.readout = GymBuilder.BuildReadout(camera.transform);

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
            view.turretModels = new[] { "Repeater", "ArcPylon", "RailLance", "Aegis", "Siphon" }.Select(Template).ToArray();
            view.enemyModels = new[] { "Swarmer", "Leech", "Breacher", "Disruptor", "Hijacker" }.Select(Template).ToArray();
            view.fluxModel = Template("Flux");
            view.podModel = Template("SeedPod");
            view.hardpoints = hardpoints;
            view.levers = levers;
            view.glow = glow;
            view.leftHand = rig.handVisuals[0];
            view.head = camera.transform;
            view.core = reactor.GetComponentsInChildren<Renderer>().First();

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

            BuildBloom();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("CoreZero arena rebuilt.");
        }

        static GameObject Model(string name, Transform parent)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/{name}.fbx");
            if (asset == null) throw new System.IO.FileNotFoundException($"Model {name}.fbx is missing; run ArtSource/render_export.py.");
            var go = (GameObject)Object.Instantiate(asset, parent, false);
            go.name = name;
            foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterials = renderer.sharedMaterials
                    .Select(m => materials.TryGetValue(m.name.Replace("CZ_", ""), out var ours) ? ours : materials["Slate"]).ToArray();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            return go;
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

        static Dictionary<string, Material> BuildMaterials()
        {
            var made = new Dictionary<string, Material>();
            foreach (var (name, hex, metallic, roughness, emission) in Palette)
            {
                var material = Material(name, "CoreZero/Hull");
                ColorUtility.TryParseHtmlString(hex, out var colour);
                material.SetColor("_BaseColor", colour);
                material.SetFloat("_Metallic", metallic);
                material.SetFloat("_Roughness", roughness);
                material.SetColor("_Emission", colour.linear * emission);
                made[name] = material;
            }
            return made;
        }

        /// <summary>HDR bloom for PCVR. The Quest profile has HDR off, so this stays a no-op there.</summary>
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
