using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace CoreZero
{
    /// <summary>The menu kit, after the Echo VR screens (ArtSource/REFERENCES.md): terminal housing, slanted header tab,
    /// picture cards and flat rows, built as meshes so they stay sharp in the headset.</summary>
    public static class Ui
    {
        /// <summary>Destroy that also works when tests drive the scene outside Play mode.</summary>
        public static void Discard(Object thing)
        {
            if (Application.isPlaying) Object.Destroy(thing);
            else Object.DestroyImmediate(thing);
        }

        // Greys carry the layout; cyan is the only accent, red and amber only ever mean trouble.
        public static readonly Color White = new Color(0.93f, 0.97f, 1f), Note = new Color(0.6f, 0.69f, 0.78f),
            Ink = new Color32(45, 55, 68, 255), Teal = new Color32(16, 130, 156, 255), TealBright = new Color32(52, 214, 240, 255),
            Amber = new Color32(255, 138, 30, 255), Backdrop = new Color32(15, 20, 27, 255), Shell = new Color32(38, 46, 57, 255),
            Screen = new Color32(8, 12, 17, 255), Row = new Color32(24, 31, 40, 255), Bar_ = new Color32(40, 50, 62, 255),
            GlassBody = new Color(0.004f, 0.009f, 0.014f, 0.82f);

        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        static Material flat;
        static Material Flat => flat != null ? flat : flat = Resources.Load<Material>("UI/Panel");

        public static Transform Node(string name, Transform parent, Vector3 at = default)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            node.localPosition = at;
            return node;
        }

        static MeshRenderer Renderer(Transform node, Mesh mesh, Material material, int order)
        {
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sortingOrder = order; // back to front without relying on depth
            return renderer;
        }

        /// <summary>Picture from Resources/UI/Cards; "bar" is a plain bordered button and "row" a borderless one.</summary>
        public static Material CardMaterial(string art)
        {
            if (materials.TryGetValue(art, out var material) && material != null) return material;
            materials[art] = material = new Material(Resources.Load<Material>("UI/Card"));
            if (art != "bar" && art != "row") material.mainTexture = Resources.Load<Texture2D>("UI/Cards/" + art);
            else material.SetFloat("_Fade", 0f);
            if (art == "row") material.SetFloat("_Border", 0f);
            return material;
        }

        public static MeshRenderer Card(Transform parent, Vector2 size, string art, Color tint, float cut, int order = 6, Vector3 at = default)
        {
            Vector2 outer = size / 2f + Vector2.one * 0.025f; // room for the glow
            var corners = new[] { new Vector2(-outer.x, -outer.y), new Vector2(-outer.x, outer.y), new Vector2(outer.x, outer.y), new Vector2(outer.x, -outer.y) };
            var mesh = new Mesh { name = "card" };
            mesh.vertices = System.Array.ConvertAll(corners, c => (Vector3)c);
            mesh.uv = corners;
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            Highlight(mesh, size, cut, 0f);
            Paint(mesh, tint);
            return Renderer(Node("card", parent, at), mesh, CardMaterial(art), order);
        }

        /// <summary>A pane of holo glass in the world: panel, bar or button (materials made by UiSetup). Colour is linear.</summary>
        public static Mesh Glass(Transform parent, Vector2 size, float cut, Color body, int order, string kind = "HoloPanel", Vector3 at = default)
        {
            if (!materials.TryGetValue(kind, out var material) || material == null) materials[kind] = material = Resources.Load<Material>("UI/" + kind);
            Vector2 outer = size / 2f + Vector2.one * (kind == "HoloBar" ? 0f : 0.02f); // room for the halo
            var corners = new[] { new Vector2(-outer.x, -outer.y), new Vector2(-outer.x, outer.y), new Vector2(outer.x, outer.y), new Vector2(outer.x, -outer.y) };
            var mesh = new Mesh { name = "glass" };
            mesh.vertices = System.Array.ConvertAll(corners, c => (Vector3)c);
            mesh.uv = corners;
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            Highlight(mesh, size, cut, 0f);
            Paint(mesh, body);
            Renderer(Node("glass", parent, at), mesh, material, order);
            return mesh;
        }

        /// <summary>Depth-tested text for glass panes; Text below draws over everything, for menus.</summary>
        public static TextMeshPro Label(Transform parent, float height, float x, float y, Color colour, TextAlignmentOptions align, float width)
        {
            var label = CoreZero.Draw.Label(parent, height, colour, align: align, width: width);
            bool left = align == TextAlignmentOptions.Left || align == TextAlignmentOptions.TopLeft;
            label.transform.localPosition = new Vector3(left ? x + width / 2f : align == TextAlignmentOptions.Right ? x - width / 2f : x, y, -0.004f);
            return label;
        }

        public static void Highlight(Mesh card, Vector2 size, float cut, float amount)
        {
            var shape = new Vector4(size.x / 2f, size.y / 2f, cut, amount);
            card.SetUVs(1, new List<Vector4> { shape, shape, shape, shape });
        }

        public static void Paint(Mesh mesh, Color colour)
        {
            var colours = new Color[mesh.vertexCount];
            for (int i = 0; i < colours.Length; i++) colours[i] = colour;
            mesh.colors = colours;
        }

        /// <summary>A flat convex shape; colours are given as they should appear on screen.</summary>
        public static Mesh Poly(Transform parent, Color colour, int order, params Vector2[] points)
        {
            var mesh = new Mesh { name = "poly" };
            mesh.vertices = System.Array.ConvertAll(points, p => (Vector3)p);
            var triangles = new List<int>();
            for (int i = 2; i < points.Length; i++) triangles.AddRange(new[] { 0, i - 1, i });
            mesh.SetTriangles(triangles, 0);
            Paint(mesh, colour.linear);
            Renderer(Node("poly", parent), mesh, Flat, order);
            return mesh;
        }

        /// <summary>A rectangle with the top-left and bottom-right corners clipped.</summary>
        public static Mesh Box(Transform parent, float x, float y, float w, float h, float cut, Color colour, int order)
        {
            float l = x - w / 2f, r = x + w / 2f, b = y - h / 2f, t = y + h / 2f;
            return Poly(parent, colour, order, new Vector2(l, b), new Vector2(l, t - cut), new Vector2(l + cut, t),
                        new Vector2(r, t), new Vector2(r, b + cut), new Vector2(r - cut, b));
        }

        /// <summary>A slanted strip, as used for the header tab and its slashes.</summary>
        public static void Slant(Transform parent, float left, float right, float bottom, float top, Color colour, int order = 5)
        {
            float lean = top - bottom;
            Poly(parent, colour, order, new Vector2(left, bottom), new Vector2(left + lean, top), new Vector2(right + lean, top), new Vector2(right, bottom));
        }

        public static TextMeshPro Text(Transform parent, string text, float height, float x, float y, Color colour,
                                       TextAlignmentOptions align = TextAlignmentOptions.Center, float width = 0.6f)
        {
            var label = CoreZero.Draw.Label(parent, height, colour, overlay: true, align: align, width: width);
            if (align == TextAlignmentOptions.Left) x += width / 2f;
            if (align == TextAlignmentOptions.Right) x -= width / 2f;
            label.transform.localPosition = new Vector3(x, y, -0.004f);
            label.text = text;
            return label;
        }

        /// <summary>Dark slanted tab between teal slashes, the rule under it, and an optional breadcrumb.</summary>
        public static void Header(Transform parent, string title, string crumb, float left, float right, float y)
        {
            var label = Text(parent, title, 0.045f, left + 0.052f, y, Color.white, TextAlignmentOptions.Left, 0.7f);
            float end = left + 0.06f + label.GetPreferredValues(title).x, bottom = y - 0.023f, top = y + 0.023f;
            Slant(parent, left + 0.002f, end, bottom, top, Ink);
            Slant(parent, left - 0.033f, left - 0.008f, y + 0.001f, top, Teal);
            Slant(parent, end + 0.008f, end + 0.028f, bottom, top, Teal);
            Slant(parent, end + 0.038f, end + 0.058f, bottom, top, Teal);
            Box(parent, (left + right) / 2f, bottom - 0.004f, right - left, 0.005f, 0f, Ink, 5);
            if (crumb != null) Text(parent, crumb, 0.03f, end + 0.115f, y - 0.006f, Note, TextAlignmentOptions.Left);
        }

        /// <summary>Terminal housing around a screen, after the Echo lobby touchscreens.</summary>
        public static void Terminal(Transform parent, float w, float h, Color screen)
        {
            Box(parent, 0f, 0f, w, h, h * 0.085f, Shell, 3);
            Box(parent, 0f, h / 2f - h * 0.02f, w * 0.76f, h * 0.015f, h * 0.006f, Teal, 4);
            Box(parent, 0f, -h * 0.01f, w * 0.933f, h * 0.89f, h * 0.055f, screen, 4);
        }

        /// <summary>A flat bar from its left edge, for gauges. Scale x to set the fill.</summary>
        public static Transform Gauge(Transform parent, Vector2 size, Color colour, Vector3 at, int order)
        {
            var node = Node("bar", parent, at);
            Poly(node, colour, order, new Vector2(0f, -size.y / 2f), new Vector2(0f, size.y / 2f), new Vector2(size.x, size.y / 2f), new Vector2(size.x, -size.y / 2f));
            return node;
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
        public static TextMeshPro Label(Transform parent, float height, Color colour, bool overlay = false,
                                        TextAlignmentOptions align = TextAlignmentOptions.Center, float width = 2f)
        {
            var text = new GameObject("text").AddComponent<TextMeshPro>();
            text.transform.SetParent(parent, false);
            const string font = "Rajdhani";
            text.font = Resources.Load<TMP_FontAsset>($"Fonts/{font} SDF");
            if (overlay) text.fontSharedMaterial = Resources.Load<Material>($"Fonts/{font} Overlay");
            text.rectTransform.sizeDelta = new Vector2(width, 0.01f);
            text.alignment = align;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Overflow;
            text.fontSize = height * 11.5f; // Rajdhani draws small for its size
            text.characterSpacing = 3f;
            text.color = colour;
            text.sortingOrder = 7;
            return text;
        }
    }
}
