using System;
using UnityEngine;

namespace CoreZero
{
    /// <summary>Controller state in rig (tracking) space.</summary>
    public struct HandInput
    {
        public Vector3 position;
        public Quaternion rotation;
        public bool grip, thrust, boost, stickClick, trigger, menu;
        public float turn, stickY;
    }

    /// <summary>Echo-style zero-G body: push off surfaces, coast, thrust, boost, brake, throw.</summary>
    public class PlayerRig : MonoBehaviour
    {
        public Transform head;
        public Transform[] handVisuals = new Transform[2];

        [Header("Movement")]
        public float drag = 0.08f;
        public float softCap = 13f;
        public float boostCap = 20f;
        public float thrustAcceleration = 4.5f;
        public float boostImpulse = 9f;
        public float boostCooldown = 3f;
        public float brakeRate = 4f;
        public float bodyRadius = 0.25f;

        [Header("Hands")]
        public float grabReach = 0.2f;

        [Header("Turning")]
        public bool smoothTurn;
        public float snapDegrees = 30f;
        public float smoothDegreesPerSecond = 90f;

        public Vector3 Velocity { get; set; }
        public float BoostReadyIn { get; private set; }

        class Hand
        {
            public bool wasGrip, wasBoost, seen;
            public Vector3 previous;
            public readonly VelocityBuffer motion = new VelocityBuffer(); // world axes, relative to the rig
            public Surface surface;
            public Vector3 anchor; // local to surface
            public EnergyCell cell;
        }

        readonly Hand[] hands = { new Hand(), new Hand() };
        readonly HandInput[] input = new HandInput[2];
        int anchorHand = -1;
        bool turnArmed = true;
        float boostWindow;

        public bool HandBusy(int i) => hands[i].surface != null || hands[i].cell != null;
        public Surface GrabbedSurface => anchorHand < 0 ? null : hands[anchorHand].surface;

        public void Simulate(float dt, HandInput left, HandInput right, Surface[] surfaces, EnergyCell[] cells)
        {
            if (dt <= 0f) return;
            Turn(dt, right.turn);
            BoostReadyIn = Mathf.Max(0f, BoostReadyIn - dt);
            boostWindow = Mathf.Max(0f, boostWindow - dt);

            input[0] = left;
            input[1] = right;
            for (int i = 0; i < 2; i++)
            {
                var hand = hands[i];
                if (hand.seen) hand.motion.Add(transform.rotation * ((input[i].position - hand.previous) / dt));
                hand.previous = input[i].position;
                hand.seen = true;
                Vector3 world = transform.TransformPoint(input[i].position);

                if (input[i].grip && !hand.wasGrip) Grab(i, world, surfaces, cells);
                else if (!input[i].grip && hand.wasGrip) Release(i);
                hand.wasGrip = input[i].grip;

                // A palm that is holding something does not fire its thruster.
                if (input[i].thrust && hand.surface == null && hand.cell == null)
                    Velocity += transform.rotation * input[i].rotation * Vector3.forward * (thrustAcceleration * dt);

                if (input[i].boost && !hand.wasBoost && BoostReadyIn <= 0f && anchorHand < 0)
                {
                    Velocity += head.forward * boostImpulse;
                    BoostReadyIn = boostCooldown;
                    boostWindow = 1.5f;
                }
                hand.wasBoost = input[i].boost;

                if (handVisuals[i] != null)
                    handVisuals[i].SetLocalPositionAndRotation(input[i].position, input[i].rotation);
            }

            if (anchorHand >= 0) HoldOn(input[anchorHand]);
            else
            {
                Velocity = ZeroG.Damp(Velocity, drag, dt);
                Velocity = ZeroG.SoftCap(Velocity, boostWindow > 0f ? boostCap : softCap, 3f, dt);
            }
            if (left.stickClick && right.stickClick) Velocity = ZeroG.Damp(Velocity, brakeRate, dt);
            if (anchorHand < 0) transform.position += Velocity * dt;

            Collide(surfaces);

            // Placed after the body has moved, or a held cell trails the hand at speed.
            for (int i = 0; i < 2; i++)
                if (hands[i].cell != null) hands[i].cell.transform.position = transform.TransformPoint(input[i].position);
        }

        /// <summary>Paused: let go of everything and only keep the gloves following the controllers.</summary>
        public void Pose(HandInput left, HandInput right)
        {
            anchorHand = -1;
            input[0] = left;
            input[1] = right;
            for (int i = 0; i < 2; i++)
            {
                var hand = hands[i];
                if (hand.cell != null) { hand.cell.held = false; hand.cell.velocity = Vector3.zero; hand.cell = null; }
                hand.surface = null;
                hand.wasGrip = false;
                hand.seen = false; // no velocity spike on resume
                hand.motion.Clear();
                if (handVisuals[i] != null) handVisuals[i].SetLocalPositionAndRotation(input[i].position, input[i].rotation);
            }
        }

        void Grab(int i, Vector3 world, Surface[] surfaces, EnergyCell[] cells)
        {
            var hand = hands[i];
            foreach (var cell in cells)
            {
                if (cell.held || !cell.gameObject.activeSelf || Vector3.Distance(world, cell.transform.position) > cell.radius + grabReach) continue;
                cell.held = true;
                hand.cell = cell;
                return;
            }

            float best = grabReach;
            foreach (var s in surfaces)
            {
                float gap = s.Distance(world, out _);
                if (gap <= best) { best = gap; hand.surface = s; }
            }
            if (hand.surface == null) return;
            hand.anchor = hand.surface.transform.InverseTransformPoint(world);
            anchorHand = i; // the newest grip steers
        }

        void Release(int i)
        {
            var hand = hands[i];
            if (hand.cell != null)
            {
                hand.cell.transform.position = transform.TransformPoint(hand.previous);
                hand.cell.velocity = Velocity + hand.motion.Average;
                hand.cell.held = false;
                hand.cell = null;
                return;
            }
            if (hand.surface == null) return;

            var released = hand.surface;
            hand.surface = null;
            if (anchorHand != i) return;

            int other = 1 - i;
            if (hands[other].surface != null)
            {
                anchorHand = other;
                // Re-anchor where the other hand is now, so the body does not jump.
                hands[other].anchor = hands[other].surface.transform.InverseTransformPoint(
                    transform.TransformPoint(hands[other].previous));
                return;
            }
            anchorHand = -1;
            Vector3 point = transform.TransformPoint(hand.previous);
            Velocity = released.VelocityAt(point) - hand.motion.Average;
            if (Velocity.magnitude > softCap) boostWindow = 1.5f; // ring slingshot
        }

        /// <summary>Move the body so the gripping hand stays on its point of the surface.</summary>
        void HoldOn(HandInput input)
        {
            var hand = hands[anchorHand];
            Vector3 anchor = hand.surface.transform.TransformPoint(hand.anchor);
            transform.position = anchor - transform.rotation * input.position;
            Velocity = hand.surface.VelocityAt(anchor) - hand.motion.Average;
        }

        void Turn(float dt, float stick)
        {
            float degrees = 0f;
            if (smoothTurn) { if (Mathf.Abs(stick) > 0.2f) degrees = stick * smoothDegreesPerSecond * dt; }
            else if (turnArmed && Mathf.Abs(stick) > 0.7f) { degrees = Mathf.Sign(stick) * snapDegrees; turnArmed = false; }
            else if (Mathf.Abs(stick) < 0.3f) turnArmed = true;
            if (degrees == 0f) return;

            // Yaw only (locked horizon), pivoting on the head so the view does not swing sideways.
            transform.RotateAround(head.position, Vector3.up, degrees);
            if (!smoothTurn) foreach (var hand in hands) hand.motion.Clear();
        }

        void Collide(Surface[] surfaces)
        {
            foreach (var s in surfaces)
            {
                float gap = s.Distance(head.position, out var n) - bodyRadius;
                if (gap >= 0f) continue;
                transform.position -= n * gap;
                float into = Vector3.Dot(Velocity - s.VelocityAt(head.position), n);
                if (into < 0f) Velocity -= n * into; // slide, no bounce
            }
        }
    }
}
