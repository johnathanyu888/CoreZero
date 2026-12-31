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

    /// <summary>
    /// The arena. The reactor sits at the origin near one end; enemies come in at the far end and its sides.
    /// Obstacles stay off the middle line so the far openings can be seen from the reactor end.
    /// </summary>
    public static class Layout
    {
        public static readonly Vector3 Min = new Vector3(-12f, -9f, -6f), Max = new Vector3(12f, 9f, 54f);
        public static Vector3 Center => (Min + Max) * 0.5f;
        public static Vector3 Half => (Max - Min) * 0.5f;

        public static readonly Box[] Obstacles = Mirrored(
            new Box(new Vector3(7f, 0f, 9f), new Vector3(1f, 2f, 1f)),
            new Box(new Vector3(5.5f, 5f, 17f), new Vector3(1.5f, 0.75f, 1.5f)),
            new Box(new Vector3(5.5f, -5f, 17f), new Vector3(1.5f, 0.75f, 1.5f)),
            new Box(new Vector3(7.5f, 0.5f, 26f), new Vector3(1.25f, 1.25f, 1.25f)),
            new Box(new Vector3(3.5f, -4f, 31f), new Vector3(1.25f, 1f, 1.25f)),
            new Box(new Vector3(7.5f, -1f, 38f), new Vector3(0.75f, 3f, 1f)),
            new Box(new Vector3(4f, 4.5f, 43f), new Vector3(2f, 0.75f, 1f)));

        /// <summary>Openings in the order they unlock: where enemies appear, and which way is in.</summary>
        public static readonly (Vector3 at, Vector3 inward)[] Openings =
        {
            (new Vector3(-6f, 0f, 53f), Vector3.back),
            (new Vector3(6f, 0f, 53f), Vector3.back),
            (new Vector3(-11f, 3f, 40f), Vector3.right),
            (new Vector3(11f, -3f, 40f), Vector3.left),
        };

        static Box[] Mirrored(params Box[] right)
        {
            var all = new Box[right.Length * 2];
            for (int i = 0; i < right.Length; i++)
            {
                all[i * 2] = right[i];
                all[i * 2 + 1] = new Box(Vector3.Scale(right[i].Center, new Vector3(-1f, 1f, 1f)), right[i].Half);
            }
            return all;
        }

        public static bool Inside(Vector3 p, float margin = 0f) =>
            p.x >= Min.x + margin && p.x <= Max.x - margin && p.y >= Min.y + margin && p.y <= Max.y - margin &&
            p.z >= Min.z + margin && p.z <= Max.z - margin;

        public static Vector3 Clamp(Vector3 p, float margin) => new Vector3(
            Mathf.Clamp(p.x, Min.x + margin, Max.x - margin), Mathf.Clamp(p.y, Min.y + margin, Max.y - margin),
            Mathf.Clamp(p.z, Min.z + margin, Max.z - margin));

        /// <summary>The obstacle face nearest to a point, within reach: where a weapon would sit.</summary>
        public static bool NearestFace(Vector3 point, float reach, out Vector3 at, out Vector3 up)
        {
            at = up = Vector3.zero;
            float best = reach;
            foreach (var box in Obstacles)
            {
                float d = Mathf.Abs(box.Distance(point, out _));
                if (d >= best) continue;
                // Snap onto one face, a little in from its edges.
                Vector3 q = point - box.Center;
                int axis = 0;
                for (int i = 1; i < 3; i++)
                    if (Mathf.Abs(q[i]) - box.Half[i] > Mathf.Abs(q[axis]) - box.Half[axis]) axis = i;
                var on = q;
                for (int i = 0; i < 3; i++)
                {
                    float edge = Mathf.Max(0f, box.Half[i] - 0.45f);
                    on[i] = i == axis ? (q[i] < 0f ? -box.Half[i] : box.Half[i]) : Mathf.Clamp(q[i], -edge, edge);
                }
                best = d;
                at = box.Center + on;
                up = Vector3.zero;
                up[axis] = q[axis] < 0f ? -1f : 1f;
            }
            return best < reach;
        }
    }
}
