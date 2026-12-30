using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace CoreZero
{
    public enum Icon
    {
        Repeater, Arc, Rail, Aegis, Siphon, // same order as TurretKind
        Chain, Spin, Launch, Armour, Calibrate, Salvage, Magnet, Overdrive, // same order as Mod
        Flux, Core, Wave, Play, Gear, Quit, Retry, Back, Help, Warning
    }

    /// <summary>Panels and icons built as meshes, so they stay sharp at any distance in the headset.</summary>
    public static class Ui
    {
        public static readonly Color Cyan = new Color(0f, 0.9f, 1f), Orange = new Color(1f, 0.48f, 0f),
            White = new Color(0.9f, 0.96f, 1f), Crimson = new Color(1f, 0.16f, 0.29f);

        static Material panel;
        static Material PanelMaterial => panel != null ? panel : panel = Resources.Load<Material>("UI/Panel");
        static readonly Dictionary<(Icon, float, Color), Mesh> icons = new Dictionary<(Icon, float, Color), Mesh>();

        public static Transform Node(string name, Transform parent, Vector3 at = default)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            node.localPosition = at;
            return node;
        }

        static MeshRenderer Renderer(Transform node, Mesh mesh, int order)
        {
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = PanelMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sortingOrder = order; // back to front without relying on depth
            return renderer;
        }

        static readonly Dictionary<string, Material> cards = new Dictionary<string, Material>();

        /// <summary>A picture card from Resources/UI/Cards, or a plain bar tinted by colour when art is null.</summary>
        public static Mesh Card(Transform parent, Vector2 size, string art, Color tint, float cut, int order = 1)
        {
            string key = art ?? "";
            if (!cards.TryGetValue(key, out var material) || material == null)
            {
                cards[key] = material = new Material(Resources.Load<Material>("UI/Card"));
                if (art != null) material.mainTexture = Resources.Load<Texture2D>("UI/Cards/" + art);
                else material.SetFloat("_Fade", 0f);
            }
            var mesh = Panel(parent, size, tint, cut, order);
            parent.GetChild(parent.childCount - 1).GetComponent<MeshRenderer>().sharedMaterial = material;
            return mesh;
        }

        /// <summary>A flat convex shape; colours are given as they should appear on screen.</summary>
        public static void Poly(Transform parent, Color colour, int order, params Vector2[] points)
        {
            var shape = new Shape();
            for (int i = 2; i < points.Length; i++) shape.Triangle(points[0], points[i - 1], points[i]);
            Renderer(Node("poly", parent), shape.Build(colour.linear), order);
        }

        /// <summary>A chamfered panel, size in metres.</summary>
        public static Mesh Panel(Transform parent, Vector2 size, Color accent, float cut = 0.03f, int order = 0, Vector3 at = default)
        {
            var mesh = new Mesh { name = "panel" };
            Vector2 half = size / 2f, outer = half + Vector2.one * 0.025f; // room for the halo
            var corners = new[] { new Vector2(-outer.x, -outer.y), new Vector2(-outer.x, outer.y), new Vector2(outer.x, outer.y), new Vector2(outer.x, -outer.y) };
            var positions = new Vector3[4];
            for (int i = 0; i < 4; i++) positions[i] = corners[i];
            mesh.vertices = positions;
            mesh.uv = corners;
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            Highlight(mesh, size, cut, 0f);
            Paint(mesh, accent);
            Renderer(Node("panel", parent, at), mesh, order);
            return mesh;
        }

        public static void Highlight(Mesh panel, Vector2 size, float cut, float amount)
        {
            var shape = new Vector4(size.x / 2f, size.y / 2f, cut, amount);
            panel.SetUVs(1, new List<Vector4> { shape, shape, shape, shape });
        }

        public static void Paint(Mesh mesh, Color colour)
        {
            var colours = new Color[mesh.vertexCount];
            for (int i = 0; i < colours.Length; i++) colours[i] = colour;
            mesh.colors = colours;
        }

        /// <summary>A flat bar from its left edge, for gauges. Scale x to set the fill.</summary>
        public static Transform Bar(Transform parent, Vector2 size, Color colour, Vector3 at, int order)
        {
            var shape = new Shape();
            shape.Quad(new Vector2(0f, -size.y / 2f), new Vector2(0f, size.y / 2f), new Vector2(size.x, size.y / 2f), new Vector2(size.x, -size.y / 2f));
            var node = Node("bar", parent, at);
            Renderer(node, shape.Build(colour), order);
            return node;
        }

        public static Transform Draw(Transform parent, Icon icon, float size, Color colour, Vector3 at = default, int order = 1, bool badge = false)
        {
            var node = Node(icon.ToString(), parent, at);
            node.localScale = Vector3.one * (size / 2f);
            if (!icons.TryGetValue((icon, badge ? 1f : 0f, colour), out var mesh) || mesh == null)
            {
                var shape = new Shape();
                if (badge) shape.Loop(1.5f, 0.09f, 6, 30f);
                Glyph(shape, icon);
                icons[(icon, badge ? 1f : 0f, colour)] = mesh = shape.Build(colour);
            }
            Renderer(node, mesh, order);
            return node;
        }

        static Vector2 P(float x, float y) => new Vector2(x, y);

        static void Glyph(Shape s, Icon icon)
        {
            const float w = 0.16f;
            switch (icon)
            {
                case Icon.Repeater:
                    s.Box(0f, -0.65f, 1.3f, 0.3f); s.Box(0f, -0.25f, 0.5f, 0.55f);
                    s.Line(w, P(-0.4f, -0.1f), P(-0.4f, 0.9f)); s.Line(w, P(0.4f, -0.1f), P(0.4f, 0.9f)); s.Box(0f, 0.1f, 1f, 0.2f); break;
                case Icon.Arc:
                    s.Box(0f, -0.85f, 1.1f, 0.2f);
                    for (float y = -0.6f; y < 0.1f; y += 0.22f) s.Box(0f, y, 0.42f, 0.13f);
                    s.Ellipse(P(0f, 0.35f), 0.75f, 0.28f, w);
                    s.Line(0.1f, P(0.25f, 0.95f), P(0f, 0.7f), P(0.2f, 0.65f), P(-0.1f, 0.4f)); break;
                case Icon.Rail:
                    s.Line(w, P(-0.95f, -0.15f), P(0.55f, 0.85f)); s.Line(w, P(-0.55f, -0.55f), P(0.95f, 0.45f));
                    s.Line(0.1f, P(-0.55f, 0.15f), P(-0.15f, -0.25f)); s.Line(0.1f, P(0f, 0.5f), P(0.4f, 0.1f));
                    s.Box(-0.65f, -0.7f, 0.5f, 0.3f); break;
                case Icon.Aegis:
                    s.Arc(P(0f, -0.5f), 0.95f, w, 0f, 180f); s.Arc(P(0f, -0.5f), 0.5f, 0.1f, 0f, 180f);
                    s.Box(0f, -0.65f, 1.9f, 0.18f); s.Disc(P(0f, -0.5f), 0.16f); break;
                case Icon.Siphon:
                    s.Loop(0.45f, w, 24); s.Disc(Vector2.zero, 0.16f);
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 d = Quaternion.Euler(0f, 0f, i * 90f + 45f) * Vector2.right, n = new Vector2(-d.y, d.x);
                        s.Triangle(d * 0.62f, d * 1.05f + n * 0.22f, d * 1.05f - n * 0.22f);
                    }
                    break;
                case Icon.Chain:
                    s.Ellipse(P(-0.35f, 0f), 0.55f, 0.38f, w); s.Ellipse(P(0.35f, 0f), 0.55f, 0.38f, w); break;
                case Icon.Spin:
                case Icon.Retry:
                    s.Arc(Vector2.zero, 0.7f, w, 30f, 320f); s.Triangle(P(0.75f, 0.65f), P(0.95f, 0.05f), P(0.35f, 0.2f)); break;
                case Icon.Launch:
                    s.Triangle(P(0f, 0.95f), P(0.55f, 0.2f), P(-0.55f, 0.2f)); s.Box(0f, -0.1f, 0.34f, 0.6f);
                    s.Line(0.12f, P(-0.4f, -0.9f), P(0f, -0.55f), P(0.4f, -0.9f)); break;
                case Icon.Armour:
                    s.Line(w, P(-0.7f, 0.7f), P(0f, 0.9f), P(0.7f, 0.7f), P(0.6f, -0.2f), P(0f, -0.9f), P(-0.6f, -0.2f), P(-0.7f, 0.7f));
                    s.Box(0f, 0.1f, 0.18f, 0.7f); s.Box(0f, 0.1f, 0.6f, 0.18f); break;
                case Icon.Calibrate:
                    s.Loop(0.6f, w, 24); s.Disc(Vector2.zero, 0.15f);
                    for (int i = 0; i < 4; i++) { Vector2 d = Quaternion.Euler(0f, 0f, i * 90f) * Vector2.right; s.Line(w, d * 0.45f, d); }
                    break;
                case Icon.Salvage:
                    s.Line(w, P(-0.55f, -0.7f), P(0.55f, 0.7f)); s.Loop(0.22f, 0.12f, 16, 0f, P(-0.45f, 0.45f)); s.Loop(0.22f, 0.12f, 16, 0f, P(0.45f, -0.45f)); break;
                case Icon.Magnet:
                    s.Arc(P(0f, -0.15f), 0.55f, 0.32f, 180f, 360f);
                    s.Box(-0.55f, 0.2f, 0.32f, 0.7f); s.Box(0.55f, 0.2f, 0.32f, 0.7f);
                    s.Box(-0.55f, 0.78f, 0.32f, 0.22f); s.Box(0.55f, 0.78f, 0.32f, 0.22f); break;
                case Icon.Overdrive:
                    s.Loop(0.8f, w, 28); s.Line(w, P(0f, 0.55f), P(0f, 0f), P(0.4f, -0.2f)); break;
                case Icon.Flux:
                    s.Loop(0.85f, 0.3f, 6); s.Disc(Vector2.zero, 0.18f); break;
                case Icon.Core:
                    s.Loop(0.9f, 0.14f, 28); s.Loop(0.5f, 0.14f, 6, 30f); s.Disc(Vector2.zero, 0.2f); break;
                case Icon.Wave:
                    for (int i = -1; i <= 1; i++) s.Line(w, P(-0.7f, i * 0.55f - 0.25f), P(0f, i * 0.55f + 0.2f), P(0.7f, i * 0.55f - 0.25f));
                    break;
                case Icon.Play: s.Triangle(P(-0.5f, 0.75f), P(0.8f, 0f), P(-0.5f, -0.75f)); break;
                case Icon.Gear:
                    s.Loop(0.5f, 0.3f, 24);
                    for (int i = 0; i < 8; i++) { Vector2 d = Quaternion.Euler(0f, 0f, i * 45f) * Vector2.right; s.Line(0.26f, d * 0.55f, d * 0.92f); }
                    break;
                case Icon.Quit: s.Arc(Vector2.zero, 0.7f, w, 125f, 415f); s.Box(0f, 0.55f, 0.18f, 0.8f); break;
                case Icon.Back: s.Line(0.2f, P(0.2f, 0.7f), P(-0.55f, 0f), P(0.2f, -0.7f)); s.Line(0.2f, P(-0.5f, 0f), P(0.75f, 0f)); break;
                case Icon.Help:
                    s.Line(w, P(-0.4f, 0.4f), P(-0.25f, 0.75f), P(0.25f, 0.75f), P(0.45f, 0.4f), P(0f, 0f), P(0f, -0.35f)); s.Disc(P(0f, -0.7f), 0.16f); break;
                case Icon.Warning:
                    s.Line(w, P(0f, 0.9f), P(0.9f, -0.7f), P(-0.9f, -0.7f), P(0f, 0.9f)); s.Box(0f, 0.05f, 0.17f, 0.55f); s.Disc(P(0f, -0.43f), 0.11f); break;
            }
        }

        /// <summary>Tiny 2D triangle builder.</summary>
        class Shape
        {
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<int> triangles = new List<int>();

            public void Triangle(Vector2 a, Vector2 b, Vector2 c)
            {
                int n = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                triangles.Add(n); triangles.Add(n + 1); triangles.Add(n + 2);
            }

            public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d) { Triangle(a, b, c); Triangle(a, c, d); }
            public void Box(float x, float y, float w, float h) =>
                Quad(P(x - w / 2, y - h / 2), P(x - w / 2, y + h / 2), P(x + w / 2, y + h / 2), P(x + w / 2, y - h / 2));

            public void Line(float width, params Vector2[] points)
            {
                for (int i = 1; i < points.Length; i++)
                {
                    Vector2 d = (points[i] - points[i - 1]).normalized, n = new Vector2(-d.y, d.x) * (width / 2f);
                    Vector2 a = points[i - 1] - d * (width * 0.25f), b = points[i] + d * (width * 0.25f);
                    Quad(a - n, a + n, b + n, b - n);
                }
            }

            public void Arc(Vector2 centre, float radius, float width, float from, float to, float squash = 1f, int steps = 24)
            {
                Vector2 At(int i, float r)
                {
                    float a = Mathf.Lerp(from, to, i / (float)steps) * Mathf.Deg2Rad;
                    return centre + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r * squash);
                }
                for (int i = 0; i < steps; i++)
                    Quad(At(i, radius - width / 2), At(i, radius + width / 2), At(i + 1, radius + width / 2), At(i + 1, radius - width / 2));
            }

            public void Loop(float radius, float width, int sides, float turn = 0f, Vector2 centre = default) =>
                Arc(centre, radius, width, turn, turn + 360f, 1f, sides);
            public void Ellipse(Vector2 centre, float rx, float ry, float width) => Arc(centre, rx, width, 0f, 360f, ry / rx);
            public void Disc(Vector2 centre, float radius) => Arc(centre, radius / 2f, radius, 0f, 360f, 1f, 16);

            public Mesh Build(Color colour)
            {
                var mesh = new Mesh { name = "shape" };
                mesh.SetVertices(vertices);
                mesh.SetTriangles(triangles, 0);
                var shape = new List<Vector4>(vertices.Count);
                for (int i = 0; i < vertices.Count; i++) shape.Add(new Vector4(0f, 0f, 0f, -1f));
                mesh.SetUVs(1, shape);
                Paint(mesh, colour);
                return mesh;
            }
        }

        /// <summary>Unfold from a line with a small overshoot, t from 0 to 1.</summary>
        public static Vector3 Unfold(float t)
        {
            t = Mathf.Clamp01(t);
            return new Vector3(Back(Mathf.Clamp01(t * 1.8f)), Mathf.Max(0.02f, Back(Mathf.Clamp01(t * 1.6f - 0.6f))), 1f);
        }

        public static float Back(float t)
        {
            t = Mathf.Clamp01(t) - 1f;
            return 1f + 2.7f * t * t * t + 1.7f * t * t;
        }
    }

    public static class Draw
    {
        public static LineRenderer Line(Transform parent, Material glow, float width, int points = 2, bool loop = false)
        {
            var line = Ui.Node("line", parent).gameObject.AddComponent<LineRenderer>();
            line.sharedMaterial = glow;
            line.useWorldSpace = false;
            line.widthMultiplier = width;
            line.positionCount = points;
            line.loop = loop;
            line.shadowCastingMode = ShadowCastingMode.Off;
            return line;
        }

        public static void Tint(LineRenderer line, Color colour, float tailAlpha = 1f)
        {
            line.startColor = new Color(colour.r, colour.g, colour.b, colour.a * tailAlpha);
            line.endColor = colour;
        }

        public static LineRenderer Circle(Transform parent, Material glow, float radius, float width, Color colour, Quaternion plane, int points = 40)
        {
            var line = Line(parent, glow, width, points, true);
            for (int i = 0; i < points; i++)
            {
                float a = i * Mathf.PI * 2f / points;
                line.SetPosition(i, plane * new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
            Tint(line, colour);
            return line;
        }

        /// <summary>Latitude and longitude wire globe.</summary>
        public static Transform Globe(Transform parent, Material glow, float radius, float width, Color colour)
        {
            var root = Ui.Node("globe", parent);
            foreach (float lat in new[] { -50f, 0f, 50f })
                Circle(root, glow, radius * Mathf.Cos(lat * Mathf.Deg2Rad), width, colour, Quaternion.identity)
                    .transform.localPosition = Vector3.up * (radius * Mathf.Sin(lat * Mathf.Deg2Rad));
            for (int i = 0; i < 4; i++)
                Circle(root, glow, radius, width, colour, Quaternion.Euler(0f, i * 45f, 0f) * Quaternion.Euler(90f, 0f, 0f));
            return root;
        }

        /// <summary>SDF text. height is the letter size in metres; overlay draws it over the scene, for menus.</summary>
        public static TextMeshPro Label(Transform parent, float height, Color colour, bool title = false, bool overlay = false,
                                        TextAlignmentOptions align = TextAlignmentOptions.Center, float width = 2f)
        {
            var text = new GameObject("text").AddComponent<TextMeshPro>();
            text.transform.SetParent(parent, false);
            string font = title ? "Orbitron" : "Rajdhani";
            text.font = Resources.Load<TMP_FontAsset>($"Fonts/{font} SDF");
            if (overlay) text.fontSharedMaterial = Resources.Load<Material>($"Fonts/{font} Overlay");
            text.rectTransform.sizeDelta = new Vector2(width, 0.01f);
            text.alignment = align;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Overflow;
            text.fontSize = height * 10f;
            text.color = colour;
            text.sortingOrder = 2;
            return text;
        }
    }
}
