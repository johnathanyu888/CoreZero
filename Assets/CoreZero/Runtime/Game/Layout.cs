using System;
using UnityEngine;

namespace CoreZero
{
    /// <summary>An axis-aligned block: arena obstacles and nanoshields.</summary>
    public readonly struct Box
    {
        public readonly Vector3 Center, Half;
        public Box(Vector3 center, Vector3 half) { Center = center; Half = half; }

        /// <summary>Signed gap to the block (negative = inside) and the way out.</summary>
        public float Distance(Vector3 point, out Vector3 normal)
        {
            Vector3 q = point - Center;
            var over = new Vector3(Mathf.Abs(q.x) - Half.x, Mathf.Abs(q.y) - Half.y, Mathf.Abs(q.z) - Half.z);
            if (over.x > 0f || over.y > 0f || over.z > 0f)
            {
                var closest = new Vector3(Mathf.Clamp(q.x, -Half.x, Half.x), Mathf.Clamp(q.y, -Half.y, Half.y), Mathf.Clamp(q.z, -Half.z, Half.z));
                Vector3 away = q - closest;
                float length = away.magnitude;
                normal = length > 1e-6f ? away / length : Vector3.up;
                return length;
            }
            int axis = over.x > over.y ? (over.x > over.z ? 0 : 2) : (over.y > over.z ? 1 : 2);
            normal = Vector3.zero;
            normal[axis] = q[axis] < 0f ? -1f : 1f;
            return over[axis];
        }

        public bool Contains(Vector3 point, float pad = 0f) =>
            Mathf.Abs(point.x - Center.x) <= Half.x + pad && Mathf.Abs(point.y - Center.y) <= Half.y + pad &&
            Mathf.Abs(point.z - Center.z) <= Half.z + pad;

        public bool Overlaps(Box other)
        {
            Vector3 d = Center - other.Center, reach = Half + other.Half;
            return Mathf.Abs(d.x) < reach.x && Mathf.Abs(d.y) < reach.y && Mathf.Abs(d.z) < reach.z;
        }

        /// <summary>Does the straight line between two points pass through the block?</summary>
        public bool Crosses(Vector3 from, Vector3 to)
        {
            Vector3 a = from - Center, d = to - from;
            float enter = 0f, leave = 1f;
            for (int i = 0; i < 3; i++)
            {
                if (Mathf.Abs(d[i]) < 1e-6f)
                {
                    if (Mathf.Abs(a[i]) > Half[i]) return false;
                    continue;
                }
                float near = (-Half[i] - a[i]) / d[i], far = (Half[i] - a[i]) / d[i];
                if (near > far) (near, far) = (far, near);
                enter = Mathf.Max(enter, near);
                leave = Mathf.Min(leave, far);
                if (enter > leave) return false;
            }
            return true;
        }
    }

    /// <summary>An armoured plate let flush into the structure: where weapons bolt on.</summary>
    public readonly struct Hardpoint
    {
        public readonly Vector3 At, Up;
        public readonly Vector2 Half; // across the bay, and along it
        public Hardpoint(Vector3 at, Vector3 up, Vector2 half) { At = at; Up = up.normalized; Half = half; }
        public Vector3 Across => Vector3.Cross(Up, Vector3.forward).normalized;

        /// <summary>The nearest seat on the plate to a point, this far in from its edges.</summary>
        public Vector3 Seat(Vector3 point, float edge)
        {
            Vector3 d = point - At;
            float x = Mathf.Max(0f, Half.x - edge), z = Mathf.Max(0f, Half.y - edge);
            return At + Across * Mathf.Clamp(Vector3.Dot(d, Across), -x, x) + Vector3.forward * Mathf.Clamp(d.z, -z, z);
        }
    }

    /// <summary>
    /// The arena: an orbital hangar 120 m wide, 90 from the floor of its pit to its vault, and 240 deep. The reactor sits at the
    /// origin near one end, and the command bridge stands out from it over the pit. Enemies come in at the far end and high in the
    /// sides. What carries weapons stands wide of the flight path: the bridge's wings, leaning masts, and two great arches.
    /// </summary>
    public static class Layout
    {
        public static readonly Vector3 Min = new Vector3(-60f, -36f, -6f), Max = new Vector3(60f, 54f, 234f);
        public static Vector3 Center => (Min + Max) * 0.5f;
        public static Vector3 Half => (Max - Min) * 0.5f;
        /// <summary>The vault's two long edges are cut at 45 degrees by this much. The pit below has upright walls.</summary>
        public const float Chamfer = 30f;
        /// <summary>Beyond this the hangar is empty: drones cross it at a run, and come down to fighting speed inside it.</summary>
        public const float Engage = 96f, Inbound = 3.4f;

        // Arches, masts and wings as portal(), mast() and command_deck() in build_models.py draw them.
        public static readonly float[] Portals = { 44f, 84f }, Pylons = { 20f, 36f, 52f, 68f }, Wings = { 9.6f, 13.6f, 17.6f };
        /// <summary>An arch's inner outline: foot, knee and crown of the leaning leg, and the height of the truss.</summary>
        public static readonly Vector2 Foot = new Vector2(30f, -36f), Knee = new Vector2(26f, 12f), Crown = new Vector2(14f, 24f);

        public static readonly Hardpoint[] Hardpoints = BuildHardpoints();
        public static readonly Box[] Obstacles = BuildObstacles();

        static Hardpoint[] BuildHardpoints()
        {
            var all = new System.Collections.Generic.List<Hardpoint>();
            var sides = new[] { 1f, -1f };
            foreach (float z in Pylons)
                foreach (float s in sides)
                    all.Add(new Hardpoint(new Vector3(16f * s, -7f, z), new Vector3(-0.6f * s, 0.8f, 0f), new Vector2(1.5f, 1.5f)));
            foreach (float x in Wings)
                foreach (float s in sides)
                    all.Add(new Hardpoint(new Vector3(x * s, -2.6f, 5f), Vector3.up, new Vector2(1.5f, 1.5f)));
            foreach (float z in Portals)
                foreach (float s in sides)
                {
                    Vector2 leg = Vector2.Lerp(Foot, Knee, 0.72f), knee = (Knee + Crown) / 2f, up = Knee - Foot, over = Crown - Knee;
                    all.Add(new Hardpoint(new Vector3(6f * s, Crown.y, z), Vector3.down, new Vector2(2.2f, 1.2f)));
                    all.Add(new Hardpoint(new Vector3(knee.x * s, knee.y, z), new Vector3(-over.y * s, over.x, 0f), new Vector2(1.9f, 1.2f)));
                    if (z == Portals[0]) all.Add(new Hardpoint(new Vector3(leg.x * s, leg.y, z), new Vector3(-up.y * s, up.x, 0f), new Vector2(1.9f, 1.2f)));
                }
            return all.ToArray();
        }

        /// <summary>The same structures as upright blocks, for flight paths and lines of fire. Each stays behind the face it stands for.</summary>
        static Box[] BuildObstacles()
        {
            var all = new System.Collections.Generic.List<Box>();
            void Pair(float x0, float x1, float y0, float y1, float z, float thick)
            {
                foreach (float s in new[] { 1f, -1f })
                    all.Add(new Box(new Vector3((x0 + x1) / 2f * s, (y0 + y1) / 2f, z), new Vector3((x1 - x0) / 2f, (y1 - y0) / 2f, thick)));
            }
            foreach (float z in Pylons)
            {
                Pair(17f, 20.5f, Min.y, -20f, z, 1.1f);
                Pair(15.6f, 18.6f, -20f, -8f, z, 1.4f);
            }
            Pair(6.5f, 19.4f, -4.5f, -2.7f, 5f, 1.7f); // from the platform's side; PlatformHalf itself is not set yet when this runs
            foreach (float z in Portals)
            {
                for (int k = 0; k < 4; k++)
                {
                    Vector2 low = Vector2.Lerp(Foot, Knee, k / 4f), high = Vector2.Lerp(Foot, Knee, (k + 1) / 4f);
                    Pair(low.x + 0.05f, low.x + 2.4f, low.y, high.y, z, 1.3f);
                }
                for (int k = 0; k < 6; k++) Pair(Knee.x - 2f * (k + 1) + 0.1f, Knee.x - 2f * k + 2.4f, Knee.y + 2f * (k + 1) + 0.05f, Knee.y + 2f * (k + 1) + 2.2f, z, 1.3f);
                all.Add(new Box(new Vector3(0f, 25.55f, z), new Vector3(Crown.x + 2f, 1.5f, 1.3f)));
            }
            return all.ToArray();
        }

        /// <summary>What else is solid to the player: the bulkhead round the reactor's niche, the gantry, the control deck and the command platform.</summary>
        public static readonly Vector3 Deck = new Vector3(0f, -1.12f, 5.15f);
        public static readonly Box[] Supports =
        {
            Bulkhead(-1, 0), Bulkhead(1, 0), Bulkhead(0, -1), Bulkhead(0, 1),
            NicheCorner(-1, -1), NicheCorner(1, -1), NicheCorner(-1, 1), NicheCorner(1, 1),
            new Box(Deck + new Vector3(0f, -0.62f, -2f), new Vector3(0.6f, 0.15f, 2.05f)), new Box(Deck + new Vector3(0f, 0.25f, 0f), new Vector3(0.97f, 0.28f, 0.2f)),
            Platform,
        };

        /// <summary>The reactor sits in an armoured niche (alcove() in build_models.py): how far out its face stands, and its half width.</summary>
        public const float AlcoveFront = 1.2f, AlcoveReach = 3.2f;

        static Box Bulkhead(int x, int y)
        {
            float outer = y > 0 ? Max.y : -Min.y; // the hall is taller above the reactor than below it
            Vector3 low = x != 0 ? new Vector3(AlcoveReach, Min.y, Min.z) : new Vector3(-AlcoveReach, AlcoveReach, Min.z);
            Vector3 high = x != 0 ? new Vector3(Max.x, Max.y, AlcoveFront) : new Vector3(AlcoveReach, outer, AlcoveFront);
            Vector3 middle = (low + high) / 2f;
            if (x < 0) middle.x = -middle.x;
            if (y < 0) middle.y = -middle.y;
            return new Box(middle, (high - low) / 2f);
        }

        /// <summary>A box whose inner edge lies on the niche's slanting wall: the niche is an octagon.</summary>
        static Box NicheCorner(int x, int y)
        {
            const float from = AlcoveReach * 0.70710678f, half = (AlcoveReach - from) / 2f;
            return new Box(new Vector3(x * (from + half), y * (from + half), (Min.z + AlcoveFront) / 2f), new Vector3(half, half, (AlcoveFront - Min.z) / 2f));
        }

        /// <summary>How far out from the reactor's axis, as its eight-sided niche counts it.</summary>
        static float Across(Vector3 p) => Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y), (Mathf.Abs(p.x) + Mathf.Abs(p.y)) * 0.70710678f);

        /// <summary>The command platform you stand on, cantilevered out of the bulkhead over the bay.</summary>
        public static readonly Vector3 PlatformHalf = new Vector3(6.5f, 0.35f, 3.9f);
        public static Box Platform => new Box(new Vector3(0f, -2.4f, AlcoveFront + 3.9f), PlatformHalf);

        /// <summary>The four throwable cells stand in cradles on the gantry, at your hips as you work the deck.</summary>
        public static Vector3 CellDock(int i) => Deck + new Vector3(i % 2 == 0 ? -0.5f : 0.5f, -0.235f, i < 2 ? -1.65f : -2.05f);

        /// <summary>Openings in the order they unlock: where enemies appear, and which way is in.</summary>
        public static readonly (Vector3 at, Vector3 inward)[] Openings =
        {
            (new Vector3(-16f, -2f, 231f), Vector3.back),
            (new Vector3(16f, -2f, 231f), Vector3.back),
            (new Vector3(-57f, -8f, 144f), Vector3.right),
            (new Vector3(57f, -8f, 144f), Vector3.left),
        };

        public static bool Inside(Vector3 p, float margin = 0f) =>
            p.x >= Min.x + margin && p.x <= Max.x - margin && p.y >= Min.y + margin && p.y <= Max.y - margin &&
            p.z >= Min.z + margin && p.z <= Max.z - margin && Corner(p - Center, Half, Chamfer) >= margin &&
            (p.z >= AlcoveFront + margin || Across(p) <= AlcoveReach - margin);

        /// <summary>Gap from a point, measured from a box's middle, to the nearer of the vault's two cut edges.</summary>
        public static float Corner(Vector3 q, Vector3 half, float chamfer) => (half.x + half.y - chamfer - Mathf.Abs(q.x) - q.y) * 0.70710678f;

        public static Vector3 Clamp(Vector3 p, float margin)
        {
            p = new Vector3(Mathf.Clamp(p.x, Min.x + margin, Max.x - margin), Mathf.Clamp(p.y, Min.y + margin, Max.y - margin),
                Mathf.Clamp(p.z, Min.z + margin, Max.z - margin));
            float over = margin - Corner(p - Center, Half, Chamfer);
            if (over > 0f) p -= new Vector3(Mathf.Sign(p.x - Center.x), 1f, 0f) * (over * 0.70710678f);
            // Out of the bulkhead round the reactor by the shorter way: into the niche, or back out of its face.
            float side = AlcoveReach - margin, deep = AlcoveFront + margin - p.z;
            float beside = Across(p) - side;
            if (deep <= 0f || beside <= 0f) return p;
            if (beside < deep)
            {
                float pull = side / Across(p);
                return new Vector3(p.x * pull, p.y * pull, p.z);
            }
            return new Vector3(p.x, p.y, AlcoveFront + margin);
        }

        /// <summary>The seat nearest to a point, within reach: where a weapon would sit.</summary>
        public static bool NearestFace(Vector3 point, float reach, out Vector3 at, out Vector3 up)
        {
            at = up = Vector3.zero;
            float best = reach;
            foreach (var plate in Hardpoints)
            {
                Vector3 seat = plate.Seat(point, 0.45f);
                float d = Vector3.Distance(seat, point);
                if (d >= best) continue;
                best = d;
                at = seat;
                up = plate.Up;
            }
            return best < reach;
        }

        /// <summary>Does this point lie on a hardpoint that faces this way?</summary>
        public static bool OnHardpoint(Vector3 at, Vector3 up)
        {
            foreach (var plate in Hardpoints)
                if (Vector3.Dot(plate.Up, up) > 0.9f && Vector3.Distance(plate.Seat(at, 0f), at) < 0.02f) return true;
            return false;
        }
    }
}
