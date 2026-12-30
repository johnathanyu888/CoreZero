using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CoreZero
{
    public enum Screen { Title, Pause, Settings, Controls, Results }

    /// <summary>The menu stack: point a controller and pull the trigger. The game is frozen while any screen is open.</summary>
    public class Menu
    {
        static bool skipTitle; // set by Restart so a retry drops straight into the run

        class Button
        {
            public string Id;
            public Transform Root;
            public Mesh Panel;
            public Vector2 Size;
            public float Cut = Menu.Cut;
            public Action Press;
            public float Hover;
        }

        const float Cut = 0.022f;
        readonly Defense defense;
        readonly PlayerRig player;
        readonly Material glow;
        readonly Stack<Screen> stack = new Stack<Screen>();
        readonly List<Button> buttons = new List<Button>();
        readonly LineRenderer[] lasers = new LineRenderer[2];
        readonly Transform[] dots = new Transform[2];
        readonly bool[] wasPressed = { true, true }, blocked = new bool[2];
        Transform root, anchor;
        float age, pauseHold;
        bool wasMenu = true;

        public bool Open => stack.Count > 0;
        public Screen Current => stack.Peek();

        public Menu(Defense owner, Material glowMaterial)
        {
            defense = owner;
            player = owner.player;
            glow = glowMaterial;
            anchor = Ui.Node("Menus", owner.transform);
            for (int i = 0; i < 2; i++)
            {
                lasers[i] = Draw.Line(anchor, glow, 0.004f);
                lasers[i].sortingOrder = 9;
                Draw.Tint(lasers[i], Ui.Cyan, 0.1f);
                dots[i] = Ui.Draw(anchor, Icon.Core, 0.018f, Ui.White, order: 9);
                lasers[i].enabled = false;
                dots[i].gameObject.SetActive(false);
            }
            ApplySettings();
        }

        /// <summary>Called once in play mode: the title screen, unless this load is a retry.</summary>
        public void Boot()
        {
            if (!skipTitle) Show(Screen.Title);
            skipTitle = false;
        }

        public void Show(Screen screen)
        {
            if (!Open) Place();
            stack.Push(screen);
            Build();
        }

        public void Back()
        {
            if (stack.Count > 0) stack.Pop();
            Build();
        }

        public void Close()
        {
            stack.Clear();
            Build();
        }

        /// <summary>Returns true while the game must stay frozen. Otherwise masks buttons still held from a menu.</summary>
        public bool Step(float dt, ref HandInput left, ref HandInput right)
        {
            // Left menu button, or (for controllers without one) holding the left stick down.
            pauseHold = left.stickY < -0.8f ? pauseHold + dt : 0f;
            bool menu = left.menu || pauseHold > 0.8f;
            if (menu && !wasMenu)
            {
                if (!Open) Show(Screen.Pause);
                else if (Current == Screen.Pause) Close();
                else if (Current != Screen.Title && Current != Screen.Results) Back();
            }
            wasMenu = menu;

            if (!Open)
            {
                Mask(0, ref left);
                Mask(1, ref right);
                return false;
            }

            age += dt;
            root.localScale = Ui.Unfold(age * 3f);
            for (int k = 0; k < buttons.Count; k++)
            {
                var b = buttons[k];
                float hover = 0f;
                if (b.Hover > 0f) hover = b.Hover = Mathf.Max(0f, b.Hover - dt * 5f);
                float grown = Ui.Back((age - 0.12f - k * 0.06f) * 5f);
                b.Root.localScale = Vector3.one * (grown * (1f + 0.05f * hover));
                Ui.Highlight(b.Panel, b.Size, b.Cut, hover);
            }
            Point(0, left);
            Point(1, right);
            return true;
        }

        void Mask(int i, ref HandInput hand)
        {
            if (!blocked[i]) return;
            if (!hand.trigger && !hand.grip) blocked[i] = false;
            hand.trigger = hand.grip = false;
        }

        void Point(int i, HandInput hand)
        {
            if (!Open) return; // the other hand just closed the menu
            var rig = player.transform;
            Vector3 from = rig.TransformPoint(hand.position), direction = rig.rotation * hand.rotation * Vector3.forward;
            bool pressed = hand.trigger || hand.grip;
            bool click = pressed && !wasPressed[i];
            wasPressed[i] = pressed;
            if (pressed) blocked[i] = true;

            float length = 1.6f;
            Button over = null;
            if (new Plane(root.forward, root.position).Raycast(new Ray(from, direction), out float distance) && distance < 3f)
            {
                length = distance;
                Vector3 hit = from + direction * distance;
                foreach (var b in buttons)
                {
                    Vector3 local = b.Root.parent.InverseTransformPoint(hit) - b.Root.localPosition;
                    if (Mathf.Abs(local.x) < b.Size.x / 2f && Mathf.Abs(local.y) < b.Size.y / 2f) over = b;
                }
                dots[i].position = hit;
                dots[i].rotation = root.rotation;
            }
            dots[i].gameObject.SetActive(length == distance);
            lasers[i].enabled = true;
            lasers[i].SetPosition(0, from + direction * 0.06f);
            lasers[i].SetPosition(1, from + direction * length);

            if (over == null) return;
            over.Hover = 1f;
            if (click) over.Press();
        }

        /// <summary>World position of a button on the open screen, for pointing tests and captures.</summary>
        public Vector3 ButtonPosition(string id) => buttons.Find(b => b.Id == id).Root.position;

        void Place()
        {
            var head = player.head;
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward == Vector3.zero) forward = Vector3.forward;
            anchor.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            menuPose = new Pose(head.position + forward * 1.15f - Vector3.up * 0.05f, Quaternion.LookRotation(forward));
        }

        Pose menuPose;

        // ---------------------------------------------------------------- screens

        void Build()
        {
            if (root != null)
            {
                root.gameObject.SetActive(false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(root.gameObject);
                else UnityEngine.Object.DestroyImmediate(root.gameObject);
                root = null;
            }
            buttons.Clear();
            defense.view.SetHud(!Open);
            for (int i = 0; i < 2; i++)
            {
                lasers[i].enabled = false;
                dots[i].gameObject.SetActive(false);
                wasPressed[i] = true; // a held trigger must be released before it clicks again
            }
            if (!Open) return;

            age = 0f;
            root = Ui.Node("Screen " + Current, anchor);
            root.SetPositionAndRotation(menuPose.position, menuPose.rotation);
            root.localScale = Ui.Unfold(0f);
            var sim = defense.Sim;
            switch (Current)
            {
                case Screen.Title:
                    Title();
                    break;
                case Screen.Pause:
                    Frame(new Vector2(0.68f, 0.82f), "PAUSED", $"WAVE {sim.Wave} OF {Balance.Waves}", Ui.Cyan, 0.06f);
                    Add("Resume", Icon.Play, 0.13f, Close);
                    Add("Restart", Icon.Retry, 0.04f, () => Reload(true));
                    Add("Settings", Icon.Gear, -0.05f, () => Show(Screen.Settings));
                    Add("Controls", Icon.Help, -0.14f, () => Show(Screen.Controls));
                    Add("Main menu", Icon.Back, -0.23f, () => Reload(false));
                    break;
                case Screen.Settings:
                    Frame(new Vector2(0.72f, 0.8f), "SETTINGS", "COMFORT AND SOUND", Ui.Cyan, 0.055f);
                    Setting("turn", Icon.Spin, 0.12f, "Turning: " + (player.smoothTurn ? "smooth" : "snap 30°"), "smoothTurn", 2);
                    Setting("vignette", Icon.Armour, 0.03f, "Vignette: " + (PlayerPrefs.GetInt("vignetteOff") == 0 ? "on" : "off"), "vignetteOff", 2);
                    Setting("volume", Icon.Wave, -0.06f, "Volume: " + (4 - PlayerPrefs.GetInt("quiet")) * 25 + "%", "quiet", 5);
                    Setting("fps", Icon.Overdrive, -0.15f, "Frame rate readout: " + (PlayerPrefs.GetInt("fps") == 1 ? "on" : "off"), "fps", 2);
                    Add("Back", Icon.Back, -0.28f, Back);
                    break;
                case Screen.Controls:
                    Frame(new Vector2(0.92f, 0.84f), "CONTROLS", null, Ui.Cyan, 0.055f);
                    var list = Draw.Label(root, 0.033f, Ui.White, overlay: true, align: TextAlignmentOptions.TopLeft, width: 0.84f);
                    list.transform.localPosition = new Vector3(0f, 0.25f, -0.005f);
                    list.text = "<color=#00E5FF>Grip</color>  push off walls and rings, grab cells and leeches\n" +
                                "<color=#00E5FF>Trigger</color>  palm blaster; on a damaged turret, repair\n" +
                                "<color=#00E5FF>X / A</color>  wrist thruster\n" +
                                "<color=#00E5FF>Y / B</color>  boost where you look\n" +
                                "<color=#00E5FF>Both sticks click</color>  brake\n" +
                                "<color=#00E5FF>Right stick</color>  turn\n" +
                                "<color=#00E5FF>Left stick up</color>  build palette; grab a pod and throw it\n" +
                                "<color=#00E5FF>Throw a cell</color>  overdrive a turret or mend the core\n" +
                                "<color=#00E5FF>Menu button</color>  pause (or hold left stick down)";
                    Add("Back", Icon.Back, -0.32f, Back);
                    break;
                case Screen.Results:
                    bool won = sim.Phase == Phase.Won;
                    Frame(new Vector2(0.74f, 0.74f), won ? "CORE SECURED" : "CORE LOST", $"WAVE {sim.Wave} OF {Balance.Waves}",
                          won ? Ui.Cyan : Ui.Crimson, 0.06f);
                    Ui.Draw(root, won ? Icon.Core : Icon.Warning, 0.13f, won ? Ui.Cyan : Ui.Crimson, new Vector3(0f, 0.08f, -0.004f));
                    var stats = Draw.Label(root, 0.032f, Ui.White, overlay: true);
                    stats.transform.localPosition = new Vector3(0f, -0.04f, -0.005f);
                    stats.text = $"Turrets standing {sim.Turrets.Count}   Flux {sim.Flux}";
                    Add("Retry", Icon.Retry, -0.14f, () => Reload(true));
                    Add("Main menu", Icon.Back, -0.23f, () => Reload(false));
                    break;
            }
        }

        // Measured from the Echo VR "Choose Experience" screen: one reference pixel is 1.27 mm.
        static readonly Color Backdrop = new Color32(148, 165, 181, 255), Ink = new Color32(46, 46, 49, 255),
            Teal = new Color32(42, 150, 156, 255), Shell = new Color32(52, 64, 78, 255), Red = new Color32(150, 40, 44, 255);

        void Title()
        {
            // Terminal housing around a pale screen, after the Echo lobby touchscreens.
            Box(0f, 0f, 1.18f, 0.83f, 0.07f, Shell, -3);
            Box(0f, 0.397f, 0.9f, 0.012f, 0.005f, Red, -2);
            Box(0f, -0.008f, 1.1f, 0.74f, 0.045f, Backdrop, -2);

            // Slanted header tab between teal slashes, then thin rules above and below the cards.
            Tab(-0.42f, -0.02f, 0.252f, 0.298f, Ink);
            Tab(-0.455f, -0.43f, 0.276f, 0.298f, Teal);
            Tab(-0.012f, 0.008f, 0.252f, 0.298f, Teal);
            Tab(0.018f, 0.038f, 0.252f, 0.298f, Teal);
            Box(0f, 0.248f, 0.9f, 0.005f, 0f, Ink, -1);
            Box(0f, -0.19f, 0.9f, 0.005f, 0f, Ink, -1);
            Text("COREZERO", 0.045f, -0.368f, 0.275f, Color.white, TextAlignmentOptions.Left);

            Card("Controls", "controls", -0.31f, "CONTROLS", "HOW TO PLAY", () => Show(Screen.Controls));
            Card("Launch", "launch", 0f, "LAUNCH", "WAVES : " + Balance.Waves, Close);
            Card("Settings", "settings", 0.31f, "SETTINGS", "COMFORT + SOUND", () => Show(Screen.Settings));

            var size = new Vector2(0.46f, 0.052f);
            var quit = new Button { Id = "Quit", Size = size, Cut = 0.008f, Press = Application.Quit, Root = Ui.Node("Quit", root, new Vector3(0f, -0.275f, -0.006f)) };
            quit.Panel = Ui.Card(quit.Root, size, null, ((Color)new Color32(86, 96, 112, 255)).linear, quit.Cut);
            Text("QUIT TO DESKTOP", 0.03f, 0f, 0f, Color.white, parent: quit.Root);
            buttons.Add(quit);
        }

        void Card(string id, string art, float x, string title, string note, Action press)
        {
            var size = new Vector2(0.282f, 0.398f);
            var card = new Button { Id = id, Size = size, Cut = 0.026f, Press = press, Root = Ui.Node(id, root, new Vector3(x, 0.027f, -0.006f)) };
            card.Panel = Ui.Card(card.Root, size, art, Color.white, card.Cut);
            Text(title, 0.042f, 0f, -0.131f, Color.white, parent: card.Root);
            Text(note, 0.025f, 0f, -0.167f, new Color(0.72f, 0.74f, 0.82f), parent: card.Root);
            buttons.Add(card);
        }

        void Text(string text, float height, float x, float y, Color colour, TextAlignmentOptions align = TextAlignmentOptions.Center, Transform parent = null)
        {
            var label = Draw.Label(parent != null ? parent : root, height, colour, overlay: true, align: align, width: 0.4f);
            if (align == TextAlignmentOptions.Left) x += 0.2f;
            label.transform.localPosition = new Vector3(x, y, -0.004f);
            label.characterSpacing = 6f;
            label.text = text;
        }

        void Tab(float left, float right, float bottom, float top, Color colour)
        {
            float lean = top - bottom;
            Ui.Poly(root, colour, -1, new Vector2(left, bottom), new Vector2(left + lean, top), new Vector2(right + lean, top), new Vector2(right, bottom));
        }

        /// <summary>A rectangle with the top-left and bottom-right corners clipped.</summary>
        void Box(float x, float y, float w, float h, float cut, Color colour, int order)
        {
            float l = x - w / 2f, r = x + w / 2f, b = y - h / 2f, t = y + h / 2f;
            Ui.Poly(root, colour, order, new Vector2(l, b), new Vector2(l, t - cut), new Vector2(l + cut, t),
                    new Vector2(r, t), new Vector2(r, b + cut), new Vector2(r - cut, b));
        }

        void Frame(Vector2 size, string title, string subtitle, Color accent, float titleSize)
        {
            Ui.Panel(root, size, accent, 0.06f);
            float top = size.y / 2f;
            var head = Draw.Label(root, titleSize, Ui.White, title: true, overlay: true);
            head.transform.localPosition = new Vector3(0f, top - 0.09f, -0.005f);
            head.characterSpacing = 8f;
            head.text = title;
            Ui.Bar(root, new Vector2(size.x * 0.7f, 0.003f), accent, new Vector3(-size.x * 0.35f, top - 0.15f, -0.004f), 1);
            if (subtitle == null) return;
            var sub = Draw.Label(root, 0.028f, accent, overlay: true);
            sub.transform.localPosition = new Vector3(0f, top - 0.185f, -0.005f);
            sub.characterSpacing = 20f;
            sub.text = subtitle;
        }

        void Add(string id, Icon icon, float y, Action press, string text = null)
        {
            var size = new Vector2(0.48f, 0.072f);
            var button = new Button { Id = id, Size = size, Press = press, Root = Ui.Node(id, root, new Vector3(0f, y, -0.006f)) };
            button.Panel = Ui.Panel(button.Root, size, Ui.Cyan, Cut, 1);
            Ui.Draw(button.Root, icon, 0.042f, Ui.Cyan, new Vector3(-size.x / 2f + 0.048f, 0f, -0.002f));
            var label = Draw.Label(button.Root, 0.036f, Ui.White, overlay: true);
            label.transform.localPosition = new Vector3(0.022f, 0f, -0.003f);
            label.text = text ?? id.ToUpperInvariant();
            buttons.Add(button);
        }

        void Setting(string id, Icon icon, float y, string text, string key, int choices) =>
            Add(id, icon, y, () =>
            {
                PlayerPrefs.SetInt(key, (PlayerPrefs.GetInt(key) + 1) % choices);
                PlayerPrefs.Save();
                ApplySettings();
                Build();
            }, text);

        void ApplySettings()
        {
            player.smoothTurn = PlayerPrefs.GetInt("smoothTurn") == 1;
            AudioListener.volume = (4 - PlayerPrefs.GetInt("quiet")) / 4f;
            var hud = player.GetComponent<ComfortHud>();
            if (hud == null) return;
            hud.strength = PlayerPrefs.GetInt("vignetteOff") == 1 ? 0f : 0.85f;
            if (hud.readout != null) hud.readout.gameObject.SetActive(PlayerPrefs.GetInt("fps") == 1);
        }

        static void Reload(bool straightIn)
        {
            skipTitle = straightIn;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
