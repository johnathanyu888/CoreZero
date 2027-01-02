using UnityEngine;

namespace CoreZero
{
    /// <summary>Where the hands find things on a weapon. Shared by the view and the hands so they cannot disagree.</summary>
    public static class Mounting
    {
        public static Quaternion Rotation(Turret t)
        {
            Vector3 forward = Vector3.ProjectOnPlane(Vector3.forward, t.Up);
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(Vector3.up, t.Up);
            return Quaternion.LookRotation(forward.normalized, t.Up);
        }

        // Seven stations round the plinth: the six slots, and one left free.
        static Vector3 Around(Turret t, float station, float radius, float height)
        {
            float a = (station + 0.5f) * Mathf.PI * 2f / 7f;
            return t.At + Rotation(t) * new Vector3(Mathf.Cos(a) * radius, height, Mathf.Sin(a) * radius);
        }

        public static Vector3 Part(Turret t, Slot slot) => Around(t, (int)slot, 0.66f, 0.14f);
        public static Vector3 Socket(Turret t, Slot slot) => Around(t, (int)slot, 0.4f, 0.2f); // on the foot's toothed collar
        public static Vector3 Knob(Turret t) => Around(t, 2.5f, 0.56f, 0.05f); // bolted to the seat between two parts, on its lower side

        /// <summary>The way a cable takes: out of the part, low over the seat, and up into its clamp on the collar.</summary>
        public static Vector3 Run(Turret t, Vector3 part, Vector3 plug, float u)
        {
            Vector3 a = part + t.Up * 0.05f, d = plug, b = a + t.Up * 0.13f, c = d + Vector3.ProjectOnPlane(part - t.At, t.Up).normalized * 0.13f + t.Up * 0.02f;
            float w = 1f - u;
            return w * w * w * a + 3f * w * w * u * b + 3f * w * u * u * c + u * u * u * d;
        }

        public static Color WireColour(Slot slot) =>
            slot == Slot.Chamber ? new Color(1f, 0.4f, 0.02f) : slot == Slot.Feed ? new Color(0.85f, 0.92f, 1f) :
            slot == Slot.Module ? new Color(1f, 0.05f, 0.05f) : new Color(0.05f, 0.75f, 0.9f);
    }
}
