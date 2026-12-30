using UnityEngine;

namespace CoreZero
{
    public class EnergyCell : MonoBehaviour
    {
        public float radius = 0.15f;
        public float bounce = 0.8f;
        public Vector3 velocity;
        [System.NonSerialized] public bool held;

        public void Simulate(float dt, Surface[] surfaces)
        {
            if (held) return;
            velocity = ZeroG.Damp(velocity, 0.05f, dt);
            // shortcut: swept in sub-steps small enough for thrown speeds, use a ray sweep if cells ever exceed ~60 m/s.
            int steps = Mathf.Max(1, Mathf.CeilToInt(velocity.magnitude * dt / radius));
            for (int i = 0; i < steps; i++)
            {
                transform.position += velocity * (dt / steps);
                foreach (var s in surfaces)
                {
                    float gap = s.Distance(transform.position, out var n) - radius;
                    if (gap >= 0f) continue;
                    transform.position -= n * gap;
                    Vector3 relative = velocity - s.VelocityAt(transform.position);
                    float into = Vector3.Dot(relative, n);
                    if (into < 0f) velocity -= n * ((1f + bounce) * into);
                }
            }
        }
    }
}
