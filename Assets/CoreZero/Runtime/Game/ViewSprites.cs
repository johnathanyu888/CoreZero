using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CoreZero
{
    /// <summary>
    /// What effects are made of: sprites (smoke, flame, flashes, rings, sparks) that all go into one mesh a frame, live lightning,
    /// shells of force, splinters of ice and tracer rounds. The effects themselves, at the end, only mix these.
    /// </summary>
    public partial class DefenseView
    {
        [Header("Effects")]
        public Material sprites, wave;
        public GameObject pulseModel;
        public GameObject[] iceModels;

        /// <summary>The sheet's shapes, in the order of ATLAS in ArtSource/make_space.py.</summary>
        enum Shape { Smoke, Puff, SmokeRing, Flame, Bolts, Storm, Crackle, Spikes, Star, Ring, Soft, Lens, Muzzle, Flare, Fire, Swirl }

        struct Mote
        {
            public Vector3 At, Way;     // Way also aims a streak
            public Color From, To;      // light; fades on top of this
            public Shape Shape;
            public float Size, Grow;    // metres, and metres more by the end
            public float Life, Age, Drag, Turn, Spin;
            public float Cover;         // 0 is light, 1 is smoke that hides what is behind
            public float Streak;        // above 0: drawn along its way, this many times as long as wide
            public Vector3 Face;        // lies in the plane square to this, instead of turning to the eye
            public Vector3 Hub, Axis;   // with Whirl (degrees a second) it circles the hub instead of flying, and Fall draws it in
            public float Whirl, Fall;
        }

        const int MaxMotes = 900;
        readonly Mote[] motes = new Mote[MaxMotes];
        int moteCount;
        Mesh moteMesh;
        readonly List<Vector3> moteAt = new List<Vector3>(MaxMotes * 4);
        readonly List<Color> moteColour = new List<Color>(MaxMotes * 4);
        readonly List<Vector2> moteUv = new List<Vector2>(MaxMotes * 4);
        readonly List<int> moteFaces = new List<int>(MaxMotes * 6);

        void BuildSprites()
        {
            moteMesh = new Mesh { name = "Sprites", indexFormat = IndexFormat.UInt16 };
            moteMesh.MarkDynamic();
            var go = new GameObject("Sprites");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = moteMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = sprites;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            waveMesh = WaveMesh();
        }

        void Emit(Mote m)
        {
            if (moteCount == MaxMotes) motes[Random.Range(0, MaxMotes)] = m;
            else motes[moteCount++] = m;
        }

        static Color Strong(Color c, float by) => new Color(c.r * by, c.g * by, c.b * by, 1f);

        /// <summary>A flash that stands still: full at once, then gone.</summary>
        void Pop(Shape shape, Vector3 at, Color colour, float size, float life, float grow = 0f, Vector3 face = default) =>
            Emit(new Mote { Shape = shape, At = at, From = colour, To = colour, Size = size, Grow = grow, Life = life, Turn = Random.value * 6.28f, Face = face });

        void Motes(float dt)
        {
            moteAt.Clear(); moteColour.Clear(); moteUv.Clear(); moteFaces.Clear();
            Vector3 eye = head.position, right = head.right, up = head.up;
            Vector3 low = eye, high = eye;
            for (int i = 0; i < moteCount; i++)
            {
                ref var m = ref motes[i];
                m.Age += dt;
                if (m.Age >= m.Life) { motes[i--] = motes[--moteCount]; continue; }
                if (m.Whirl != 0f && dt > 0f)
                {
                    Vector3 off = m.At - m.Hub, next = Quaternion.AngleAxis(m.Whirl * dt, m.Axis) * off * Mathf.Exp(-m.Fall * dt);
                    m.Way = (next - off) / dt;
                    m.At = m.Hub + next;
                }
                else
                {
                    m.Way *= Mathf.Exp(-m.Drag * dt);
                    m.At += m.Way * dt;
                }
                float t = m.Age / m.Life, size = (m.Size + m.Grow * (1f - (1f - t) * (1f - t))) * 0.5f;
                float fade = m.Cover > 0f ? Mathf.Clamp01(t * 8f) * (1f - t) : (1f - t) * (1f - t * 0.5f);
                fade *= Mathf.Clamp01((Vector3.Distance(m.At, eye) - size * 0.6f) / 0.9f); // nothing is ever drawn across your eyes
                Vector3 a, b;
                if (m.Streak > 0f && m.Way.sqrMagnitude > 1e-6f)
                {
                    b = m.Way.normalized;
                    a = Vector3.Cross(b, m.At - eye).normalized * size;
                    b *= size * m.Streak;
                }
                else
                {
                    if (m.Face != Vector3.zero)
                    {
                        a = Vector3.Cross(m.Face, Mathf.Abs(m.Face.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                        b = Vector3.Cross(a, m.Face).normalized;
                    }
                    else (a, b) = (right, up);
                    float turn = m.Turn + m.Spin * m.Age, c = Mathf.Cos(turn) * size, s = Mathf.Sin(turn) * size;
                    (a, b) = (a * c + b * s, b * c - a * s);
                }
                var colour = Color.Lerp(m.From, m.To, t) * fade;
                colour.a = m.Cover * fade;
                int k = moteAt.Count;
                moteAt.Add(m.At - a - b); moteAt.Add(m.At - a + b); moteAt.Add(m.At + a + b); moteAt.Add(m.At + a - b);
                float u = (int)m.Shape % 4 * 0.25f, v = 0.75f - (int)m.Shape / 4 * 0.25f;
                moteUv.Add(new Vector2(u, v)); moteUv.Add(new Vector2(u, v + 0.25f)); moteUv.Add(new Vector2(u + 0.25f, v + 0.25f)); moteUv.Add(new Vector2(u + 0.25f, v));
                for (int q = 0; q < 4; q++) moteColour.Add(colour);
                moteFaces.Add(k); moteFaces.Add(k + 1); moteFaces.Add(k + 2); moteFaces.Add(k); moteFaces.Add(k + 2); moteFaces.Add(k + 3);
                float round = size * Mathf.Max(1.5f, m.Streak);
                low = Vector3.Min(low, m.At - Vector3.one * round);
                high = Vector3.Max(high, m.At + Vector3.one * round);
            }
            moteMesh.Clear();
            moteMesh.SetVertices(moteAt);
            moteMesh.SetColors(moteColour);
            moteMesh.SetUVs(0, moteUv);
            moteMesh.SetTriangles(moteFaces, 0, false);
            moteMesh.bounds = new Bounds((low + high) / 2f, high - low);
        }

        // ---------------------------------------------------------------- pieces

        /// <summary>Hot specks that fly off and cool, drawn as short streaks.</summary>
        void Embers(Vector3 at, Color colour, int count, float speed, float size = 0.05f, float life = 0.5f, Vector3 way = default, float spread = 1f)
        {
            for (int i = 0; i < count; i++)
                Emit(new Mote
                {
                    Shape = Shape.Soft, At = at, Way = (way + Random.onUnitSphere * spread).normalized * speed * Random.Range(0.3f, 1f), Drag = 2.5f,
                    From = Strong(Color.Lerp(colour, Color.white, 0.5f), 3f), To = Strong(colour, 0.8f), Size = size * Random.Range(0.6f, 1.3f), Life = life * Random.Range(0.5f, 1f), Streak = 4f
                });
        }

        void Smoke(Vector3 at, Color colour, int count, float size, float speed, float life, float cover = 0.6f)
        {
            for (int i = 0; i < count; i++)
                Emit(new Mote
                {
                    Shape = Random.value < 0.5f ? Shape.Smoke : Shape.Puff, At = at + Random.insideUnitSphere * size * 0.3f, Way = Random.onUnitSphere * speed, Drag = 2f, From = colour * cover, To = colour * cover * 0.5f,
                    Size = size * Random.Range(0.6f, 1.1f), Grow = size * 1.2f, Life = life * Random.Range(0.6f, 1f), Turn = Random.value * 6.28f, Spin = Random.Range(-0.8f, 0.8f), Cover = cover
                });
        }

        class Shell { public Vector3 At; public float Age, Life, Reach; public Color Colour; public float Web, Bend; public bool Inward; }
        readonly List<Shell> shells = new List<Shell>();
        static readonly int AgeId = Shader.PropertyToID("_Age"), WebId = Shader.PropertyToID("_Web"), BendId = Shader.PropertyToID("_Bend");
        MaterialPropertyBlock force;

        /// <summary>A shell of force, for this frame: how wide, how far gone (0 to 1), how fine the arcs that crawl on it (0: none, it only bends light), how much it bends.</summary>
        void Sphere(object key, Vector3 at, float radius, Color colour, float age, float web = 0f, float bend = 0f)
        {
            force ??= new MaterialPropertyBlock();
            var go = Get(key, pulseModel);
            go.SetActive(true);
            go.transform.position = at;
            go.transform.localScale = Vector3.one * (2f * radius);
            force.SetVector(TintId, (Vector4)colour.linear);
            force.SetFloat(AgeId, age);
            force.SetFloat(WebId, web);
            force.SetFloat(BendId, bend);
            go.GetComponent<MeshRenderer>().SetPropertyBlock(force);
        }

        void Shells(float dt)
        {
            foreach (var s in shells)
            {
                s.Age += dt;
                if (s.Age >= s.Life) continue;
                float t = s.Age / s.Life;
                Sphere(s, s.At, s.Reach * Mathf.Max(0.02f, s.Inward ? (1f - t) * (1f - t) : 1f - Mathf.Pow(1f - t, 3f)), s.Colour, s.Inward ? 1f - t : t, s.Web, s.Bend);
            }
            shells.RemoveAll(s => s.Age >= s.Life);
        }

        class Chip { public Vector3 At, Way, Axis; public float Age, Life, Size, Spin; public int Model; }
        readonly List<Chip> chips = new List<Chip>();

        /// <summary>Splinters of ice, tumbling, slowing, and melting to nothing.</summary>
        void Chips(float dt)
        {
            foreach (var chip in chips)
            {
                chip.Age += dt;
                if (chip.Age >= chip.Life) continue;
                var go = Get(chip, iceModels[chip.Model]);
                float t = chip.Age / chip.Life;
                go.transform.SetPositionAndRotation(chip.At + chip.Way * (1f - Mathf.Exp(-3.2f * chip.Age)) / 3.2f, Quaternion.AngleAxis(chip.Spin * chip.Age, chip.Axis) * Quaternion.LookRotation(chip.Way));
                go.transform.localScale = Vector3.one * (chip.Size * Mathf.Min(1f, 4f * (1f - t)) * Mathf.Clamp01(Vector3.Distance(go.transform.position, head.position) / 2.5f - 0.3f));
                Tint(go, Color.clear, Mathf.Clamp01(t * 2f - 1f));
            }
            chips.RemoveAll(c => c.Age >= c.Life);
        }

        class Bolt { public Vector3 From, To; public Color Colour; public float Age, Life, Width, Due; public int Forks; }
        readonly List<Bolt> bolts = new List<Bolt>();

        /// <summary>Lightning that lives: a jagged trunk with forks, struck afresh many times a second until it dies.</summary>
        void Lightning(Vector3 from, Vector3 to, Color colour, float width, float life, int forks = 3) =>
            bolts.Add(new Bolt { From = from, To = to, Colour = colour, Width = width, Life = life, Forks = forks });

        void Bolts(float dt)
        {
            foreach (var s in bolts)
            {
                s.Age += dt;
                s.Due -= dt;
                if (s.Age >= s.Life || s.Due > 0f) continue;
                s.Due = 0.045f; // the same bolt never holds still
                Jagged(s.From, s.To, s.Colour, s.Width * (1f - 0.5f * s.Age / s.Life), s.Forks);
            }
            bolts.RemoveAll(s => s.Age >= s.Life);
        }

        readonly Vector3[] bend = new Vector3[17];

        void Jagged(Vector3 from, Vector3 to, Color colour, float width, int forks)
        {
            float length = Vector3.Distance(from, to);
            int points = length > 3f ? 17 : 9;
            bend[0] = from;
            bend[points - 1] = to;
            for (int step = points - 1; step > 1; step /= 2) // each half is knocked aside by half as much
                for (int i = step / 2; i < points; i += step)
                    bend[i] = (bend[i - step / 2] + bend[i + step / 2]) / 2f + Random.insideUnitSphere * (length * 0.16f * step / (points - 1));
            var e = Free();
            e.Line.positionCount = points;
            for (int i = 0; i < points; i++) e.Line.SetPosition(i, bend[i]);
            Finish(e, (from + to) / 2f, colour, width, 1f, 0.07f);
            for (int k = 0; k < forks; k++)
            {
                Vector3 root = bend[Random.Range(2, points - 2)], tip = root + Vector3.Slerp((to - from).normalized, Random.onUnitSphere, 0.45f) * length * Random.Range(0.2f, 0.45f);
                var fork = Free();
                fork.Line.positionCount = 6;
                for (int i = 0; i < 6; i++) fork.Line.SetPosition(i, Vector3.Lerp(root, tip, i / 5f) + (i == 0 ? Vector3.zero : Random.insideUnitSphere * length * 0.04f));
                fork.Line.widthCurve = Taper;
                Finish(fork, root, colour, width * 0.55f, 1f, 0.07f);
            }
        }

        class Round { public Vector3 From, To; public Color Colour; public float Gone, Width; }
        readonly List<Round> rounds = new List<Round>();
        const float RoundSpeed = 170f;

        /// <summary>A weapon's rounds hit at once; to the eye they cross the bay as bright slugs of plasma.</summary>
        void Tracer(Vector3 from, Vector3 to, Color colour, float width)
        {
            rounds.Add(new Round { From = from, To = to, Colour = colour, Width = width });
            Fire(from, to - from, colour, 0.8f);
        }

        void Rounds(float dt)
        {
            foreach (var r in rounds)
            {
                float length = Vector3.Distance(r.From, r.To);
                r.Gone += RoundSpeed * dt;
                Vector3 way = (r.To - r.From) / Mathf.Max(0.01f, length);
                float tip = Mathf.Min(r.Gone, length), tail = Mathf.Clamp(r.Gone - 4.5f, 0f, tip);
                if (tip - tail > 0.05f) Segment(r.From + way * tail, r.From + way * tip, r.Colour, r.Width, Once(dt), 0f);
                if (r.Gone < length) continue;
                Splash(r.To, -way, r.Colour, 0.7f);
                r.Gone = float.MaxValue;
            }
            rounds.RemoveAll(r => r.Gone == float.MaxValue);
        }

        /// <summary>The life of something drawn afresh every frame.</summary>
        static float Once(float dt) => Mathf.Max(0.001f, dt * 0.5f);

        /// <summary>A muzzle flash: a tongue of flame along the barrel and a star across it.</summary>
        void Fire(Vector3 at, Vector3 way, Color colour, float size)
        {
            way = way.normalized;
            Emit(new Mote { Shape = Shape.Muzzle, At = at + way * size * 0.5f, Way = way * 0.01f, From = Strong(colour, 2.4f), To = colour, Size = size * 0.55f, Life = 0.07f, Streak = 2.1f });
            Pop(Shape.Star, at, Strong(Color.Lerp(colour, Color.white, 0.4f), 1.5f), size * 0.8f, 0.06f);
        }

        /// <summary>Where a shot lands: a hot point, and sparks back the way it came.</summary>
        void Splash(Vector3 at, Vector3 back, Color colour, float size)
        {
            Pop(Shape.Spikes, at, Strong(colour, 2f), size, 0.1f, size * 0.5f);
            Pop(Shape.Soft, at, Strong(colour, 1.1f), size * 1.5f, 0.14f);
            Embers(at, colour, 4, 7f, 0.05f, 0.3f, back, 0.8f);
        }

        Mesh waveMesh;
        readonly Dictionary<Projectile, GameObject> waves = new Dictionary<Projectile, GameObject>();
        readonly List<Projectile> spent = new List<Projectile>();

        /// <summary>A crescent sheet, one metre from middle to horn: thick and bright at the front, trailing away behind.</summary>
        static Mesh WaveMesh()
        {
            const int along = 56, back = 10;
            var at = new List<Vector3>();
            var uv = new List<Vector2>();
            var faces = new List<int>();
            for (int i = 0; i <= along; i++)
                for (int k = 0; k <= back; k++)
                {
                    float u = i / (float)along, v = k / (float)back, angle = Mathf.Lerp(-1.15f, 1.15f, u);
                    float r = 1f - Mathf.Max(0f, 0.5f * Mathf.Cos(angle * 1.28f) * v); // the horns run out to points
                    at.Add(new Vector3(Mathf.Sin(angle) * r * 1.1f, Mathf.Sin(v * 2.4f) * 0.07f, Mathf.Cos(angle) * r - 1f));
                    uv.Add(new Vector2(u, v));
                    if (i == along || k == back) continue;
                    int q = i * (back + 1) + k, n = q + back + 1;
                    faces.AddRange(new[] { q, n, q + 1, q + 1, n, n + 1 });
                }
            var mesh = new Mesh { name = "Wave" };
            mesh.SetVertices(at);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(faces, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        void Waves(float dt)
        {
            foreach (var pair in waves) if (!sim.Projectiles.Contains(pair.Key)) spent.Add(pair.Key);
            foreach (var p in spent) { looks.Remove(waves[p]); Ui.Discard(waves[p]); waves.Remove(p); }
            spent.Clear();
            foreach (var p in sim.Projectiles)
            {
                if (p.Cut == null) continue;
                if (!waves.TryGetValue(p, out var go))
                {
                    waves[p] = go = new GameObject("Wave");
                    go.transform.SetParent(transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = waveMesh;
                    var sheet = go.AddComponent<MeshRenderer>();
                    sheet.sharedMaterial = wave;
                    sheet.shadowCastingMode = ShadowCastingMode.Off;
                }
                // Opens from the blade's own width to its full reach in the first moments, banked as the cut was, and reared up so that you see the arc of it from behind.
                float open = 1f - Mathf.Exp(-9f * Mathf.Max(0f, Sim.WaveLife - p.Life) - 0.5f);
                go.transform.SetPositionAndRotation(p.Position, Quaternion.LookRotation(p.Velocity) * Quaternion.Euler(0f, 0f, 24f) * Quaternion.Euler(-36f, 0f, 0f));
                go.transform.localScale = Vector3.one * (Sim.CrescentReach * 1.25f * open);
                Tint(go, Color.clear, Mathf.Clamp01(1f - p.Life / 0.35f));
                Flash(p.Position, Cyan, 14f, 0.08f);
                for (int i = 0; i < 4; i++)
                {
                    float side = Random.Range(-1f, 1f);
                    Vector3 off = go.transform.TransformPoint(new Vector3(side, 0f, Mathf.Sqrt(1f - side * side * 0.8f) - 1f));
                    Emit(new Mote { Shape = Shape.Soft, At = off, Way = p.Velocity * 0.3f + Random.insideUnitSphere * 3f, Drag = 2f, From = Strong(new Color(0.5f, 0.9f, 1f), 3f), To = Strong(Cyan, 0.5f), Size = 0.045f, Life = Random.Range(0.25f, 0.7f), Streak = 6f });
                }
            }
        }

        readonly List<(float due, System.Action act)> late = new List<(float, System.Action)>();

        /// <summary>The second beats of effects that have one.</summary>
        void Late(float dt)
        {
            for (int i = late.Count - 1; i >= 0; i--)
            {
                var (due, act) = late[i];
                if (due > dt) { late[i] = (due - dt, act); continue; }
                late.RemoveAt(i);
                act();
            }
        }

        // ---------------------------------------------------------------- the effects

        static readonly Color Ice = new Color(0.45f, 0.85f, 1f), Hot = new Color(1f, 0.58f, 0.16f), Gravity = new Color(0.55f, 0.2f, 1f);

        /// <summary>How large an effect may be here: full size from seven metres out, a third of it at arm's length.</summary>
        float Room(Vector3 at) => Mathf.Clamp(Vector3.Distance(at, head.position) / 7f, 0.3f, 1f);

        /// <summary>SHATTER: clear splinters thrown out tumbling, a breath of frost that thins away, and one hard cold point of light.</summary>
        void ShatterFx(Vector3 at)
        {
            float room = Room(at);
            for (int k = 0; k < 20 && chips.Count < 64; k++)
            {
                Vector3 way = Random.onUnitSphere;
                chips.Add(new Chip { At = at + way * room, Way = way * Random.Range(4f, 15f) * room, Axis = Random.onUnitSphere, Spin = Random.Range(200f, 620f), Size = Random.Range(0.35f, 1.3f) * room, Life = Random.Range(0.8f, 1.5f), Model = k % 3 });
            }
            Smoke(at, new Color(0.42f, 0.55f, 0.64f), 9, 1.5f * room, 4f * room, 1.1f, 0.2f);
            Pop(Shape.Star, at, Strong(Color.Lerp(Ice, White, 0.3f), 2f), 2.2f * room, 0.1f);
            Pop(Shape.Spikes, at, Strong(Ice, 2.4f), 1.6f * room, 0.14f, 2f * room);
            Embers(at, Ice, 26, 12f, 0.035f, 0.9f);
            Flash(at, Ice, 14f, 0.25f);
        }

        /// <summary>OVERLOAD: forked lightning leaping out from an amber-white burst, and a ring of black smoke after it.</summary>
        void OverloadFx(Vector3 at)
        {
            float room = Room(at);
            for (int k = 0; k < 7; k++) Lightning(at, at + Random.onUnitSphere * Random.Range(3f, 5.5f) * room, Color.Lerp(Hot, White, 0.35f), 0.1f, Random.Range(0.28f, 0.5f), 3);
            Pop(Shape.Star, at, Strong(Color.Lerp(Hot, White, 0.5f), 4f), 6.5f * room, 0.2f);
            Pop(Shape.Fire, at, Strong(Hot, 2.2f), 2.4f * room, 0.35f, 2.2f * room);
            for (int k = 0; k < 3; k++) Emit(new Mote { Shape = k == 0 ? Shape.Storm : Shape.Bolts, At = at, From = Strong(Hot, 2f), To = Strong(Hot, 0.6f), Size = (2.6f + k) * room, Grow = 1.5f * room, Life = 0.24f + 0.08f * k, Turn = Random.value * 6f, Spin = 2f });
            late.Add((0.2f, () => // once the flash has gone: smoke in front of it would only grey it
            {
                Emit(new Mote { Shape = Shape.SmokeRing, At = at, From = new Color(0.24f, 0.13f, 0.06f), To = new Color(0.03f, 0.03f, 0.035f), Size = 1.5f * room, Grow = 5.5f * room, Life = 1.3f, Turn = Random.value * 6f, Spin = 0.5f, Cover = 0.85f });
                Smoke(at, new Color(0.10f, 0.075f, 0.06f), 4, 1.4f * room, 1.6f * room, 1.4f, 0.6f);
            }));
            Embers(at, Hot, 18, 12f, 0.06f, 0.7f);
            Flash(at, Hot, 16f, 0.45f);
        }

        /// <summary>CRUSH: the light round it is dragged in to a point; then a tight dark-violet burst, and wreckage out of it.</summary>
        void CrushFx(Vector3 at)
        {
            float room = Room(at);
            for (int k = 0; k < 46; k++)
            {
                Vector3 from = Random.onUnitSphere * Random.Range(2.2f, 6f) * room;
                Emit(new Mote { Shape = Shape.Soft, At = at + from, Way = -from / 0.2f, From = Strong(Gravity, 0.25f), To = Strong(Color.Lerp(Gravity, White, 0.55f), 3.5f), Size = Random.Range(0.03f, 0.09f), Life = Random.Range(0.13f, 0.19f), Streak = Random.Range(12f, 26f) });
            }
            late.Add((0.17f, () =>
            {
                Pop(Shape.Star, at, Strong(Color.Lerp(Gravity, White, 0.3f), 2f), 2f * room, 0.08f);
                Pop(Shape.Spikes, at, Strong(Gravity, 1.8f), 1.4f * room, 0.18f, 3.2f * room);
                Pop(Shape.Soft, at, Strong(new Color(0.20f, 0.03f, 0.5f), 1.3f), 1.2f * room, 0.24f, 2.4f * room);
                Smoke(at, new Color(0.06f, 0.025f, 0.10f), 7, 1.3f * room, 5f * room, 0.8f, 0.7f);
                Embers(at, Gravity, 30, 15f, 0.05f, 0.6f);
                Embers(at, Hot, 8, 9f, 0.05f, 0.8f);
                Burst(at, 12);
                Flash(at, Gravity, 14f, 0.3f);
            }));
        }

        /// <summary>The rail carbine: one blinding line, a breath of ionised air at the muzzle, a trail that hangs and thins, and a spray of sparks.</summary>
        void RailFx(Vector3 from, Vector3 to)
        {
            Vector3 way = (to - from).normalized;
            float length = Vector3.Distance(from, to);
            // Narrow where it leaves the barrel, full width a few metres out: it must not blot out the eye beside it.
            Opened(from, to, White, 0.075f, 0.2f);
            Opened(from, to, new Color(0.1f, 0.6f, 1f), 0.2f, 0.42f);
            for (int k = 0; k < 3; k++) Pop(Shape.Ring, from + way * (0.06f + 0.16f * k), Strong(new Color(0.2f, 0.55f, 0.8f), 0.3f), 0.04f, 0.06f + 0.015f * k, 0.09f + 0.03f * k, way);
            for (float d = 2.5f; d < Mathf.Min(length, 46f); d += 0.9f)
                Emit(new Mote { Shape = Random.value < 0.5f ? Shape.Flame : Shape.Smoke, At = from + way * d + Random.insideUnitSphere * 0.05f, Way = Random.insideUnitSphere * 0.4f, From = new Color(0.04f, 0.16f, 0.26f), To = new Color(0.02f, 0.035f, 0.06f),
                    Size = 0.18f, Grow = 0.5f, Life = Random.Range(0.4f, 0.9f), Turn = Random.value * 6f, Spin = Random.Range(-1f, 1f), Cover = 0.12f });
            Pop(Shape.Spikes, from + way * 0.05f, Strong(White, 7f), 0.2f, 0.07f); // small and blinding, not a cloud
            Pop(Shape.Soft, from + way * 0.05f, Strong(Ice, 3f), 0.16f, 0.1f);
            Embers(from, Ice, 8, 7f, 0.012f, 0.18f, way, 0.35f);
            Pop(Shape.Star, to, Strong(Color.Lerp(Ice, White, 0.5f), 4f), 2.6f, 0.12f);
            Pop(Shape.Soft, to, Strong(Ice, 2f), 1.2f, 0.2f);
            Embers(to, Ice, 34, 20f, 0.045f, 0.55f, -way, 0.55f);  // most fly back at you in a cone
            Embers(to, White, 16, 26f, 0.035f, 0.3f, way, 0.35f);  // and some go on through
            Smoke(to, new Color(0.10f, 0.12f, 0.15f), 3, 0.7f, 1.5f, 0.8f, 0.35f);
            Flash(from, Cyan, 10f, 0.2f);
            Flash(to, Cyan, 10f, 0.3f);
        }

        void Opened(Vector3 from, Vector3 to, Color colour, float width, float life)
        {
            var line = Segment(from, to, colour, width, life, 1f).Line;
            float near = Mathf.Clamp(5f / Mathf.Max(5.1f, Vector3.Distance(from, to)), 0f, 0.98f);
            line.positionCount = 3;
            line.SetPosition(0, from); line.SetPosition(1, Vector3.Lerp(from, to, near)); line.SetPosition(2, to);
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.08f, 0f, 0.92f / near), new Keyframe(near, 1f, 0.92f / near, 0f), new Keyframe(1f, 1f));
        }

        /// <summary>EMP: a thin front of crawling arcs, running out fast and torn at its edge; tendrils leap along it, and the air bends at its rim.</summary>
        void EmpFx(Vector3 at, float reach)
        {
            const float life = 0.6f;
            shells.Add(new Shell { At = at, Life = life, Reach = reach, Colour = new Color(0.3f, 0.75f, 1f), Web = 3.2f, Bend = 0.01f });
            for (int beat = 0; beat < 6; beat++)
            {
                float t = 0.04f + 0.085f * beat, r = reach * (1f - Mathf.Pow(1f - t / life, 3f)) * 0.97f;
                late.Add((t, () =>
                {
                    for (int k = 0; k < 7; k++) // along the front as it passes
                    {
                        Vector3 a = Random.onUnitSphere, b = Quaternion.AngleAxis(Random.Range(18f, 42f), Vector3.Cross(a, Random.onUnitSphere).normalized) * a;
                        Lightning(at + a * r, at + b * r * 1.04f, Color.Lerp(Ice, White, 0.3f), 0.05f, 0.1f, 2);
                    }
                }));
            }
            for (int k = 0; k < 10; k++) Lightning(at, at + Random.onUnitSphere * reach * Random.Range(0.4f, 0.9f), Ice, 0.06f, Random.Range(0.12f, 0.3f), 3);
            Pop(Shape.Star, at, Strong(Color.Lerp(Ice, White, 0.4f), 4f), 5f, 0.14f);
            for (int k = 0; k < 60; k++)
            {
                Vector3 way = Random.onUnitSphere;
                bool knot = k % 5 == 0;
                Emit(new Mote { Shape = knot ? Shape.Crackle : Shape.Soft, At = at + way * 1.2f, Way = way * reach * Random.Range(1.8f, 3.4f), Drag = 2.8f, From = Strong(Ice, 2.6f), To = Strong(Cyan, 0.4f),
                    Size = knot ? 0.9f : 0.05f, Life = Random.Range(0.3f, 0.95f), Turn = Random.value * 6f, Streak = knot ? 0f : 6f });
            }
            Flash(at, Cyan, reach * 2.2f, 0.45f);
        }

        /// <summary>Something blown apart: flash, fireball, smoke rolling out of it, and sparks.</summary>
        void Blast(Vector3 at, Color colour, float size)
        {
            Flash(at, colour, 6f + 5f * size, 0.35f);
            if (Vector3.Distance(at, head.position) < 2f) return; // never across your face
            Pop(Shape.Star, at, Strong(Color.Lerp(colour, White, 0.2f), 1.4f), size * 1.7f, 0.1f);
            for (int k = 0; k < 3; k++)
                Emit(new Mote { Shape = k == 1 ? Shape.Flame : Shape.Fire, At = at + Random.insideUnitSphere * size * 0.25f, Way = Random.onUnitSphere * size, Drag = 3f, From = Strong(Color.Lerp(colour, Hot, 0.4f), 2.4f), To = Strong(new Color(0.9f, 0.16f, 0.03f), 0.8f),
                    Size = size * 0.9f, Grow = size * 0.9f, Life = Random.Range(0.25f, 0.45f), Turn = Random.value * 6f, Spin = Random.Range(-2f, 2f) });
            Smoke(at, new Color(0.07f, 0.065f, 0.07f), Mathf.CeilToInt(2 + size), size * 0.9f, size * 1.3f, 1.1f, 0.62f);
            Embers(at, Color.Lerp(colour, Hot, 0.5f), Mathf.CeilToInt(8 * size), 7f + 3f * size, 0.055f, 0.8f);
        }

        /// <summary>A turret's beam, renewed every tick while it burns.</summary>
        void BeamFx(Vector3 from, Vector3 to, Color colour)
        {
            Segment(from, to, colour, 0.085f, 0.14f, 1f);
            if (Random.value < 0.4f) Fire(from, to - from, colour, 0.9f);
            if (Random.value < 0.5f) Splash(to, (from - to).normalized, colour, 0.9f);
            Flash(from, colour, 9f, 0.25f);
            Flash(to, colour, 7f, 0.12f);
        }

        /// <summary>A repair drone at work: a hard narrow welding beam, a white point where it bites, and golden sparks falling off it.</summary>
        void Weld(Vector3 from, Vector3 to, float dt)
        {
            Segment(from, to, new Color(0.35f, 0.85f, 1f), 0.035f * Random.Range(0.8f, 1.2f), Once(dt), 1f);
            if (Random.value < dt * 40f) Pop(Shape.Star, to, Strong(new Color(0.8f, 0.95f, 1f), 2.4f), Random.Range(0.25f, 0.5f), 0.05f);
            if (Random.value < dt * 30f) Embers(to, new Color(1f, 0.66f, 0.18f), 2, 3.2f, 0.022f, 0.55f, (from - to).normalized, 1f);
            if (Random.value < dt * 5f) Smoke(to, new Color(0.3f, 0.33f, 0.36f), 1, 0.12f, 0.3f, 0.7f, 0.18f);
            Flash(to, new Color(0.7f, 0.9f, 1f), 3f, 0.06f);
        }

        /// <summary>The hand's pull: a taut, clear line of force with light racing down it to the palm, and the air rippling round what it holds.</summary>
        void Pull(object key, Vector3 from, Vector3 to, float size, float dt)
        {
            Vector3 along = to - from;
            float length = along.magnitude;
            if (length < 0.05f) return;
            Vector3 way = along / length, aside = Vector3.Cross(way, head.forward).normalized * (0.004f * Mathf.Sin(Time.time * 70f)); // it thrums
            Segment(from, to + aside, new Color(0.05f, 0.4f, 0.9f, 0.22f), 0.022f, Once(dt), 1f);
            Segment(from, to - aside, new Color(0.65f, 0.94f, 1f, 0.6f), 0.005f, Once(dt), 1f);
            if (Random.value < dt * 30f)
                Emit(new Mote { Shape = Shape.Soft, At = to, Way = -way * length / 0.3f, From = Strong(Cyan, 0.8f), To = Strong(White, 1.6f), Size = 0.035f, Life = 0.28f, Streak = 14f });
            float beat = Mathf.Repeat(Time.time * 1.8f, 1f);
            Sphere(key, to, size * (0.7f + 0.7f * beat), new Color(0.05f, 0.16f, 0.24f), 0.15f + 0.85f * beat, 0f, 0.012f); // a ripple that swells and is gone
            Flash(to, Cyan, 4f, 0.06f);
        }

        /// <summary>What the open hands are pulling on.</summary>
        void Hold(float dt)
        {
            foreach (var hand in defense.Hands)
                if (hand.Catch != null)
                    Pull(hand, hand.At + hand.Facing * Vector3.forward * 0.1f, hand.Catch.Position, hand.Catch.Body != null ? hand.Catch.Body.Radius * 1.25f : 0.4f, dt);
        }

        /// <summary>A siphon's hold on a drone: a stream of plasma, drawn off it in beads towards the dish.</summary>
        void Siphon(Vector3 dish, Vector3 prey, Color colour, float dt)
        {
            Vector3 along = dish - prey;
            Segment(prey, dish, new Color(colour.r, colour.g, colour.b, 0.5f), 0.13f, Once(dt), 0.5f);
            if (Random.value < dt * 22f)
                Emit(new Mote { Shape = Shape.Soft, At = prey, Way = along / 0.45f, From = Strong(Color.Lerp(colour, White, 0.5f), 2.5f), To = Strong(colour, 1.5f), Size = 0.26f, Grow = -0.12f, Life = 0.44f, Streak = 2.5f });
            if (Random.value < dt * 10f) Pop(Shape.Crackle, prey, Strong(colour, 1.6f), 1.1f, 0.16f);
        }

        /// <summary>A stasis well: bent light with a storm of fine plasma wheeling down into it, in layers, each its own height and pace.</summary>
        void WellFx(object key, Vector3 eye, Vector3 up, Color hue, float dt)
        {
            Sphere(key, eye, 1.5f + 0.08f * Mathf.Sin(Time.time * 1.7f), hue * 0.05f, 0.1f, 0f, 0.009f);
            Vector3 axis = Vector3.Slerp(up, Vector3.up, 0.35f).normalized, side = Vector3.Cross(axis, Vector3.forward).normalized;
            for (float n = dt * 95f; n > 0f && Random.value < n; n -= 1f) // the grains
            {
                float r = Random.Range(0.7f, 2.9f), layer = Random.Range(-1f, 1f);
                Vector3 off = Quaternion.AngleAxis(Random.Range(0f, 360f), axis) * side * r + axis * (layer * 0.34f * r + 0.35f * (r - 1.2f));
                Emit(new Mote { Shape = Shape.Soft, At = eye + off, Hub = eye, Axis = axis, Whirl = 420f / (0.5f + r), Fall = 1.1f, From = Strong(hue, 0.35f), To = Strong(Color.Lerp(hue, White, 0.45f), 2.6f), Size = Random.Range(0.025f, 0.06f), Life = Random.Range(0.7f, 1.3f), Streak = 7f });
            }
            if (Random.value < dt * 16f) // and the haze they move in
            {
                float r = Random.Range(0.5f, 2f);
                Vector3 off = Quaternion.AngleAxis(Random.Range(0f, 360f), axis) * side * r + axis * (Random.Range(-0.4f, 0.4f) + 0.35f * (r - 1.2f));
                Emit(new Mote { Shape = Random.value < 0.5f ? Shape.Smoke : Shape.Flame, At = eye + off, Hub = eye, Axis = axis, Whirl = 260f / (0.6f + r), Fall = 0.7f, From = Strong(hue, 0.07f), To = Strong(hue, 0.16f), Size = 1.3f, Grow = -0.5f, Life = 1.4f, Turn = Random.value * 6.28f, Spin = 1.6f, Cover = 0.03f });
            }
            if (Random.value < dt * 8f) Pop(Shape.Soft, eye, Strong(hue, 1.1f), 0.7f, 0.25f, -0.3f);
            foreach (var e in sim.Enemies)
                if (e.Stasis > 0f && Random.value < dt * 3f && Vector3.Distance(e.Position, eye) < 14f) Lightning(eye, e.Position, hue, 0.05f, 0.14f, 1);
        }
    }
}
