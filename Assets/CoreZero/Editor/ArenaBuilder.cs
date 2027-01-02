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
        const string Models = "Assets/CoreZero/Art/Models", Heroes = "Assets/CoreZero/Art/Hero", Generated = "Assets/CoreZero/Generated", Meshes = Generated + "/ArenaMeshes.asset";

        // Mirrors PALETTE in ArtSource/build_models.py: colour (sRGB), metallic, roughness, emission.
        // Three finishes that must not look alike: satin gunmetal bodies, matte paint and polymer, dead-flat rubber.
        // Cyan is yours, red and amber are danger; only those and the lamps are bright enough to bloom.
        static readonly (string name, string colour, float metallic, float roughness, float emission)[] Palette =
        {
            ("Dark", "#14181E", 0.3f, 0.7f, 0f), ("Slate", "#2E3540", 0.75f, 0.4f, 0f), ("Alloy", "#6F7883", 0.85f, 0.38f, 0f),
            ("White", "#4A525D", 0.6f, 0.5f, 0f), ("Rubber", "#121417", 0f, 0.9f, 0f), ("Polymer", "#1E2228", 0f, 0.8f, 0f),
            ("Copper", "#6E5F52", 0.85f, 0.42f, 0f), ("Gold", "#6A717B", 0.85f, 0.4f, 0f), ("Hazard", "#8A4A10", 0.1f, 0.65f, 0f),
            ("Cyan", "#0CB4E6", 0f, 0.4f, 3.6f), ("Orange", "#FF7A0A", 0f, 0.4f, 4.5f), ("Red", "#FF1414", 0f, 0.4f, 5f),
            ("Plate", "#343B46", 0.35f, 0.65f, 0f), ("Plate2", "#262C36", 0.3f, 0.7f, 0f), ("Trim", "#4C5561", 0.7f, 0.5f, 0f),
            ("Steel", "#2A323E", 0.7f, 0.5f, 0f), ("Lamp", "#DCEBF5", 0f, 0.4f, 5f), ("Warm", "#FFC48A", 0f, 0.4f, 2.2f), ("Cool", "#BFE4FF", 0f, 0.4f, 2.2f),
            ("Grate", "#2A323E", 0.8f, 0.5f, 0f), ("Carbon", "#1B1F25", 0.2f, 0.45f, 0f), ("Trench", "#2FA8D8", 0f, 0.4f, 0.9f),
        };
        // 60% architecture: the same names, darker, closer together and matte, so the walls stay behind everything.
        static readonly Dictionary<string, string> WallColours = new Dictionary<string, string>
        { { "Plate", "#2B2D30" }, { "Plate2", "#1F2123" }, { "Trim", "#3A3D41" }, { "Steel", "#26282B" }, { "Dark", "#131416" }, { "Slate", "#2D2F32" }, { "Grate", "#111214" } };
        static bool Architecture(string model) => model.StartsWith("ArenaBox") || model.StartsWith("Opening") || model.StartsWith("Portal") || model.StartsWith("DeckPylon") || model.StartsWith("CommandDeck") || model.StartsWith("Hardpoint") ||
            model.StartsWith("Alcove") || model.StartsWith("Gantry") || model.StartsWith("Handrail");
        // Seen from arm's length: their surface grain is finer.
        static bool Handheld(string model) => model.StartsWith("Glove") || model.StartsWith("Part") ||
            new[] { "Sidearm", "Rifle", "Rail", "Scattergun", "Saber", "Forearm", "EmpMine", "Plug", "Knob", "Charge", "EnergyCell", "Flux", "Core", "Control", "Start", "Detonator", "ShopBench" }.Any(model.StartsWith);

        static readonly Dictionary<Mesh, Mesh> baked = new Dictionary<Mesh, Mesh>();
        static Material hull;
        static readonly List<Material> reflecting = new List<Material>();
        static Material glass, plasma, field, shaft, window;
        static Cubemap studio;

        [MenuItem("CoreZero/Rebuild Defense Arena")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(Meshes); // fully regenerated below
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<BakedMeshes>(), Meshes);
            baked.Clear();
            reflecting.Clear();
            var maps = SurfaceMaps.Build();
            Sounds();
            hull = Material("Hull", "CoreZero/Hull");
            var gloves = Material("Gloves", "CoreZero/Hull");
            var wall = Material("Wall", "CoreZero/Hull");
            wall.SetFloat("_Wall", 1f);
            reflecting.AddRange(new[] { hull, gloves, wall });
            foreach (var material in reflecting)
            {
                material.SetTexture("_Maps", maps);
                material.SetTexture("_Env", null);
                material.SetFloat("_EnvStrength", 0f); // the reflection is baked from the scene below
            }
            gloves.renderQueue = 4100;
            var soft = Material("Soft", "CoreZero/Glow");
            soft.SetFloat("_Round", 1f);
            var glow = Material("Glow", "CoreZero/Glow");
            glow.SetColor("_BaseColor", new Color(3f, 3f, 3f, 1f)); // wires, rings and sparks
            soft.SetColor("_BaseColor", new Color(3f, 3f, 3f, 1f));
            var beam = Material("Beam", "CoreZero/Beam");
            var bladeCore = Material("BladeCore", "CoreZero/Blade");
            bladeCore.SetColor("_BaseColor", new Color(7f, 8f, 9f));
            bladeCore.SetFloat("_Falloff", 0.35f);
            var bladeShell = Material("BladeShell", "CoreZero/Blade");
            bladeShell.SetColor("_BaseColor", new Color(0.02f, 0.75f, 1.9f));
            bladeShell.SetFloat("_Falloff", 2.2f);
            glass = Barrier("Glass", new Color(1f, 0.6f, 0.32f), 0.004f, 0.42f);
            field = Barrier("Field", new Color(0.03f, 0.5f, 1.2f), 0.015f, 1.1f, hex: 2.6f, edge: 1.95f);
shaft = Barrier("Shaft", new Color(0.62f, 0.8f, 1f) * 0.05f, 0f, 0f, length: 20f);
            window = Material("Window", "CoreZero/Window");
            window.SetTexture("_Maps", maps);
            window.SetTexture("_Env", null);
            plasma = Material("Plasma", "CoreZero/Plasma");
            Icon("Ring");
            studio = Studio();
            bladeCore.renderQueue = bladeShell.renderQueue = 4200; // after the gloves, which would otherwise paint over it

            var sun = new GameObject("Key Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft; // Quest's pipeline asset has shadows off: it relies on the baked occlusion
            sun.intensity = 2.3f; // Hull.shader lets it in only through the windows
            sun.color = new Color(1f, 0.70f, 0.42f); // what comes off the gas giant
            sun.transform.rotation = Quaternion.LookRotation(-Planetward);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.13f, 0.145f, 0.17f);
            Outside();

            var shell = new GameObject("Shell").AddComponent<Surface>();
            shell.shape = Surface.Shape.InsideBox;
            shell.transform.position = Layout.Center;
            shell.half = Layout.Half;
            shell.chamfer = Layout.Chamfer;
            foreach (var renderer in Model("ArenaBox", shell.transform).GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer.sharedMaterial == window) continue;
                renderer.sharedMaterial = wall;
                renderer.shadowCastingMode = ShadowCastingMode.Off; // the box would shade the whole room
            }

            var core = new GameObject("Reactor Core").AddComponent<Surface>();
            core.shape = Surface.Shape.Sphere;
            core.radius = Balance.CoreRadius;
            var reactor = Model("Reactor", core.transform);
            reactor.transform.localScale = Vector3.one * (Balance.CoreRadius / 4f); // modelled at 4 m
            // Only the manifolds cast shadows: rods and rings round the light would throw bars of it across the walls.
            foreach (var renderer in reactor.GetComponentsInChildren<MeshRenderer>())
                if (renderer.gameObject != reactor) renderer.shadowCastingMode = ShadowCastingMode.Off;
            for (int k = 0; k < 5; k++)
            {
                var ray = Model("LightShaft", shell.transform).transform;
                ray.position = new Vector3(0f, Layout.Max.y - 2.5f, 24f + k * 40f);
                ray.localScale = new Vector3(1.6f, 1.9f, 1.6f);
            }
            Plating();

            var surfaces = new List<Surface> { shell, core };
            foreach (var box in Layout.Obstacles) Solid("Structure", box, surfaces);
            foreach (float z in Layout.Portals) Model("Portal", null).transform.position = new Vector3(0f, 0f, z);
            foreach (float z in Layout.Pylons)
                foreach (float turn in new[] { 0f, 180f })
                    Model("DeckPylon", null).transform.SetPositionAndRotation(new Vector3(0f, 0f, z), Quaternion.Euler(0f, turn, 0f));
            foreach (var plate in Layout.Hardpoints)
                Model("Hardpoint" + (plate.Half.x < 1.7f ? 0 : plate.Half.x > 2f ? 1 : 2), null).transform.SetPositionAndRotation(plate.At, Quaternion.LookRotation(Vector3.forward, plate.Up));
            Model("CommandDeck", null);
            foreach (var box in Layout.Supports) Solid("Support", box, surfaces);
            Model("Alcove", null);
            foreach (float a in new[] { 0f, 45f, 135f, 180f, 225f, 315f }) // power units on the niche's walls, their feet against the plating
            {
                var unit = Hero("Generator", null).transform;
                Vector3 outward = Quaternion.Euler(0f, 0f, a) * Vector3.right;
                unit.SetPositionAndRotation(outward * 2.98f + Vector3.forward * 0.25f, Quaternion.LookRotation(Vector3.forward, -outward));
                unit.gameObject.isStatic = true;
            }
            Model("GantryDeck", null).transform.position = Layout.Deck;
            Model("ControlDeck", null).transform.position = Layout.Deck;

            foreach (var (mouth, inward) in Layout.Openings)
            {
                var frame = Model("Opening", null);
                frame.transform.SetPositionAndRotation(mouth - inward * 0.6f, Quaternion.LookRotation(inward));
            }

            // Grab rails: on the legs of the portals and along the keel, so there is always something to push off.
            void Rail(Vector3 at, Vector3 away, Vector3 along) => Model("Handrail", null).transform.SetPositionAndRotation(at + away * 0.31f, Quaternion.LookRotation(Vector3.Cross(along, away), away));
            foreach (float z in Layout.Portals)
                foreach (float s in new[] { -1f, 1f })
                    foreach (float t in new[] { 0.2f, 0.85f })
                    {
                        Vector2 on = Vector2.Lerp(Layout.Foot, Layout.Knee, t), up = (Layout.Knee - Layout.Foot).normalized;
                        Rail(new Vector3(on.x * s, on.y, z), new Vector3(-up.y * s, up.x, 0f), Vector3.forward);
                    }
            foreach (float z in Layout.Pylons)
                foreach (float s in new[] { -1f, 1f })
                    Rail(new Vector3(15.35f * s, -11f, z), new Vector3(-s, 0f, 0f), Vector3.forward);
            foreach (float s in new[] { -1f, 1f })
                Rail(new Vector3(19.9f * s, -2.8f, 5f), new Vector3(s, 0f, 0f), Vector3.forward);

            // The benches face the player, who starts between them looking down the arena.
            // Focal light on the benches, thrown from between the ceiling fixtures.
            Lamp("Bench Light", new Vector3(0f, 8.2f, 4.7f), new Color(0.84f, 0.92f, 1f), 30f, 16f, 70f);

            var shop = Model("ShopBench", null).transform;
            shop.SetPositionAndRotation(new Vector3(-1.45f, -0.45f, 4.6f), Quaternion.Euler(0f, 90f, 0f));
            var inventory = Model("ShopBench", null).transform;
            inventory.SetPositionAndRotation(new Vector3(1.45f, -0.45f, 4.6f), Quaternion.Euler(0f, -90f, 0f));
            var start = Model("StartButton", null).transform;
            start.position = Layout.Deck + new Vector3(0.39f, 0.5f, 0f);
            var detonator = Model("Detonator", null).transform;
            detonator.position = Layout.Deck + new Vector3(-0.39f, 0.5f, 0f);
            var overclock = Model("OverclockButton", null).transform;
            overclock.position = Layout.Deck + new Vector3(0.13f, 0.5f, 0f);
            var purge = Model("PurgeButton", null).transform;
            purge.position = Layout.Deck + new Vector3(-0.13f, 0.5f, 0f);
            Face(purge.Find("Pad"), "Purge", new Color(0.9f, 2f, 2.8f));
            Face(overclock.Find("Pad"), "Overclock", new Color(3f, 1.3f, 0.15f));
            Face(start.Find("Pad"), "StartWave", new Color(0.25f, 2.2f, 3.2f));
            Face(detonator.Find("Pad"), "Detonate", new Color(3.6f, 0.3f, 0.2f));

            // Light from the strips under the shelves (the strips themselves are all Quest gets).
            foreach (var bench in new[] { shop, inventory })
                foreach (float wing in new[] { -0.96f, 0.96f })
                    for (int k = 0; k < 3; k++)
                        Lamp("Shelf Light", bench.TransformPoint(new Vector3(wing, 0.89f - 0.24f * k, -0.03f)), k != 1 ? new Color(1f, 0.8f, 0.58f) : new Color(0.7f, 0.88f, 1f), 1.5f, 0.8f);

            var cells = new EnergyCell[4];
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = new GameObject("Energy Cell " + i).AddComponent<EnergyCell>();
                Model("EnergyCell", cell.transform);
                cell.transform.position = Layout.CellDock(i);
                cells[i] = cell;
            }

            // Player, in front of the reactor, looking down the arena.
            var rig = new GameObject("Player").AddComponent<PlayerRig>();
            rig.transform.position = new Vector3(0f, 0f, 4.6f);
            var camera = new GameObject("Head").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.SetParent(rig.transform, false);
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 1500f;
            camera.clearFlags = CameraClearFlags.Skybox;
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
                var socket = Node("HandMeshSocket", Node("GripPivot", hand));
                string glove = i == 0 ? "GloveLeft" : "GloveRight";
                foreach (string grip in new[] { "", "Sidearm", "Rifle", "Rail", "Scattergun", "Saber" }) // open, or closed round that tool: DefenseView shows one
                {
                    var model = Hero(glove + grip, socket) ?? Hero(glove, socket);
                    model.name = grip == "" ? "Open" : grip;
                    model.SetActive(grip == "");
                    Transform cuff = model.transform.Find("WristAt"), hand_ = model.transform.Find("WristFront"), top = model.transform.Find("WristUp");
                    var arm = Hero("Forearm", model.transform); // one armoured sleeve, set on the cuff of every pose
                    arm.name = "Forearm";
                    arm.transform.position = cuff.position;
                    arm.transform.rotation = Quaternion.LookRotation(hand_.position - cuff.position, top.position - cuff.position);
                    var sleeve = Hero("Sleeve", arm.transform); // and the suit's cloth on from it, which thins to nothing past the elbow
                    sleeve.name = "Sleeve";
                    sleeve.GetComponentInChildren<MeshRenderer>().sharedMaterial = Material("Sleeve", "CoreZero/Sleeve");
                    // Gloves draw after the menus, so a hand is never hidden behind a panel.
                    foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                    {
                        if (renderer.sharedMaterial == hull) renderer.sharedMaterial = gloves;
                        else foreach (var material in renderer.sharedMaterials) material.renderQueue = gloves.renderQueue;
                        renderer.sortingOrder = 10;
                    }
                }
                rig.handVisuals[i] = hand;
            }

            var hud = rig.gameObject.AddComponent<ComfortHud>();
            hud.player = rig;
            hud.vignette = GymBuilder.BuildVignette(camera.transform);
            hud.readout = GymBuilder.BuildReadout(camera.transform);
            hud.readout.transform.localPosition += Vector3.down * 0.22f;

            var templates = new GameObject("Templates").transform;
            GameObject Template(string name)
            {
                var go = Hero(name, templates) ?? Model(name, templates);
                go.name = name;
                go.SetActive(false);
                return go;
            }

            var match = new GameObject("Match").AddComponent<Match>();
            var view = new GameObject("View").AddComponent<DefenseView>();
            var defense = match.gameObject.AddComponent<Defense>();
            view.turretModels = TurretRegistry.All.Select(def => Turret(def.Model, templates)).ToArray();
            view.bandModel = new GameObject("CoreBand"); // the lit ring a weapon stands in
            view.bandModel.transform.SetParent(templates, false);
            view.bandModel.SetActive(false);
            Quad(view.bandModel.transform, Icon("Ring"), 1.32f, Vector3.up * 0.02f, Vector3.up, new Color(0.4f, 0.4f, 0.4f));
            view.relayModel = Template("Relay");
            view.padModel = Template("ChargePad");
            view.droneModel = Template("Drone");
            view.mineModel = Template("Mine");
            view.enemyModels = EnemyRegistry.All.Select(def => def.Model).Select(name => Wrapped(name, "DroneMeshSocket", templates)).ToArray();
            Model("BruiserCore", view.enemyModels[(int)EnemyKind.Bruiser].transform).transform.localScale = Vector3.one * 0.58f;
            view.bossModels = new[] { "BossHull", "BossTank", "Dreadnought" }.Select(name => Wrapped(name, "DroneMeshSocket", templates)).ToArray();
            view.bossDisplay = Model("BossDisplay", null).transform;
            view.bossDisplay.position = new Vector3(0f, 21.4f, Layout.Portals[0] - 1.7f); // under the arch's truss, over everything that flies
            view.bossDisplay.localScale = Vector3.one * 2.3f;
            view.partModels = new[] { "PartChamber", "PartBarrel", "PartFeed", "PartPlating", "PartModule", "PartCoreMod" }.Select(Template).ToArray();
            view.coreModels = Enumerable.Range(0, Content.Cores).Select(i => Template("Core" + i)).ToArray();
            view.coreMods = new[] { "PartCoreMod", "PartCoreModB", "PartCoreModC" }.Select(Template).ToArray();
            view.cellModel = Template("EnergyCell");
            view.fluxModel = Template("Flux");
            view.shieldModel = Template("Shield");
            view.fieldModel = Dome(templates); // what a shield-bearer carries before it
            view.fieldModel.SetActive(false);
            view.chargeModel = Template("Charge");
            view.plugModel = Template("Plug");
            view.knobModel = Template("Knob");
            view.toolModels = new[] { null, "Sidearm", "Rifle", "Rail", "Scattergun", "Saber" }.Select(name => name == null ? null : Wrapped(name == "Rail" ? "RailCarbine" : name, "WeaponMeshSocket", templates)).ToArray();
            var sight = GameObject.CreatePrimitive(PrimitiveType.Quad); // the rifle's reflex glass
            Object.DestroyImmediate(sight.GetComponent<Collider>());
            sight.name = "Reflex";
            sight.transform.SetParent(view.toolModels[2].transform, false);
            sight.transform.localPosition = new Vector3(-0.001f, 0.2245f, 0.0597f);
            sight.transform.localScale = Vector3.one * 0.0465f;
            Hero("Reflex", view.toolModels[2].transform.Find("GripPivot/WeaponMeshSocket")).name = "Sight";
            sight.GetComponent<MeshRenderer>().sharedMaterial = Material("Reflex", "CoreZero/Reflex");
            sight.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            view.empModel = Template("EmpMine");
            // What effects are made of: one sheet of sprites, a shell of force, splinters of ice, and the blade's wave (drawn by DefenseView).
            view.sprites = Material("Sprites", "CoreZero/Sprites");
            view.sprites.SetTexture("_MainTex", Sheet("Assets/CoreZero/Art/Fx/Atlas.png", false));
            view.pulseModel = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(view.pulseModel.GetComponent<Collider>());
            view.pulseModel.name = "Pulse";
            view.pulseModel.transform.SetParent(templates, false);
            view.pulseModel.GetComponent<MeshRenderer>().sharedMaterial = Material("Pulse", "CoreZero/Pulse");
            view.pulseModel.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            view.pulseModel.SetActive(false);
            view.iceModels = Enumerable.Range(0, 3).Select(i => Template("IceShard" + i)).ToArray();
            var ice = Material("Ice", "CoreZero/Ice");
            foreach (var renderer in view.iceModels.SelectMany(m => m.GetComponentsInChildren<MeshRenderer>(true))) { renderer.sharedMaterial = ice; renderer.shadowCastingMode = ShadowCastingMode.Off; }
            view.wave = Material("Wave", "CoreZero/Wave");
            view.bladeModel = Template("Blade");
            foreach (var layer in view.bladeModel.GetComponentsInChildren<MeshRenderer>(true))
            {
                layer.sharedMaterial = layer.name == "Shell" ? bladeShell : bladeCore;
                layer.shadowCastingMode = ShadowCastingMode.Off;
                layer.sortingOrder = 20;
            }
            view.bladeLight = Lamp("Blade Light", Vector3.zero, new Color(0.2f, 0.75f, 1f), 1.9f, 5f);
            view.bladeLight.enabled = false;
            view.coreLight = Lamp("Reactor Light", Vector3.zero, Color.red, 140f, 28f);
            view.coreLight.shadowNearPlane = 0.3f;
            ProjectSetup.Set(view.coreLight.GetComponent<UniversalAdditionalLightData>(), "m_AdditionalLightsShadowResolutionTier", 2);
            view.coreLight.shadowBias = 0.06f;
            view.coreLight.shadowNormalBias = 0.6f;
            view.coreLight.shadows = LightShadows.Soft;
            view.beam = beam;
            view.hull = hull;
            view.reactor = reactor;
            view.glow = glow;
            view.soft = soft;
            view.leftHand = rig.handVisuals[0];
            view.head = camera.transform;

            defense.match = match;
            defense.player = rig;
            defense.view = view;
            defense.shopBench = shop;
            defense.inventoryBench = inventory;
            defense.startButton = start;
            defense.detonator = detonator;
            defense.overclock = overclock;
            defense.purge = purge;
            defense.cells = cells;
            match.player = rig;
            match.defense = defense;
            match.surfaces = surfaces.ToArray();
            match.cells = cells;

            BuildReflection(reflecting, core.gameObject, templates.gameObject);
            window.SetTexture("_Env", AssetDatabase.LoadAssetAtPath<Cubemap>(Generated + "/Station.exr"));
            BuildLook();
            RenderSettings.fog = true; // after the bake, which must see the far walls
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0031f;
            RenderSettings.fogColor = new Color32(24, 29, 38, 255); // a shade lighter than a drone, so far ones show as silhouettes
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("CoreZero arena rebuilt.");
        }

        // As Space.shader and Hull.shader have them.
        static readonly Vector3 Planetward = new Vector3(-0.57f, 0.24f, 0.785f).normalized;

        /// <summary>The planet, its rings and the stars, and nothing else: the sky is the view.</summary>
        static void Outside()
        {
            const string art = "Assets/CoreZero/Art/Space/";
            var sky = Material("Space", "CoreZero/Space");
            sky.SetTexture("_Planet", Sheet(art + "Planet.png", true));
            sky.SetTexture("_Rings", Sheet(art + "Rings.png", true, TextureWrapMode.Clamp));
            sky.SetTexture("_Stars", Sheet(art + "Stars.png", true));
            RenderSettings.skybox = sky;
        }

        static Texture2D Sheet(string path, bool colour, TextureWrapMode wrap = TextureWrapMode.Repeat)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.maxTextureSize != 4096 || importer.sRGBTexture != colour || importer.wrapModeU != wrap)
            {
                importer.maxTextureSize = 4096;
                importer.sRGBTexture = colour;
                importer.wrapModeU = wrap;
                importer.wrapModeV = TextureWrapMode.Clamp;
                importer.anisoLevel = 4;
                importer.alphaIsTransparency = false;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// The station's lamps and plates, baked into a prefiltered cubemap the hull reflects. The reactor
        /// stays out: the shader draws it live so it follows the alarm colour.
        /// </summary>
        static void BuildReflection(List<Material> materials, GameObject core, GameObject templates)
        {
            const string path = Generated + "/Station.exr";
            var probe = new GameObject("Probe").AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Custom;
            probe.resolution = 256;
            probe.transform.position = Layout.Center;
            probe.size = Vector3.one * 600f;
            probe.farClipPlane = 1500f;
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
                bool held = material.name.StartsWith("CZ_Hero"); // downloaded guns and gloves reflect a studio, which flatters metal
                material.SetTexture("_Env", held ? studio : cube);
                material.SetFloat("_EnvStrength", held ? 0.45f : 1.3f);
                EditorUtility.SetDirty(material);
            }
        }

        /// <summary>Heard from a place, so one channel each.</summary>
        static void Sounds()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/CoreZero/Resources/Sounds" }))
            {
                var importer = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                if (importer.forceToMono) continue;
                importer.forceToMono = true;
                importer.SaveAndReimport();
            }
        }

        static Material Barrier(string name, Color light, float fill, float fresnel, float hex = 0f, float edge = 0f, float length = 0f)
        {
            var material = Material(name, "CoreZero/Barrier");
            material.SetColor("_Colour", light);
            material.SetFloat("_Fill", fill);
            material.SetFloat("_Fresnel", fresnel);
            material.SetFloat("_Hex", hex);
            material.SetFloat("_Edge", edge);
            material.SetFloat("_Shaft", length);
            return material;
        }

        /// <summary>A picture from Art/Icons (ArtSource/make_icons.py) as light.</summary>
        static Material Icon(string name)
        {
            string path = $"Assets/CoreZero/Art/Icons/{name}.png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.wrapMode != TextureWrapMode.Clamp || importer.anisoLevel != 8)
            {
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.anisoLevel = 8;
                importer.SaveAndReimport();
            }
            var material = Material("Icon_" + name, "CoreZero/Glow");
            material.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            return material;
        }

        /// <summary>A visor cut from a unit sphere about +z, 55 degrees to either side and 31 up and down (Barrier.shader trims its corners).</summary>
        static GameObject Dome(Transform parent)
        {
            const int across = 32, up = 16;
            var at = new List<Vector3>();
            var faces = new List<int>();
            for (int r = 0; r <= up; r++)
                for (int k = 0; k <= across; k++)
                {
                    float a = Mathf.Lerp(-0.96f, 0.96f, k / (float)across), b = Mathf.Lerp(-0.54f, 0.54f, r / (float)up);
                    at.Add(new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Cos(a) * Mathf.Cos(b)));
                    if (r == up || k == across) continue;
                    int q = r * (across + 1) + k, n = q + across + 1;
                    faces.AddRange(new[] { q, n, q + 1, q + 1, n, n + 1 });
                }
            var mesh = new Mesh { name = "Dome", vertices = at.ToArray(), normals = at.ToArray(), triangles = faces.ToArray() };
            AssetDatabase.AddObjectToAsset(mesh, Meshes);
            var node = Node("BearerField", parent);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var material = Barrier("Dome", new Color(1f, 0.3f, 0.08f), 0.006f, 0.32f, hex: 9f);
            material.SetFloat("_Dome", 1f);
            var renderer = node.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return node.gameObject;
        }

        static void Quad(Transform parent, Material material, float size, Vector3 at, Vector3 normal, Color tint)
        {
            var node = Node("Light", parent);
            node.localPosition = at;
            node.localRotation = Quaternion.LookRotation(-normal, Vector3.forward);
            float h = size / 2f;
            var mesh = new Mesh { name = material.name };
            mesh.vertices = new[] { new Vector3(-h, -h), new Vector3(-h, h), new Vector3(h, h), new Vector3(h, -h) };
            mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            mesh.colors = new[] { tint, tint, tint, tint };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            AssetDatabase.AddObjectToAsset(mesh, Meshes);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Lay an icon on a key cap, which leans 24 degrees towards the player.</summary>
        static void Face(Transform cap, string picture, Color tint)
        {
            var up = Quaternion.Euler(-24f, 0f, 0f) * Vector3.up;
            Quad(cap, Icon(picture), 0.105f, up * 0.0272f, up, tint);
        }

        /// <summary>The CC0 studio sky as a blurred reflection cube.</summary>
        static Cubemap Studio()
        {
            const string path = "Assets/external/hdri/studio_small_08_1k.hdr";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.textureShape != TextureImporterShape.TextureCube)
            {
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.textureShape = TextureImporterShape.TextureCube;
                settings.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
                settings.seamlessCubemap = true;
                importer.SetTextureSettings(settings);
                importer.maxTextureSize = 256;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Cubemap>(path);
        }

        static Transform Solid(string name, Box box, List<Surface> surfaces)
        {
            var surface = new GameObject(name).AddComponent<Surface>();
            surface.shape = Surface.Shape.Box;
            surface.transform.position = box.Center;
            surface.half = box.Half;
            surfaces.Add(surface);
            return surface.transform;
        }

        /// <summary>The bulkheads: modules 11 to 24 m across, no two neighbours alike, between the buttresses of arena_box(). Each looks
        /// along 'inward', and is stretched to its place.</summary>
        static void Plating()
        {
            var all = Node("Plating", null);
            var kinds = new[] { "PanelA", "PanelD", "PanelB", "PanelC" };
            void Hang(int kind, Vector3 at, Vector3 inward, float wide, float high, int flip = 0)
            {
                var go = Hero(kinds[kind % 4], all);
                bool turned = flip % 2 == 1 && kind % 4 != 3; // a quarter turn; the one with lit windows stays upright
                go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(inward) * Quaternion.Euler(0f, 0f, turned ? 90f : flip == 2 && kind % 4 != 3 ? 180f : 0f));
                go.transform.localScale = Vector3.Scale(go.transform.localScale, new Vector3(turned ? high : wide, turned ? wide : high, 9f));
                foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>()) renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            // Side walls, bay by bay: a tall row under the sill and one in the pit below the gallery.
            var ribs = new[] { 1.2f, 44f, 84f, 124f, 164f, 204f, 234f };
            for (int b = 0; b + 1 < ribs.Length; b++)
                foreach (float s in new[] { -1f, 1f })
                {
                    float from = ribs[b] + 1.9f, to = ribs[b + 1] - 1.9f, run = to - from, cut = run * (b % 2 == 0 ? 0.58f : 0.38f);
                    Vector3 inward = Vector3.left * s;
                    if (b != 3) // a gate stands here: Layout.Openings
                    {
                        Hang(b, new Vector3(59.6f * s, -5.7f, from + cut / 2f), inward, cut - 0.5f, 17.5f, b);
                        Hang(b + 2, new Vector3(59.6f * s, -5.7f, (from + cut + to) / 2f), inward, run - cut - 0.5f, 17.5f, b + 1);
                    }
                    else
                        foreach (float e in new[] { -1f, 1f }) Hang(e > 0f ? 3 : 0, new Vector3(59.6f * s, -5.7f, 144f + 14.2f * e), inward, 7.6f, 17.5f);
                    Hang(b + 1, new Vector3(59.6f * s, -26.2f, from + (run - cut) / 2f), inward, run - cut - 0.5f, 19f, b + 1);
                    Hang(b + 3, new Vector3(59.6f * s, -26.2f, (from + run - cut + to) / 2f), inward, cut - 0.5f, 19f, b);
                }
            // The far bulkhead, round its two gates.
            foreach (float s in new[] { -1f, 1f })
            {
                Hang(1, new Vector3(47f * s, -2.5f, 233.6f), Vector3.back, 22f, 21f, 1);
                Hang(3, new Vector3(28.8f * s, -2.5f, 233.6f), Vector3.back, 6.8f, 21f);
                Hang(0, new Vector3(5f * s, -2.5f, 233.6f), Vector3.back, 6f, 21f, 1);
                Hang(s > 0f ? 0 : 2, new Vector3(47f * s, -25f, 233.6f), Vector3.back, 22f, 21f);
                Hang(s > 0f ? 2 : 0, new Vector3(17f * s, -25f, 233.6f), Vector3.back, 29f, 21f, 2);
            }
            // The near bulkhead, round the reactor's frame.
            foreach (float s in new[] { -1f, 1f })
            {
                Hang(s > 0f ? 0 : 2, new Vector3(31f * s, 4f, 1.55f), Vector3.forward, 15.4f, 27f, s > 0f ? 0 : 2);
                Hang(3, new Vector3(51.5f * s, 4f, 1.55f), Vector3.forward, 16f, 27f);
                Hang(1, new Vector3(31f * s, 36f, 1.55f), Vector3.forward, 15.4f, 30f, 1);
                Hang(2, new Vector3(51.5f * s, 36f, 1.55f), Vector3.forward, 16f, 30f);
                Hang(s > 0f ? 2 : 0, new Vector3(9.3f * s, 36f, 1.55f), Vector3.forward, 18f, 30f, s > 0f ? 2 : 0);
                Hang(s > 0f ? 0 : 1, new Vector3(14f * s, 14.2f, 1.55f), Vector3.forward, 10.4f, 12.4f, 1); // the corners the frame leaves
                Hang(s > 0f ? 2 : 0, new Vector3(14f * s, -12f, 1.55f), Vector3.forward, 10.4f, 11.6f, s > 0f ? 0 : 1);
                Hang(s > 0f ? 1 : 2, new Vector3(16.7f * s, 1.2f, 1.45f), Vector3.forward, 4.6f, 13.4f);
                Hang(1, new Vector3(31f * s, -23f, 1.55f), Vector3.forward, 15.4f, 22f);
                Hang(0, new Vector3(51.5f * s, -23f, 1.55f), Vector3.forward, 16f, 22f, 1);
                Hang(s > 0f ? 3 : 1, new Vector3(9.3f * s, -26f, 1.55f), Vector3.forward, 18f, 16f);
            }
        }

        /// <summary>A real light for PC; Quest's pipeline asset leaves these out and Hull.shader stands in for them.</summary>
        static Light Lamp(string name, Vector3 at, Color colour, float intensity, float range, float spot = 0f)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.type = spot > 0f ? LightType.Spot : LightType.Point;
            light.transform.SetPositionAndRotation(at, Quaternion.Euler(90f, 0f, 0f));
            light.color = colour;
            light.intensity = intensity;
            light.range = range;
            if (spot > 0f) { light.spotAngle = spot; light.innerSpotAngle = spot * 0.5f; light.shadows = LightShadows.Soft; }
            var extra = light.gameObject.AddComponent<UniversalAdditionalLightData>();
            ProjectSetup.Set(extra, "m_AdditionalLightsShadowResolutionTier", 1); // 512 a face: seven of them fit the atlas
            return light;
        }

        // ---- Sockets. Game code only ever looks for these names, so a model dropped into Art/Hero takes the place of the
        // current one with no code change. Sizes, axes and budgets: Assets/raw/README.md.

        static Transform Node(string name, Transform parent)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            return node;
        }

        /// <summary>A template whose mesh sits in a named socket, held at GripPivot if it is a gun, with its MuzzlePoint.</summary>
        static GameObject Wrapped(string name, string socketName, Transform parent)
        {
            var root = Node(name, parent);
            bool gun = socketName == "WeaponMeshSocket";
            var socket = Node(socketName, gun ? Node("GripPivot", root) : root);
            var mesh = Hero(name, socket) ?? Model(name, socket);
            mesh.name = "Mesh";
            if (gun) Muzzle(root, Vector3.forward);
            if (gun)
            {
                // Where its heat or charge shows: a strip along the top of the receiver, behind the rifle's sight.
                float back = name == "Rifle" ? -0.09f : -0.05f, top = 0f;
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var at = filter.sharedMesh.vertices.Select(v => root.InverseTransformPoint(filter.transform.TransformPoint(v))).ToArray();
                    var faces = filter.sharedMesh.triangles;
                    for (int f = 0; f < faces.Length; f += 3)
                        for (int k = 0; k <= 35; k++) // straight down the middle, 2 mm at a time: cooling fins count
                        {
                            Vector3 a = at[faces[f]], b = at[faces[f + 1]] - a, c = at[faces[f + 2]] - a, p = new Vector3(0f, 0f, back + 0.002f * k) - a;
                            float area = b.x * c.z - b.z * c.x;
                            if (Mathf.Abs(area) < 1e-10f) continue;
                            float u = (p.x * c.z - p.z * c.x) / area, w = (b.x * p.z - b.z * p.x) / area;
                            if (u >= 0f && w >= 0f && u + w <= 1f) top = Mathf.Max(top, a.y + b.y * u + c.y * w);
                        }
                }
                Node("Gauge", root).localPosition = new Vector3(0f, top + 0.004f, back);
            }
            root.gameObject.SetActive(false);
            return root.gameObject;
        }

        static readonly string[] Aimed = { "Repeater", "RailLance", "Mortar", "Laser", "Missile", "Flak", "ArcPylon" };

        /// <summary>An aimed gun on the shared foot and yoke, or a weapon that stands still, each in its TurretHeadSocket.</summary>
        static GameObject Turret(string name, Transform templates)
        {
            var root = Node(name, templates);
            var head = root;
            if (Aimed.Contains(name))
            {
                var foot = Hero("TurretFoot", root).transform;
                foot.name = "Foot";
                var mount = Model("TurretMount", root).transform;
                var yaw = mount.Find("Yaw");
                yaw.SetParent(root, true);
                head = Node("Pitch", yaw);
                head.localPosition = Vector3.up * (0.72f - yaw.localPosition.y);
            }
            Hero(name, Node("TurretHeadSocket", head)).name = "Mesh";
            Muzzle(head, head == root ? Vector3.up : name == "Mortar" ? new Vector3(0f, 0.78f, 0.62f) : Vector3.forward);
            root.gameObject.SetActive(false);
            return root.gameObject;
        }

        /// <summary>MuzzlePoint: the middle of whatever sticks out furthest that way.</summary>
        static void Muzzle(Transform root, Vector3 way)
        {
            var points = new List<Vector3>();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                foreach (var vertex in filter.sharedMesh.vertices) points.Add(root.InverseTransformPoint(filter.transform.TransformPoint(vertex)));
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (var vertex in skin.sharedMesh.vertices) points.Add(root.InverseTransformPoint(skin.transform.TransformPoint(vertex)));
            float reach = points.Max(p => Vector3.Dot(p, way));
            var tip = points.Where(p => Vector3.Dot(p, way) > reach - 0.005f).ToArray();
            Node("MuzzlePoint", root).localPosition = tip.Aggregate(Vector3.zero, (sum, p) => sum + p) / tip.Length;
        }

        /// <summary>
        /// The downloaded model of this name, if there is one, with its textures on the hull shader (so damage, tint and
        /// lighting work): Name.fbx or .prefab beside Name_BaseColor, _Normal, _ORM and _Emission.png. A model with several
        /// materials names its textures Name_Material_BaseColor and so on.
        /// </summary>
        static GameObject Hero(string name, Transform socket)
        {
            var asset = new[] { "prefab", "fbx" }.Select(ending => AssetDatabase.LoadAssetAtPath<GameObject>($"{Heroes}/{name}.{ending}")).FirstOrDefault(a => a != null);
            if (asset == null) return null;
            var go = (GameObject)Object.Instantiate(asset, socket, false);
            if (go.GetComponentsInChildren<Renderer>(true).All(r => r.sharedMaterials.All(m => m != null && m.name.StartsWith("CZ_")))) return Palettes(go, name);
            foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
                renderer.sharedMaterials = renderer.sharedMaterials.Select(slot =>
                {
                    string own = $"{name}_{(slot != null ? slot.name : "")}";
                    return HeroMaterial(File($"{own}_BaseColor") != null ? own : File($"{name}_BaseColor") != null ? name : slot.name);
                }).ToArray();
            return go;
        }

        static Texture2D File(string name) => new[] { "png", "jpg" }.Select(ending => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Heroes}/{name}.{ending}")).FirstOrDefault(t => t != null);

        static Material HeroMaterial(string name)
        {
            var material = Material("Hero_" + name, "CoreZero/Hull");
            if (reflecting.Contains(material)) return material;
            reflecting.Add(material);
            material.EnableKeyword("_HERO");
            foreach (var (slot, ending) in new[] { ("_BaseMap", "BaseColor"), ("_BumpMap", "Normal"), ("_OrmMap", "ORM"), ("_EmissionMap", "Emission") })
            {
                var texture = File($"{name}_{ending}");
                if (texture != null && ending != "BaseColor" && ending != "Emission") // these two hold numbers, not colours
                {
                    var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
                    var type = ending == "Normal" ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    if (importer.textureType != type || importer.sRGBTexture)
                    {
                        importer.textureType = type;
                        importer.sRGBTexture = false;
                        importer.SaveAndReimport();
                        texture = File($"{name}_{ending}");
                    }
                }
                material.SetTexture(slot, texture);
            }
            return material;
        }

        static GameObject Model(string name, Transform parent)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/{name}.fbx");
            if (asset == null) throw new System.IO.FileNotFoundException($"Model {name}.fbx is missing; run ArtSource/render_export.py.");
            var go = (GameObject)Object.Instantiate(asset, parent, false);
            go.name = name;
            return Palettes(go, name);
        }

        /// <summary>Models coloured from the palette: bake the colours in, and give light its own materials.</summary>
        static GameObject Palettes(GameObject go, string name)
        {
            foreach (var filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name == "Window") // keeps its own mesh, for the coordinates on it
                {
                    var pane = filter.GetComponent<MeshRenderer>();
                    pane.sharedMaterial = window;
                    pane.shadowCastingMode = ShadowCastingMode.Off;
                    continue;
                }
                var source = filter.sharedMesh;
                if (!baked.TryGetValue(source, out var mesh))
                    baked[source] = mesh = Bake($"{name}_{filter.name}", name == "Reactor", filter);
                var renderer = filter.GetComponent<MeshRenderer>();
                Assign(filter, mesh, renderer);
                var light = filter.name == "Glass" ? glass : filter.name == "Plasma" ? plasma : filter.name == "Field" ? field : name == "LightShaft" ? shaft : null;
                if (light == null) continue;
                renderer.sharedMaterial = light;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            return go;
        }

        static void Assign(MeshFilter filter, Mesh mesh, MeshRenderer renderer)
        {
            filter.sharedMesh = mesh;
            renderer.sharedMaterials = new[] { hull };
        }

        /// <summary>Write each material's look into the vertices, so one material serves every model.</summary>
        static Mesh Bake(string name, bool reactor, MeshFilter filter)
        {
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var colours = new List<Color>();
            var surfaces = new List<Vector4>(); // metallic, roughness, texture layer, worn chamfer
            var emissions = new List<Vector4>();
            var triangles = new List<int>();
            var source = filter.sharedMesh;
            var vertices = source.vertices;
            var sourceNormals = source.normals;
            var occlusion = source.colors;
            var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                string key = materials[sub].name.Replace("CZ_", "");
                var look = Palette.FirstOrDefault(p => p.name == key);
                if (look.name == null) throw new System.InvalidOperationException($"{name} uses {key}, which is not in the palette.");
                bool building = Architecture(name);
                ColorUtility.TryParseHtmlString(building && WallColours.TryGetValue(look.name, out var dark) ? dark : look.colour, out var colour);
                colour = colour.linear;
                var map = new Dictionary<int, int>();
                foreach (int old in source.GetTriangles(sub))
                {
                    if (!map.TryGetValue(old, out int index))
                    {
                        map[old] = index = positions.Count;
                        positions.Add(vertices[old]);
                        normals.Add(sourceNormals[old]);
                        colours.Add(new Color(colour.r, colour.g, colour.b, occlusion.Length > 0 ? occlusion[old].r : 1f));
                        float layer = look.name == "Grate" ? 5 : look.name == "Carbon" ? 6 : look.name == "Rubber" ? 3 : look.name == "Alloy" || look.name == "Gold" || look.name == "Copper" ? 1
                            : look.name == "Plate2" && building ? 1 : look.name.StartsWith("Plate") && building || look.name == "Slate" || look.name == "White" || look.name == "Trim" ? 2 : 0;
                        if (Handheld(name) && layer < 4f) layer += 0.5f;
                        surfaces.Add(new Vector4(building ? 0.6f : look.metallic, building ? 0.52f : look.roughness, layer, occlusion.Length > 0 && look.emission == 0f ? occlusion[old].g : 0f));
                        Vector4 glow = (Vector4)(colour * look.emission * (name.StartsWith("Core") ? 0.4f : 1f)); // cores keep their hue
                        glow.w = reactor && look.name == "Cyan" ? 1f : 0f;
                        emissions.Add(glow);
                    }
                    triangles.Add(index);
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

        /// <summary>ACES and bloom for PCVR. Quest has no post pass: Hull.shader applies the same curve itself.</summary>
        static void BuildLook()
        {
            const string path = Generated + "/Bloom.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.25f); // about 1.6 linear: lit metal stays under it, emissives of 3.5 and up pass
            bloom.intensity.Override(1.6f);
            bloom.scatter.Override(0.68f);
            profile.Add<ColorAdjustments>(true).postExposure.Override(0.55f); // the filmic curve darkens the mid-tones
            foreach (var part in profile.components) AssetDatabase.AddObjectToAsset(part, profile);
            var volume = new GameObject("Look").AddComponent<Volume>();
            volume.sharedProfile = profile;
            Camera.main.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }
    }
}
