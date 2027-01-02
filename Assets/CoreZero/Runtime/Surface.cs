using UnityEngine;

namespace CoreZero
{
    /// <summary>Anything that can be grabbed, pushed off and collided with. Analytic, so moving rings cannot tunnel or jitter.</summary>
    public class Surface : MonoBehaviour
    {
        public enum Shape { InsideSphere, Sphere, Ring, InsideBox, Box }

        public Shape shape;
        public float radius = 1f;
        public float tubeRadius = 0.4f;
        public Vector3 half = Vector3.one; // boxes only, axis aligned
        public float chamfer; // InsideBox only: how much of the long edges is cut off at 45 degrees
        [Tooltip("Degrees per second about spinAxis. 0 = static.")]
        public float spinSpeed;
        public Vector3 spinAxis = Vector3.up;

        // Motion is piecewise: each segment is a pure function of match time, so changes stay continuous.
        Quaternion segmentRotation;
        float segmentStart, lastTime;
        bool initialised;

        /// <summary>Pose is a pure function of match time, so every client agrees on it.</summary>
        public void SetTime(float time)
        {
            Initialise();
            lastTime = time;
            if (spinSpeed != 0f)
                transform.rotation = Quaternion.AngleAxis(spinSpeed * (time - segmentStart), spinAxis.normalized) * segmentRotation;
        }

        /// <summary>Start a new motion segment from the current pose.</summary>
        public void SetSpin(float speed, Vector3 axis)
        {
            Initialise();
            SetTime(lastTime);
            segmentRotation = transform.rotation;
            segmentStart = lastTime;
            spinSpeed = speed;
            spinAxis = axis;
        }

        void Initialise()
        {
            if (initialised) return;
            segmentRotation = transform.rotation;
            initialised = true;
        }

        public Vector3 VelocityAt(Vector3 point) =>
            ZeroG.SpinVelocity(point, transform.position, spinAxis, spinSpeed);

        /// <summary>Signed gap to the surface (negative = inside solid) and the direction out of the solid.</summary>
        public float Distance(Vector3 point, out Vector3 normal)
        {
            if (shape == Shape.Ring)
            {
                Vector3 p = transform.InverseTransformPoint(point);
                var flat = new Vector3(p.x, 0f, p.z);
                Vector3 onCircle = (flat.sqrMagnitude > 1e-8f ? flat.normalized : Vector3.right) * radius;
                Vector3 away = p - onCircle;
                normal = transform.TransformDirection(away.sqrMagnitude > 1e-8f ? away.normalized : Vector3.up);
                return away.magnitude - tubeRadius;
            }

            if (shape == Shape.Box) return new Box(transform.position, half).Distance(point, out normal);
            if (shape == Shape.InsideBox)
            {
                Vector3 q = point - transform.position;
                float gap = float.MaxValue;
                normal = Vector3.up;
                for (int axis = 0; axis < 3; axis++)
                {
                    float d = half[axis] - Mathf.Abs(q[axis]);
                    if (d >= gap) continue;
                    gap = d;
                    normal = Vector3.zero;
                    normal[axis] = q[axis] > 0f ? -1f : 1f;
                }
                float corner = chamfer > 0f ? Layout.Corner(q, half, chamfer) : float.MaxValue;
                if (corner < gap)
                {
                    gap = corner;
                    normal = new Vector3(-Mathf.Sign(q.x), -1f, 0f) * 0.70710678f;
                }
                return gap;
            }

            Vector3 offset = point - transform.position;
            Vector3 dir = offset.sqrMagnitude > 1e-8f ? offset.normalized : Vector3.up;
            normal = shape == Shape.InsideSphere ? -dir : dir;
            return shape == Shape.InsideSphere ? radius - offset.magnitude : offset.magnitude - radius;
        }
    }
}
