using System.Collections.Generic;
using UnityEngine;

namespace CoreZero
{
    /// <summary>
    /// Shortest way to the reactor from every 3 m cell of the air the drones use (Dijkstra, 26 neighbours, no corner
    /// cutting). Rebuilt only when a nanoshield appears or breaks.
    /// </summary>
    public class FlowField
    {
        public const int Size = 3;
        /// <summary>Not the whole hangar, only the part worth flying through.</summary>
        static readonly Vector3 Low = new Vector3(-45f, -21f, -6f), High = new Vector3(45f, 24f, 234f);
        const float Pad = 1.2f; // bodies keep this far from blocks. shortcut: one field for all sizes; add a second if the big ones clip
        const int Unreached = int.MaxValue;
        static readonly int X = Mathf.RoundToInt(High.x - Low.x) / Size, Y = Mathf.RoundToInt(High.y - Low.y) / Size,
            Z = Mathf.RoundToInt(High.z - Low.z) / Size;

        readonly bool[] solid = new bool[X * Y * Z];
        readonly int[] cost = new int[X * Y * Z]; // tenths of a cell to the reactor
        readonly List<int>[] buckets = new List<int>[32];

        static int Index(int x, int y, int z) => x + X * (y + Y * z);
        static Vector3 CellCenter(int x, int y, int z) => Low + new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * Size;
        static void Cell(Vector3 p, out int x, out int y, out int z)
        {
            x = Mathf.Clamp(Mathf.FloorToInt((p.x - Low.x) / Size), 0, X - 1);
            y = Mathf.Clamp(Mathf.FloorToInt((p.y - Low.y) / Size), 0, Y - 1);
            z = Mathf.Clamp(Mathf.FloorToInt((p.z - Low.z) / Size), 0, Z - 1);
        }

        public void Build(IEnumerable<Box> blocks)
        {
            for (int i = 0; i < solid.Length; i++) solid[i] = !Layout.Inside(CellCenter(i % X, i / X % Y, i / (X * Y)), 0.3f); // the cut corners
            foreach (var box in blocks)
            {
                Cell(box.Center - box.Half - Vector3.one * Pad, out int x0, out int y0, out int z0);
                Cell(box.Center + box.Half + Vector3.one * Pad, out int x1, out int y1, out int z1);
                for (int z = z0; z <= z1; z++)
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (box.Contains(CellCenter(x, y, z), Pad)) solid[Index(x, y, z)] = true;
            }

            for (int i = 0; i < buckets.Length; i++) (buckets[i] ??= new List<int>()).Clear();
            int pending = 0;
            float goal = Balance.CoreRadius + 1f;
            for (int z = 0; z < Z; z++)
            for (int y = 0; y < Y; y++)
            for (int x = 0; x < X; x++)
            {
                int i = Index(x, y, z);
                bool arrived = CellCenter(x, y, z).magnitude < goal;
                cost[i] = arrived ? 0 : Unreached;
                if (arrived) { buckets[0].Add(i); pending++; }
            }
            for (int now = 0; pending > 0; now++)
            {
                var bucket = buckets[now % buckets.Length];
                for (int b = 0; b < bucket.Count; b++)
                {
                    int i = bucket[b];
                    pending--;
                    if (cost[i] != now) continue; // reached sooner another way
                    int x = i % X, y = i / X % Y, z = i / (X * Y);
                    for (int dz = -1; dz <= 1; dz++)
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int axes = Mathf.Abs(dx) + Mathf.Abs(dy) + Mathf.Abs(dz);
                        if (axes == 0 || !Open(x, y, z, dx, dy, dz)) continue;
                        int n = Index(x + dx, y + dy, z + dz);
                        int next = now + (axes == 1 ? 10 : axes == 2 ? 14 : 17);
                        if (next >= cost[n]) continue;
                        cost[n] = next;
                        buckets[next % buckets.Length].Add(n);
                        pending++;
                    }
                }
                bucket.Clear();
            }
        }

        /// <summary>Can a body step from a cell by this offset? Diagonals need every straight part clear too.</summary>
        bool Open(int x, int y, int z, int dx, int dy, int dz)
        {
            int nx = x + dx, ny = y + dy, nz = z + dz;
            if (nx < 0 || ny < 0 || nz < 0 || nx >= X || ny >= Y || nz >= Z || solid[Index(nx, ny, nz)]) return false;
            if (dx != 0 && solid[Index(nx, y, z)]) return false;
            if (dy != 0 && solid[Index(x, ny, z)]) return false;
            return dz == 0 || !solid[Index(x, y, nz)];
        }

        /// <summary>The nearest open cell to a point, so a body pushed against a block still knows its way.</summary>
        int Near(Vector3 p)
        {
            Cell(p, out int x, out int y, out int z);
            int best = Index(x, y, z);
            if (cost[best] != Unreached) return best;
            float nearest = float.MaxValue;
            for (int dz = -2; dz <= 2; dz++)
            for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int nx = x + dx, ny = y + dy, nz = z + dz;
                if (nx < 0 || ny < 0 || nz < 0 || nx >= X || ny >= Y || nz >= Z || cost[Index(nx, ny, nz)] == Unreached) continue;
                float d = (CellCenter(nx, ny, nz) - p).sqrMagnitude;
                if (d < nearest) { nearest = d; best = Index(nx, ny, nz); }
            }
            return best;
        }

        public bool Reaches(Vector3 p) => cost[Near(p)] != Unreached;

        /// <summary>Metres still to travel.</summary>
        public float Distance(Vector3 p)
        {
            int c = cost[Near(p)];
            return c == Unreached ? float.MaxValue : c * 0.1f * Size;
        }

        public bool Clear(Vector3 from, Vector3 to)
        {
            int steps = Mathf.CeilToInt(Vector3.Distance(from, to) / 0.8f);
            for (int i = 1; i <= steps; i++)
            {
                Cell(Vector3.Lerp(from, to, i / (float)steps), out int x, out int y, out int z);
                if (solid[Index(x, y, z)]) return false;
            }
            return true;
        }

        /// <summary>Just off the bridge's bow, above its rail: every route comes in over it.</summary>
        static readonly Vector3 Door = new Vector3(0f, 0.4f, 13f);

        readonly List<Vector3> ahead = new List<Vector3>();

        /// <summary>Where to head from here: the furthest point down the field that is straight ahead.</summary>
        public Vector3 Next(Vector3 from)
        {
            int at = Near(from);
            if (cost[at] == 0 || cost[at] == Unreached) return Vector3.zero;
            if (from.z > Door.z + 2f && Clear(from, Door)) return Door; // nothing in the way
            ahead.Clear();
            while (cost[at] > 0 && ahead.Count < 120)
            {
                int x = at % X, y = at / X % Y, z = at / (X * Y), best = at;
                for (int dz = -1; dz <= 1; dz++)
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (Open(x, y, z, dx, dy, dz) && cost[Index(x + dx, y + dy, z + dz)] < cost[best]) best = Index(x + dx, y + dy, z + dz);
                if (best == at) break;
                at = best;
                ahead.Add(CellCenter(at % X, at / X % Y, at / (X * Y)));
            }
            for (int k = ahead.Count - 1; k > 0; k -= 1 + k / 8) // the far end first: it is usually in sight
                if (Clear(from, ahead[k])) return ahead[k];
            return ahead.Count > 0 ? ahead[0] : Vector3.zero;
        }

        /// <summary>The whole route from a point, as drawn for the player before a round.</summary>
        public void Trace(Vector3 from, List<Vector3> points)
        {
            points.Clear();
            points.Add(from);
            for (int i = 0; i < 200 && from.magnitude > Balance.CoreRadius + 1.2f; i++)
            {
                Vector3 next = Next(from);
                if ((next - from).sqrMagnitude < 0.01f) break;
                from = next;
                points.Add(from);
            }
        }
    }
}
