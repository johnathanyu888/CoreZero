using TMPro;
using UnityEngine;

namespace CoreZero
{
    /// <summary>Peripheral vignette under acceleration, plus an FPS and boost readout.</summary>
    public class ComfortHud : MonoBehaviour
    {
        public PlayerRig player;
        public Renderer vignette;
        public TMP_Text readout;
        public float fullAtAcceleration = 20f;
        [Range(0f, 1f)] public float strength = 0.85f;

        static readonly int Alpha = Shader.PropertyToID("_Alpha");
        MaterialPropertyBlock block;
        Vector3 lastVelocity;
        float alpha, fpsTime;
        int frames;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // Riding a surface by hand is self-caused motion, so only free flight darkens the edges.
            float acceleration = player.GrabbedSurface == null ? (player.Velocity - lastVelocity).magnitude / dt : 0f;
            lastVelocity = player.Velocity;
            float target = Mathf.Clamp01(acceleration / fullAtAcceleration) * strength;
            alpha = Mathf.Max(target, alpha - 1.5f * dt); // instant attack: a boost is a single-frame spike
            vignette.enabled = alpha > 0.01f;
            block ??= new MaterialPropertyBlock();
            block.SetFloat(Alpha, alpha);
            vignette.SetPropertyBlock(block);

            frames++;
            fpsTime += Time.unscaledDeltaTime;
            if (fpsTime < 0.5f || readout == null) return;
            readout.text = $"{frames / fpsTime:0} FPS  {player.Velocity.magnitude:0.0} m/s  " +
                           (player.BoostReadyIn > 0f ? $"boost {player.BoostReadyIn:0.0}s" : "BOOST");
            frames = 0;
            fpsTime = 0f;
        }
    }
}
