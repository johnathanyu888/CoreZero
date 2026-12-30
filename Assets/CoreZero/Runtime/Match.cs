using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.XR.OpenXR.Features.Meta;
#endif

namespace CoreZero
{
    /// <summary>The only Update loop: advances match time, then rings, player and cells in that order.</summary>
    public class Match : MonoBehaviour
    {
        public PlayerRig player;
        public Surface[] surfaces;
        public EnergyCell[] cells;
        public Defense defense; // absent in the movement gym

        public float MatchTime { get; private set; }

        InputActionMap map;
        InputAction[,] actions;

        void OnEnable()
        {
            map = new InputActionMap("hands");
            actions = new InputAction[2, 10];
            string[] controls = { "devicePosition", "deviceRotation", "gripPressed", "primaryButton", "secondaryButton", "thumbstickClicked", "thumbstick", "triggerPressed", "pointerRotation", "menu" };
            for (int h = 0; h < 2; h++)
                for (int c = 0; c < controls.Length; c++)
                    actions[h, c] = map.AddAction($"{h}{controls[c]}", InputActionType.PassThrough,
                        $"<XRController>{{{(h == 0 ? "LeftHand" : "RightHand")}}}/{controls[c]}");
            map.Enable();
        }

        void OnDisable() => map.Dispose();

        /// <summary>Head-relative origin (start does not depend on player height), foveation and 90 Hz.</summary>
        IEnumerator Start()
        {
            var inputs = new List<XRInputSubsystem>();
            SubsystemManager.GetSubsystems(inputs);
            foreach (var input in inputs) input.TrySetTrackingOriginMode(TrackingOriginModeFlags.Device);

#if UNITY_ANDROID && !UNITY_EDITOR
            var displays = new List<XRDisplaySubsystem>();
            // The XR session may not be ready on the first frames, so retry briefly.
            for (int attempt = 0; attempt < 20; attempt++)
            {
                SubsystemManager.GetSubsystems(displays);
                if (displays.Count > 0 && displays[0].running)
                {
                    displays[0].foveatedRenderingLevel = 1f;
                    if (displays[0].TryRequestDisplayRefreshRate(90f)) yield break;
                }
                yield return new WaitForSeconds(0.25f);
            }
            Debug.LogWarning("CoreZero: the headset did not accept a 90 Hz request.");
#else
            yield break;
#endif
        }

        HandInput Read(int h)
        {
            // Aim with the pointer pose; the device (grip) pose is tilted well away from where a hand points.
            var rotation = actions[h, 8].ReadValue<Quaternion>();
            if (rotation == default) rotation = actions[h, 1].ReadValue<Quaternion>();
            return new HandInput
            {
                position = actions[h, 0].ReadValue<Vector3>(),
                rotation = rotation == default ? Quaternion.identity : rotation,
                grip = actions[h, 2].ReadValue<float>() > 0.5f,
                thrust = actions[h, 3].ReadValue<float>() > 0.5f,
                boost = actions[h, 4].ReadValue<float>() > 0.5f,
                stickClick = actions[h, 5].ReadValue<float>() > 0.5f,
                turn = actions[h, 6].ReadValue<Vector2>().x,
                stickY = actions[h, 6].ReadValue<Vector2>().y,
                trigger = actions[h, 7].ReadValue<float>() > 0.5f,
                menu = actions[h, 9].ReadValue<float>() > 0.5f
            };
        }

        void Update() => Step(Mathf.Min(Time.deltaTime, 0.05f), Read(0), Read(1));

        public void Step(float dt, HandInput left, HandInput right)
        {
            if (defense != null && defense.Paused(dt, ref left, ref right))
            {
                player.Pose(left, right);
                return;
            }
            MatchTime += dt;
            foreach (var s in surfaces) s.SetTime(MatchTime);
            if (defense != null) defense.Step(dt, ref left, ref right);
            player.Simulate(dt, left, right, surfaces, cells);
            foreach (var cell in cells) cell.Simulate(dt, surfaces);
            if (defense != null) defense.Render(dt);
        }
    }
}
