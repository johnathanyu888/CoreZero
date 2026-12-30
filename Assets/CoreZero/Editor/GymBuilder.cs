using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CoreZero.EditorTools
{
    /// <summary>Generates the Phase 1 greybox gym. Re-run to rebuild; hand edits to the scene are lost.</summary>
    public static class GymBuilder
    {
        public const string ScenePath = "Assets/CoreZero/Scenes/ZeroGGym.unity";
        const string Generated = "Assets/CoreZero/Generated";

        [MenuItem("CoreZero/Rebuild Zero-G Gym Scene")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(Generated)) AssetDatabase.CreateFolder("Assets/CoreZero", "Generated");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var dark = Mat("Bulkhead", new Color32(0x14, 0x19, 0x22, 255));
            var slate = Mat("Panel", new Color32(0x26, 0x2F, 0x3D, 255));
            var cyan = Mat("Cyan", new Color32(0x00, 0xE5, 0xFF, 255), true);
            var orange = Mat("Orange", new Color32(0xFF, 0x7A, 0x00, 255), true);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.6f);
            var sun = new GameObject("Key Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.None;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var shell = new GameObject("Shell").AddComponent<Surface>();
            shell.shape = Surface.Shape.InsideSphere;
            shell.radius = 28f;
            BuildShell(shell.transform, shell.radius, dark, slate, cyan);

            var core = new GameObject("Reactor Core").AddComponent<Surface>();
            core.shape = Surface.Shape.Sphere;
            core.radius = 4f;
            Prim(PrimitiveType.Sphere, core.transform, Vector3.zero, Vector3.one * 8f, cyan);

            var ring = new GameObject("Mid Ring").AddComponent<Surface>();
            ring.shape = Surface.Shape.Ring;
            ring.radius = 20f;
            ring.tubeRadius = 0.4f;
            ring.spinSpeed = 8f;
            ring.spinAxis = new Vector3(0f, 1f, 0.3f);
            const int segments = 72;
            float length = 2f * Mathf.PI * ring.radius / segments;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var box = Prim(PrimitiveType.Cube, ring.transform, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * ring.radius,
                    new Vector3(0.56f, 0.56f, length * 1.02f), i % 6 == 0 ? orange : i % 2 == 0 ? slate : dark);
                box.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
            }

            var cells = new List<EnergyCell>();
            foreach (var p in new[] { new Vector3(-0.6f, 0.1f, -19.2f), new Vector3(0.6f, 0.1f, -19.2f), new Vector3(0f, 0.7f, -19f), new Vector3(0f, -0.6f, -19f) })
            {
                var cell = new GameObject("Energy Cell").AddComponent<EnergyCell>();
                cell.transform.position = p;
                Prim(PrimitiveType.Sphere, cell.transform, Vector3.zero, Vector3.one * cell.radius * 2f, orange);
                cells.Add(cell);
            }

            var rig = new GameObject("Player").AddComponent<PlayerRig>();
            rig.transform.position = new Vector3(0f, 0f, -20.7f);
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
                Prim(PrimitiveType.Cube, hand, new Vector3(0f, 0f, -0.03f), new Vector3(0.06f, 0.04f, 0.1f), slate);
                Prim(PrimitiveType.Cube, hand, new Vector3(0f, 0f, 0.035f), new Vector3(0.02f, 0.02f, 0.03f), cyan);
                rig.handVisuals[i] = hand;
            }

            var hud = rig.gameObject.AddComponent<ComfortHud>();
            hud.player = rig;
            hud.vignette = BuildVignette(camera.transform);
            hud.readout = BuildReadout(camera.transform);

            var match = new GameObject("Match").AddComponent<Match>();
            match.player = rig;
            match.surfaces = new[] { shell, core, ring };
            match.cells = cells.ToArray();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("CoreZero gym rebuilt.");
        }

        static void BuildShell(Transform parent, float radius, Material dark, Material slate, Material light)
        {
            const int rows = 12, columns = 24;
            float r = radius + 0.2f; // inner face of each slab sits on the collision sphere
            for (int row = 0; row < rows; row++)
            {
                float lat = -90f + (row + 0.5f) * 180f / rows;
                float width = 2f * Mathf.PI * r * Mathf.Cos(lat * Mathf.Deg2Rad) / columns;
                for (int col = 0; col < columns; col++)
                {
                    var rotation = Quaternion.Euler(-lat, col * 360f / columns, 0f);
                    var panel = Prim(PrimitiveType.Cube, parent, rotation * Vector3.forward * r,
                        new Vector3(width * 0.94f, Mathf.PI * r / rows * 0.94f, 0.4f), (row + col) % 2 == 0 ? dark : slate);
                    panel.transform.localRotation = rotation;
                    if (col % 4 == 0 && row % 3 == 1)
                        Prim(PrimitiveType.Cube, parent, rotation * Vector3.forward * (radius - 0.05f),
                            new Vector3(width * 0.6f, 0.12f, 0.08f), light).transform.localRotation = rotation;
                }
            }
        }

        static GameObject Prim(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>()); // collision is analytic (Surface)
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static Material Mat(string name, Color color, bool unlit = false)
        {
            string path = $"{Generated}/{name}.mat";
            var shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) AssetDatabase.CreateAsset(material = new Material(shader), path);
            material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        public static Renderer BuildVignette(Transform head)
        {
            const int sides = 48;
            float[] radii = { 0.14f, 0.3f, 1.5f };
            float[] alphas = { 0f, 1f, 1f };
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            for (int ring = 0; ring < radii.Length; ring++)
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    vertices.Add(new Vector3(Mathf.Cos(a) * radii[ring], Mathf.Sin(a) * radii[ring], 0.3f));
                    colors.Add(new Color(0f, 0f, 0f, alphas[ring]));
                }
            for (int ring = 0; ring < radii.Length - 1; ring++)
                for (int i = 0; i < sides; i++)
                {
                    int a = ring * sides + i, b = ring * sides + (i + 1) % sides;
                    triangles.AddRange(new[] { a, b, a + sides, b, b + sides, a + sides });
                }
            string path = $"{Generated}/Vignette.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null) AssetDatabase.CreateAsset(mesh = new Mesh(), path);
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);

            string materialPath = $"{Generated}/Vignette.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null) AssetDatabase.CreateAsset(material = new Material(Shader.Find("CoreZero/Vignette")), materialPath);

            var go = new GameObject("Vignette", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(head, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.enabled = false;
            return renderer;
        }

        public static Text BuildReadout(Transform head)
        {
            var canvas = new GameObject("Visor Readout", typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)canvas.transform;
            rect.SetParent(head, false);
            rect.localPosition = new Vector3(0f, -0.22f, 0.8f);
            rect.localScale = Vector3.one * 0.001f;
            rect.sizeDelta = new Vector2(600f, 40f);
            var text = new GameObject("Text").AddComponent<Text>();
            text.transform.SetParent(rect, false);
            text.rectTransform.sizeDelta = rect.sizeDelta;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 24;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color32(0xE6, 0xF4, 0xFF, 255);
            return text;
        }
    }
}
