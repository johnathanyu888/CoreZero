using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CoreZero
{
    /// <summary>Lines, labels and hologram shapes (see ArtSource/REFERENCES.md: hologram, tracer, tesla arcs).</summary>
    public static class Draw
    {
        public static LineRenderer Line(Transform parent, Material glow, float width, int points = 2, bool loop = false)
        {
            var line = new GameObject("line").AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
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
            var root = new GameObject("globe").transform;
            root.SetParent(parent, false);
            foreach (float lat in new[] { -50f, 0f, 50f })
                Circle(root, glow, radius * Mathf.Cos(lat * Mathf.Deg2Rad), width, colour, Quaternion.identity)
                    .transform.localPosition = Vector3.up * (radius * Mathf.Sin(lat * Mathf.Deg2Rad));
            for (int i = 0; i < 4; i++)
                Circle(root, glow, radius, width, colour, Quaternion.Euler(0f, i * 45f, 0f) * Quaternion.Euler(90f, 0f, 0f));
            return root;
        }

        public static Text Label(Transform parent, Vector2 size, int fontSize, Color colour)
        {
            var canvas = new GameObject("label", typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)canvas.transform;
            rect.SetParent(parent, false);
            rect.localScale = Vector3.one * 0.001f;
            rect.sizeDelta = size;
            var text = new GameObject("text").AddComponent<Text>();
            text.transform.SetParent(rect, false);
            text.rectTransform.sizeDelta = size;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = colour;
            return text;
        }
    }
}
