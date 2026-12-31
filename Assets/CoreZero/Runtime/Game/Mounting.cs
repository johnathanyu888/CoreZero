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

        // Seven stations round the plinth: the six slots, then the selector knob.
        static Vector3 Around(Turret t, int station, float radius, float height)
        {
            float a = (station + 0.5f) * Mathf.PI * 2f / 7f;
            return t.At + Rotation(t) * new Vector3(Mathf.Cos(a) * radius, height, Mathf.Sin(a) * radius);
        }

        public static Vector3 Part(Turret t, Slot slot) => Around(t, (int)slot, 0.66f, 0.14f);
        public static Vector3 Socket(Turret t, Slot slot) => Around(t, (int)slot, 0.42f, 0.3f);
        public static Vector3 Knob(Turret t) => Around(t, 6, 0.6f, 0.2f);

        public static Color WireColour(Slot slot) =>
            slot == Slot.Chamber ? new Color(1f, 0.4f, 0.02f) : slot == Slot.Feed ? new Color(1f, 0.85f, 0.05f) :
            slot == Slot.Module ? new Color(0.6f, 0.3f, 1f) : new Color(0.3f, 0.9f, 1f);
    }
}
