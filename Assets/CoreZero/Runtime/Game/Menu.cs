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
            public Mesh Panel; // null for the arrows, which only scale on hover
            public Vector2 Size;
            public float Cut;
            public Action Press;
            public float Hover;
        }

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
                Draw.Tint(lasers[i], Ui.TealBright, 0.1f);
                dots[i] = Ui.Node("dot", anchor);
                Ui.Box(dots[i], 0f, 0f, 0.016f, 0.016f, 0.005f, Color.white, 9);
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
                if (b.Panel != null) Ui.Highlight(b.Panel, b.Size, b.Cut, hover);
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
            // Every screen is the same terminal, so moving between them only swaps what is on it.
            Ui.Terminal(root, 1.18f, 0.83f, Ui.Backdrop);
            Ui.Box(root, 0f, -0.19f, 0.9f, 0.005f, 0f, Ui.Ink, 5);
            switch (Current)
            {
                case Screen.Title:
                    Header("COREZERO", null);
                    Card("Controls", "controls", -0.31f, "CONTROLS", "HOW TO PLAY", () => Show(Screen.Controls));
                    Card("Launch", "launch", 0f, "LAUNCH", "WAVES : " + Balance.Waves, Close);
                    Card("Settings", "settings", 0.31f, "SETTINGS", "COMFORT + SOUND", () => Show(Screen.Settings));
                    Bar("Quit", 0f, 0.46f, "QUIT TO DESKTOP", Application.Quit);
                    break;
                case Screen.Pause:
                    Header("PAUSED", $"WAVE {sim.Wave} / {Balance.Waves}");
                    Card("Controls", "controls", -0.31f, "CONTROLS", "HOW TO PLAY", () => Show(Screen.Controls));
                    Card("Resume", "launch", 0f, "RESUME", $"WAVE : {sim.Wave}", Close);
                    Card("Settings", "settings", 0.31f, "SETTINGS", "COMFORT + SOUND", () => Show(Screen.Settings));
                    Bar("Restart", -0.23f, 0.43f, "RESTART RUN", () => Reload(true));
                    Bar("Main menu", 0.23f, 0.43f, "MAIN MENU", () => Reload(false));
                    break;
                case Screen.Settings:
                    Header("SETTINGS", "COMFORT / SOUND");
                    Picture("settings", "COMFORT", "AND SOUND");
                    Setting("turn", 0, "TURNING", player.smoothTurn ? "SMOOTH" : "SNAP 30°", "smoothTurn", 2);
                    Setting("vignette", 1, "VIGNETTE", PlayerPrefs.GetInt("vignetteOff") == 0 ? "ON" : "OFF", "vignetteOff", 2);
                    Setting("volume", 2, "VOLUME", (4 - PlayerPrefs.GetInt("quiet")) * 25 + "%", "quiet", 5);
                    Setting("fps", 3, "FRAME RATE", PlayerPrefs.GetInt("fps") == 1 ? "SHOWN" : "HIDDEN", "fps", 2);
                    BackArrow();
                    break;
                case Screen.Controls:
                    Header("CONTROLS", "HOW TO PLAY");
                    Picture("controls", "HANDS", "ZERO GRAVITY");
                    string[,] binds =
                    {
                        { "GRIP", "push off, take, carry" }, { "HIP / SHOULDER", "draw gun or saber" },
                        { "TRIGGER", "fire; light the saber" }, { "X / A", "wrist thruster" }, { "Y / B", "boost where you look" },
                        { "BOTH STICKS", "click to brake; right turns" }, { "TOUCH BUTTON", "start round; detonate" },
                        { "PLUG, THEN PART", "unwire before pulling" }, { "TWIST A KNOB", "targeting, shop pages" },
                        { "HOLD A WEAPON", "repair it" }, { "THROW A CELL", "overdrive or mend core" }, { "MENU", "pause (or stick down)" },
                    };
                    for (int i = 0; i < binds.GetLength(0); i++)
                    {
                        float y = 0.215f - i * 0.0348f;
                        Ui.Box(root, 0.156f, y, 0.588f, 0.031f, 0f, Ui.Row, 5);
                        Ui.Text(root, binds[i, 0], 0.022f, -0.126f, y, Ui.TealBright, TextAlignmentOptions.Left);
                        Ui.Text(root, binds[i, 1], 0.022f, 0.44f, y, Color.white, TextAlignmentOptions.Right);
                    }
                    BackArrow();
                    break;
                case Screen.Results:
                    bool won = sim.Phase == Phase.Won;
                    Header(won ? "CORE SECURED" : "CORE LOST", "RUN REVIEW");
                    Picture("launch", won ? "VICTORY" : "DEFEAT", $"WAVE : {sim.Wave}");
                    Stat(0, "WAVE REACHED", $"{sim.Wave} / {Balance.Waves}");
                    Stat(1, "WEAPONS STANDING", sim.Turrets.Count.ToString());
                    Stat(2, "FLUX BANKED", sim.Flux.ToString());
                    Stat(3, "REACTOR", Mathf.RoundToInt(100f * sim.Reactor / sim.ReactorMax) + "%");
                    Bar("Retry", -0.23f, 0.43f, "RETRY", () => Reload(true));
                    Bar("Main menu", 0.23f, 0.43f, "MAIN MENU", () => Reload(false));
                    break;
            }
        }

        // Positions are measured from the Echo VR screens: one reference pixel is 1.27 mm.
        void Header(string title, string crumb) => Ui.Header(root, title, crumb, -0.42f, 0.45f, 0.275f);

        Button Make(string id, Vector2 size, Vector3 at, Action press)
        {
            var button = new Button { Id = id, Size = size, Press = press, Root = Ui.Node(id, root, at) };
            buttons.Add(button);
            return button;
        }

        void Surface(Button button, string art, Color tint, float cut)
        {
            button.Cut = cut;
            button.Panel = Ui.Card(button.Root, button.Size, art, tint, cut).GetComponent<MeshFilter>().sharedMesh;
        }

        void Card(string id, string art, float x, string title, string note, Action press)
        {
            var card = Make(id, new Vector2(0.282f, 0.398f), new Vector3(x, 0.027f, -0.006f), press);
            Surface(card, art, Color.white, 0.026f);
            Ui.Text(card.Root, title, 0.042f, 0f, -0.131f, Color.white);
            Ui.Text(card.Root, note, 0.024f, 0f, -0.167f, Ui.Note);
        }

        /// <summary>The same card, as a picture beside the rows.</summary>
        void Picture(string art, string title, string note)
        {
            var node = Ui.Node("picture", root, new Vector3(-0.309f, 0.027f, -0.006f));
            Ui.Card(node, new Vector2(0.282f, 0.398f), art, Color.white, 0.026f);
            Ui.Text(node, title, 0.042f, 0f, -0.131f, Color.white);
            Ui.Text(node, note, 0.024f, 0f, -0.167f, Ui.Note);
        }

        void Bar(string id, float x, float width, string text, Action press)
        {
            var bar = Make(id, new Vector2(width, 0.052f), new Vector3(x, -0.275f, -0.006f), press);
            Surface(bar, "bar", Ui.Bar_.linear, 0.008f);
            Ui.Text(bar.Root, text, 0.03f, 0f, 0f, Color.white);
        }

        static float RowY(int row) => 0.199f - row * 0.07f;

        void Stat(int row, string name, string value)
        {
            Ui.Box(root, 0.156f, RowY(row), 0.588f, 0.054f, 0f, Ui.Row, 5);
            Ui.Text(root, name, 0.026f, -0.12f, RowY(row), Color.white, TextAlignmentOptions.Left);
            Ui.Text(root, value, 0.026f, 0.33f, RowY(row), Color.white);
        }

        /// <summary>Black row, "name ◀ value ▶". The row and the right arrow step forward, the left arrow back.</summary>
        void Setting(string id, int row, string name, string value, string key, int choices)
        {
            Action Turn(int by) => () =>
            {
                PlayerPrefs.SetInt(key, (PlayerPrefs.GetInt(key) + by + choices) % choices);
                PlayerPrefs.Save();
                ApplySettings();
                Build();
            };
            var line = Make(id, new Vector2(0.588f, 0.054f), new Vector3(0.156f, RowY(row), -0.006f), Turn(1));
            Surface(line, "row", Ui.Row.linear, 0f);
            Ui.Text(line.Root, name, 0.026f, -0.276f, 0f, Color.white, TextAlignmentOptions.Left);
            Ui.Text(line.Root, value, 0.026f, 0.174f, 0f, Color.white);
            // Volume is stored as steps of quietness, so its arrows run the other way.
            int direction = key == "quiet" ? -1 : 1;
            Arrow(id + "<", 0.156f + 0.082f, RowY(row), -1f, 0.024f, Ui.Note, Turn(-direction));
            Arrow(id + ">", 0.156f + 0.266f, RowY(row), 1f, 0.024f, Ui.Note, Turn(direction));
        }

        void Arrow(string id, float x, float y, float facing, float height, Color colour, Action press)
        {
            var arrow = Make(id, new Vector2(height * 1.6f, height * 1.8f), new Vector3(x, y, -0.007f), press);
            float w = height * 0.4f * facing;
            Ui.Poly(arrow.Root, colour, 7, new Vector2(w, 0f), new Vector2(-w, height / 2f), new Vector2(-w, -height / 2f));
        }

        /// <summary>The tall triangle left of the card goes back, as on the Echo screens.</summary>
        void BackArrow() => Arrow("Back", -0.502f, 0.027f, -1f, 0.11f, Ui.Ink, Back);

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
