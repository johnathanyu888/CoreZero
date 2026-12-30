using UnityEngine;

namespace CoreZero
{
    /// <summary>Pure zero-G math, no scene state.</summary>
    public static class ZeroG
    {
        public static Vector3 SoftCap(Vector3 v, float cap, float ease, float dt)
        {
            float speed = v.magnitude;
            if (speed <= cap) return v;
            return v * ((cap + (speed - cap) * Mathf.Exp(-ease * dt)) / speed);
        }

        public static Vector3 Damp(Vector3 v, float rate, float dt) => v * Mathf.Exp(-rate * dt);

        /// <summary>Velocity of a point carried by a body spinning about <paramref name="center"/>.</summary>
        public static Vector3 SpinVelocity(Vector3 point, Vector3 center, Vector3 axis, float degreesPerSecond) =>
            Vector3.Cross(axis.normalized * (degreesPerSecond * Mathf.Deg2Rad), point - center);
    }

    /// <summary>Average of the last few velocity samples, so one noisy tracking frame cannot decide a throw.</summary>
    public class VelocityBuffer
    {
        readonly Vector3[] samples = new Vector3[6];
        int next, count;

        public void Add(Vector3 v)
        {
            samples[next] = v;
            next = (next + 1) % samples.Length;
            if (count < samples.Length) count++;
        }

        public void Clear() => next = count = 0;

        public Vector3 Average
        {
            get
            {
                var sum = Vector3.zero;
                for (int i = 0; i < count; i++) sum += samples[i];
                return count == 0 ? sum : sum / count;
            }
        }
    }
}
