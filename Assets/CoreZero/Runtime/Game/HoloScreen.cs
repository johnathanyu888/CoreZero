using TMPro;
using UnityEngine;

namespace CoreZero
{
    /// <summary>What a bench screen says about the thing being pointed at.</summary>
    public struct Readout
    {
        public string Kind, Name, Text, Action;
        public string Prompt; // set when nothing is selected: shown alone, in the middle
        public (string name, string figure, float value, float gain)[] Stats; // the figure to read, then bar lengths 0 to 1; gain is what the part would add
        public (GameObject model, string name, int count)[] Foes; // a briefing: who is coming, in pairs of a small likeness and a count
        public string Foot; // the briefing's last line
        public bool Ready;  // it waits on you, and says so
        public int Price;   // below zero: nothing to pay
        public bool Can;    // the button works now
    }

    /// <summary>The one screen on a bench: name, stat bars, price and a button. Glass and type, no picture art.</summary>
    public class HoloScreen
    {
        // Bench-local pose of the housing that shop_bench() models.
        static readonly Vector3 At = new Vector3(0f, 0.47f, -0.085f);
        const float Width = 0.86f, Height = 0.56f, BarWidth = 0.38f;
        static readonly Vector2 ButtonSize = new Vector2(0.38f, 0.085f);

        readonly Transform root, button;
        readonly Mesh buttonMesh;
        readonly TextMeshPro kind, purse, name, text, price, action, prompt;
        readonly TextMeshPro[] statNames = new TextMeshPro[3], figures = new TextMeshPro[3];
        readonly Transform[] bars = new Transform[3], gains = new Transform[3];
        readonly GameObject[] rows = new GameObject[3];
        readonly Transform foes;
        readonly TextMeshPro foot, state;
        readonly Transform plate;
        readonly Mesh plateMesh;
        Readout shown;
        float hover, press, swap = 1f;
        readonly float[] value = new float[3], gain = new float[3];

        public Transform Foes => foes;
        public ShopItem Selected;
        public float Idle;

        public HoloScreen(Transform bench)
        {
            root = Ui.Node("Holo Screen", bench, At);
            root.localRotation = Quaternion.Euler(8f, 180f, 0f); // leans back, read from the bench's front
            Ui.Glass(root, new Vector2(Width, Height), 0.035f, Ui.GlassBody, 1);
            kind = Label(0.022f, -0.395f, 0.243f, Ui.TealBright, TextAlignmentOptions.Left);
            purse = Label(0.026f, 0.395f, 0.243f, Ui.White, TextAlignmentOptions.Right);
            Ui.Glass(root, new Vector2(0.79f, 0.0015f), 0f, Ui.TealBright.linear, 2, "HoloBar", new Vector3(0f, 0.218f, -0.002f));
            name = Label(0.056f, -0.395f, 0.168f, Ui.White, TextAlignmentOptions.Left);
            text = Label(0.028f, -0.395f, 0.122f, Ui.Note, TextAlignmentOptions.TopLeft);
            prompt = Label(0.05f, 0f, -0.02f, Ui.White, TextAlignmentOptions.Center);
            for (int i = 0; i < 3; i++)
            {
                var row = Ui.Node("stat", root, new Vector3(0f, 0.012f - i * 0.05f, 0f));
                rows[i] = row.gameObject;
                statNames[i] = Ui.Label(row, 0.027f, -0.395f, 0f, Ui.Note, TextAlignmentOptions.Left, 0.3f);
                figures[i] = Ui.Label(row, 0.030f, -0.215f, 0f, Ui.White, TextAlignmentOptions.Left, 0.3f);
                Bar(row, new Color(0.05f, 0.08f, 0.11f, 0.9f), 2).localScale = Vector3.one;
                gains[i] = Bar(row, new Color(0.5f, 0.75f, 0.85f, 0.9f), 3);
                bars[i] = Bar(row, new Color(0.02f, 0.55f, 0.8f, 1f), 4);
            }
            price = Label(0.05f, -0.395f, -0.2f, Ui.White, TextAlignmentOptions.Left);
            button = Ui.Node("button", root, new Vector3(0.2f, -0.2f, -0.006f));
            buttonMesh = Ui.Glass(button, ButtonSize, 0.014f, new Color(0.01f, 0.13f, 0.18f, 0.95f), 3, "HoloButton");
            foes = Ui.Node("foes", root);
            foot = Label(0.024f, -0.395f, -0.142f, Ui.Note, TextAlignmentOptions.Left);
            plate = Ui.Node("state", root, new Vector3(0f, -0.212f, -0.004f));
            plateMesh = Ui.Glass(plate, new Vector2(0.79f, 0.075f), 0.014f, Color.white, 3, "HoloButton");
            state = Ui.Label(plate, 0.034f, 0f, 0f, Ui.White, TextAlignmentOptions.Center, 0.76f);
            action = Ui.Label(button, 0.034f, 0f, 0f, Ui.White, TextAlignmentOptions.Center, ButtonSize.x);
        }

        TextMeshPro Label(float height, float x, float y, Color colour, TextAlignmentOptions align) =>
            Ui.Label(root, height, x, y, colour, align, 0.79f);

        static Transform Bar(Transform row, Color colour, int order)
        {
            var node = Ui.Node("bar", row, new Vector3(0.015f, 0f, -0.002f));
            Ui.Glass(node, new Vector2(BarWidth, 0.016f), 0f, colour, order, "HoloBar", new Vector3(BarWidth / 2f, 0f, 0f));
            return node;
        }

        /// <summary>Where the ray meets the button, if it does.</summary>
        public bool Over(Vector3 from, Vector3 direction, out Vector3 hit)
        {
            hit = default;
            if (!shown.Can || !new Plane(button.forward, button.position).Raycast(new Ray(from, direction), out float distance) || distance > 2.5f) return false;
            hit = from + direction * distance;
            Vector3 local = root.InverseTransformPoint(hit) - button.localPosition;
            return Mathf.Abs(local.x) < ButtonSize.x / 2f && Mathf.Abs(local.y) < ButtonSize.y / 2f;
        }

        public Vector3 ButtonPosition => button.position;
        public Readout Shown => shown;
        public void Press() => press = 1f;

        public void Show(Readout next)
        {
            if (next.Name != shown.Name) swap = 0f;
            shown = next;
            prompt.text = next.Prompt;
            kind.text = next.Kind;
            name.text = next.Name;
            text.text = next.Text;
            for (int i = 0; i < 3; i++)
            {
                bool on = next.Stats != null && i < next.Stats.Length;
                rows[i].SetActive(on);
                if (!on) continue;
                statNames[i].text = next.Stats[i].name;
                figures[i].text = next.Stats[i].figure;
            }
            price.text = next.Price < 0 ? "" : $"{next.Price} <size=50%>FLUX</size>";
            action.text = next.Action;
            button.gameObject.SetActive(!string.IsNullOrEmpty(next.Action));
            action.color = next.Can ? Ui.White : Ui.Amber;
            Brief(next);
        }

        /// <summary>The next round laid out: six likenesses at most, each with its number, then your augments and whose move it is.</summary>
        void Brief(Readout next)
        {
            for (int i = foes.childCount - 1; i >= 0; i--) Ui.Discard(foes.GetChild(i).gameObject);
            bool on = next.Foes != null;
            foot.gameObject.SetActive(on);
            plate.gameObject.SetActive(on);
            if (!on) return;
            foot.text = next.Foot;
            state.text = next.Ready ? "READY   <size=70%>PRESS DEPLOY ON THE DECK</size>" : "DEPLOYED   <size=70%>ROUND UNDER WAY</size>";
            state.color = next.Ready ? Ui.White : Ui.Amber;
            Ui.Paint(plateMesh, next.Ready ? new Color(0.01f, 0.20f, 0.26f, 0.95f) : new Color(0.16f, 0.07f, 0.01f, 0.95f));
            for (int i = 0; i < next.Foes.Length && i < 6; i++)
            {
                var (model, name, count) = next.Foes[i];
                var cell = Ui.Node("foe", foes, new Vector3(-0.263f + i % 3 * 0.263f, 0.07f - i / 3 * 0.118f, 0f));
                Ui.Glass(cell, new Vector2(0.255f, 0.108f), 0.012f, new Color(0.02f, 0.05f, 0.07f, 0.9f), 2, "HoloBar");
                var mini = Object.Instantiate(model, cell);
                mini.transform.localPosition = new Vector3(-0.078f, 0f, -0.035f);
                mini.transform.localRotation = Quaternion.Euler(-12f, 215f, 0f);
                mini.SetActive(true);
                // Whatever its real size, it fits its place beside the count.
                var parts = mini.GetComponentsInChildren<MeshRenderer>();
                var bounds = parts[0].bounds;
                foreach (var part in parts) bounds.Encapsulate(part.bounds);
                float fit = 0.082f * cell.lossyScale.x / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                mini.transform.localScale *= fit;
                mini.transform.position += (mini.transform.position - bounds.center) * fit;
                Ui.Label(cell, 0.044f, -0.022f, 0.016f, Ui.White, TextAlignmentOptions.Left, 0.13f).text = count.ToString();
                Ui.Label(cell, 0.0195f, -0.022f, -0.026f, Ui.Note, TextAlignmentOptions.Left, 0.145f).text = name;
            }
        }

        public void Step(float dt, int flux, bool pointed)
        {
            purse.text = $"{flux} FLUX";
            float ease = 1f - Mathf.Exp(-12f * dt);
            swap = Mathf.MoveTowards(swap, 1f, dt * 6f);
            name.transform.localPosition = new Vector3(name.transform.localPosition.x, 0.168f, -0.004f - 0.012f * (1f - swap));
            name.alpha = text.alpha = swap;
            prompt.alpha = 0.75f + 0.25f * Mathf.Sin(Time.time * 2.2f);
            hover = Mathf.Lerp(hover, pointed ? 1f : 0f, ease);
            press = Mathf.MoveTowards(press, 0f, dt * 5f);
            button.localScale = Vector3.one * (1f + 0.04f * hover - 0.08f * press);
            Ui.Highlight(buttonMesh, ButtonSize, 0.014f, Mathf.Clamp01(hover + press));
            for (int i = 0; i < 3 && shown.Stats != null && i < shown.Stats.Length; i++)
            {
                value[i] = Mathf.Lerp(value[i], Mathf.Clamp01(shown.Stats[i].value), ease);
                gain[i] = Mathf.Lerp(gain[i], Mathf.Clamp01(shown.Stats[i].value + shown.Stats[i].gain), ease);
                bars[i].localScale = new Vector3(value[i], 1f, 1f);
                gains[i].localScale = new Vector3(gain[i], 1f, 1f);
            }
        }
    }
}
