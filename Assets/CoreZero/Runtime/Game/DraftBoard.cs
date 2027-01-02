using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CoreZero
{
    /// <summary>
    /// Three augment cards in the air over the control deck, after the level-up cards of Deep Rock Galactic: Survivor: amber title tab,
    /// picture, lit stat plate, one line of text, and cyan corner brackets round the one you point at. Touch one, or point and pull.
    /// </summary>
    public class DraftBoard
    {
        class Card
        {
            public Transform Root, Brackets;
            public TextMeshPro Name, Stat, Text;
            public Material Picture;
            public float Hover;
        }

        static readonly Vector3 At = new Vector3(0f, 0.3f, 5.95f);
        static readonly Vector2 Size = new Vector2(0.42f, 0.6f);
        const float Apart = 0.5f;

        readonly Defense defense;
        readonly Transform root;
        readonly TextMeshPro title;
        readonly Card[] cards = new Card[3];
        readonly int[] over = { -1, -1 };
        readonly LineRenderer[] rays = new LineRenderer[2];
        readonly bool[] was = { true, true }; // a trigger already down when the cards come up must be let go first
        readonly List<Augment> shown = new List<Augment>();
        float age;

        public bool Open => root.gameObject.activeSelf;
        public Vector3 CardPosition(int i) => cards[i].Root.position;

        public DraftBoard(Defense owner, Material glow)
        {
            defense = owner;
            root = Ui.Node("Augment Draft", owner.view.transform, At);
            Ui.Glass(root, new Vector2(0.86f, 0.11f), 0.02f, Ui.GlassBody, 1, "HoloButton", new Vector3(0f, 0.45f, 0.004f));
            title = Ui.Label(root, 0.07f, 0f, 0.45f, Ui.White, TextAlignmentOptions.Center, 1.4f);
            title.text = "CHOOSE AN AUGMENT";
            Ui.Glass(root, new Vector2(0.34f, 0.003f), 0f, Ui.TealBright.linear, 2, "HoloBar", new Vector3(0f, 0.515f, 0f));
            for (int i = 0; i < 3; i++)
            {
                var c = cards[i] = new Card { Root = Ui.Node("card", root, new Vector3((i - 1) * Apart, 0f, i == 1 ? 0.06f : 0f)) };
                c.Root.localRotation = Quaternion.Euler(0f, (i - 1) * 14f, 0f); // turned in towards you
                Ui.Glass(c.Root, Size, 0.02f, Ui.GlassBody, 1, "HoloButton");
                Ui.Glass(c.Root, new Vector2(Size.x + 0.02f, 0.075f), 0.018f, new Color(1f, 0.36f, 0.02f, 1f), 3, "HoloBar", new Vector3(0f, 0.275f, -0.004f));
                c.Name = Ui.Label(c.Root, 0.036f, 0f, 0.275f, new Color(0.02f, 0.02f, 0.03f), TextAlignmentOptions.Center, Size.x);
                var picture = Ui.Node("picture", c.Root, new Vector3(0f, 0.115f, -0.006f)).gameObject;
                picture.AddComponent<MeshFilter>().sharedMesh = Square(0.2f);
                var renderer = picture.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = c.Picture = new Material(glow);
                renderer.sortingOrder = 4;
                Ui.Glass(c.Root, new Vector2(0.32f, 0.055f), 0.01f, new Color(0.02f, 0.42f, 0.6f, 1f), 3, "HoloBar", new Vector3(0f, -0.045f, -0.004f));
                c.Stat = Ui.Label(c.Root, 0.036f, 0f, -0.045f, Ui.White, TextAlignmentOptions.Center, 0.32f);
                c.Text = Ui.Label(c.Root, 0.031f, 0f, -0.16f, Ui.White, TextAlignmentOptions.Center, 0.36f);
                c.Brackets = Ui.Node("brackets", c.Root);
                float x = Size.x / 2f + 0.03f, y = Size.y / 2f + 0.045f;
                foreach (float sx in new[] { -1f, 1f })
                    foreach (float sy in new[] { -1f, 1f })
                    {
                        Ui.Glass(c.Brackets, new Vector2(0.05f, 0.005f), 0f, Ui.TealBright.linear * 1.5f, 3, "HoloBar", new Vector3(sx * (x - 0.025f), sy * y, -0.004f));
                        Ui.Glass(c.Brackets, new Vector2(0.005f, 0.05f), 0f, Ui.TealBright.linear * 1.5f, 3, "HoloBar", new Vector3(sx * x, sy * (y - 0.025f), -0.004f));
                    }
            }
            for (int i = 0; i < 2; i++)
            {
                rays[i] = Draw.Line(owner.view.transform, glow, 0.004f);
                Draw.Tint(rays[i], Ui.TealBright, 0.1f);
                rays[i].enabled = false;
            }
            root.gameObject.SetActive(false);
        }

        static Mesh Square(float size)
        {
            float h = size / 2f;
            return new Mesh
            {
                name = "picture", vertices = new[] { new Vector3(-h, -h), new Vector3(-h, h), new Vector3(h, h), new Vector3(h, -h) },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right }, colors = new[] { Color.white, Color.white, Color.white, Color.white }, triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
        }

        /// <summary>One hand points at the cards, or touches one. True while it is on one, so its trigger does nothing else.</summary>
        public bool Point(int i, Vector3 at, Vector3 direction, bool trigger, bool busy)
        {
            int before = over[i];
            over[i] = -1;
            rays[i].enabled = false;
            bool click = trigger && !was[i];
            was[i] = trigger;
            if (!Open || busy || age < 0.4f) return false;
            for (int k = 0; k < 3 && k < shown.Count; k++)
            {
                var card = cards[k].Root;
                Vector3 near = card.InverseTransformPoint(at);
                bool touch = Inside(near) && Mathf.Abs(near.z) < 0.06f;
                if (!touch)
                {
                    if (!new Plane(card.forward, card.position).Raycast(new Ray(at, direction), out float far) || far > 4f || !Inside(card.InverseTransformPoint(at + direction * far))) continue;
                    rays[i].enabled = true;
                    rays[i].SetPosition(0, at + direction * 0.06f);
                    rays[i].SetPosition(1, at + direction * far);
                }
                over[i] = k;
                if (before != k) defense.Buzz(i, 0.15f, 0.02f);
                if (!click && !touch) return true;
                if (defense.Sim.Pick(k)) defense.Buzz(i, 0.8f, 0.12f);
                return true;
            }
            return false;
        }

        static bool Inside(Vector3 p) => Mathf.Abs(p.x) < Size.x / 2f && Mathf.Abs(p.y) < Size.y / 2f + 0.03f;

        public void Refresh(float dt)
        {
            var draft = defense.Sim.Draft;
            bool open = draft.Count > 0;
            root.gameObject.SetActive(open);
            if (!open)
            {
                shown.Clear();
                age = 0f;
                over[0] = over[1] = -1;
                rays[0].enabled = rays[1].enabled = false;
                was[0] = was[1] = true;
                return;
            }
            age += dt;
            if (shown.Count == 0)
                for (int k = 0; k < 3; k++)
                {
                    cards[k].Root.gameObject.SetActive(k < draft.Count);
                    if (k >= draft.Count) continue;
                    shown.Add(draft[k]);
                    var def = AugmentRegistry.Of(draft[k]);
                    (cards[k].Name.text, cards[k].Stat.text, cards[k].Text.text) = (def.Name, def.Stat, def.Text);
                    cards[k].Picture.mainTexture = Resources.Load<Texture2D>("UI/Augments/" + draft[k]);
                    cards[k].Picture.SetColor("_BaseColor", new Color(2.6f, 1.1f, 0.14f));
                }
            title.alpha = 0.8f + 0.2f * Mathf.Sin(Time.time * 2.5f);
            for (int k = 0; k < 3; k++)
            {
                var c = cards[k];
                bool on = over[0] == k || over[1] == k;
                c.Hover = Mathf.MoveTowards(c.Hover, on ? 1f : 0f, dt * 7f);
                c.Root.localScale = Ui.Unfold(age * 2.5f - k * 0.25f) * (1f + 0.06f * c.Hover);
                c.Brackets.gameObject.SetActive(c.Hover > 0.05f);
            }
        }

        public void Hide()
        {
            root.gameObject.SetActive(false);
            rays[0].enabled = rays[1].enabled = false;
        }
    }
}
