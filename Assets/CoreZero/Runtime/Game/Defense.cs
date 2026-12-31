using System.Collections.Generic;
using UnityEngine;

namespace CoreZero
{
    /// <summary>Connects the simulation to the player's hands: build, shoot, repair, rip, throw, levers, cards.</summary>
    public class Defense : MonoBehaviour
    {
        public Match match;
        public PlayerRig player;
        public DefenseView view;
        public Surface[] rings;
        public Transform[] levers;
        public EnergyCell[] cells;
        public int seed; // 0 = a new run each time

        public Sim Sim { get; private set; }
        public Menu Menu { get; private set; }
        public float Amplified { get; private set; }
        public bool PaletteOpen { get; private set; }
        public Transform[] PaletteSlots { get; private set; }
        Transform[] paletteOrbs;
        public Core SelectedCore { get; private set; }

        readonly Vector3[] previous = new Vector3[2];
        readonly VelocityBuffer[] motion = { new VelocityBuffer(), new VelocityBuffer() };
        readonly bool[] wasGrip = new bool[2], claimed = new bool[2];
        readonly float[] fireCooldown = new float[2], cellRespawn = new float[8];
        readonly bool[] cellHeld = new bool[8], cellLive = new bool[8];
        readonly Pod[] handPod = new Pod[2];
        Surface lastSurface;
        float lastBoost, endTime;

        void Awake() => Initialise();

        void Start() => Menu.Boot();

        public bool Paused(float dt, ref HandInput left, ref HandInput right)
        {
            Initialise();
            if (!Menu.Step(dt, ref left, ref right)) return false;
            for (int i = 0; i < 2; i++)
            {
                motion[i].Clear();
                previous[i] = (i == 0 ? left : right).position;
                wasGrip[i] = claimed[i] = false;
            }
            return true;
        }

        public void Initialise()
        {
            if (Sim != null) return;
            Sim = new Sim(rings, seed != 0 ? seed : System.Environment.TickCount);
            view.Initialise(this);
            PaletteSlots = view.PaletteSlots;
            paletteOrbs = view.PaletteOrbs;
            Menu = new Menu(this, view.glow);
        }

        public void Step(float dt, ref HandInput left, ref HandInput right)
        {
            Initialise();
            Amplified = Mathf.Max(0f, Amplified - dt);
            Hand(0, dt, ref left, right);
            Hand(1, dt, ref right, left);
            Cells(dt);
            Movement();
            Sim.Step(dt, player.head.position);
            End(dt);
        }

        /// <summary>Drawn after the player has moved, so wrist UI does not trail the hands.</summary>
        public void Render(float dt)
        {
            for (int i = 0; i < 2; i++)
                if (handPod[i] != null) handPod[i].Position = player.transform.TransformPoint(previous[i]);
            view.Render(dt);
        }

        void Hand(int i, float dt, ref HandInput input, HandInput other)
        {
            var rig = player.transform;
            Vector3 world = rig.TransformPoint(input.position);
            motion[i].Add(rig.rotation * ((input.position - previous[i]) / dt));
            previous[i] = input.position;
            bool pressed = input.grip && !wasGrip[i];
            wasGrip[i] = input.grip;
            if (i == 0) PaletteOpen = input.stickY > 0.7f;

            if (handPod[i] != null)
            {
                handPod[i].Position = world;
                if (!input.grip)
                {
                    if (i == 1 && OverPalette(world)) Sim.Scrap(handPod[i]); // back in the shop
                    else Sim.ThrowPod(handPod[i], player.Velocity + motion[i].Average);
                    handPod[i] = null;
                }
            }
            if (pressed) claimed[i] = TryClaim(i, world);
            if (claimed[i])
            {
                if (!input.grip) claimed[i] = false;
                input.grip = false; // the body must not also grab a surface with this hand
                return;
            }

            fireCooldown[i] -= dt;
            if (!input.trigger || player.HandBusy(i) || handPod[i] != null || (i == 0 && PaletteOpen)) return;
            Vector3 forward = rig.rotation * input.rotation * Vector3.forward;
            var damaged = DamagedTurretAlong(world, forward);
            if (damaged != null)
            {
                Sim.RepairTurret(damaged, 30f * (1f + 0.5f * Sim.Count(Boost.Repair)) * dt);
                Sim.Events.Add(new Fx(FxKind.Tracer, world, Sim.Position(damaged)));
            }
            else if (fireCooldown[i] <= 0f)
            {
                fireCooldown[i] = 0.16f;
                Sim.FireBolt(world + forward * 0.1f, forward, Balance.BoltDamage * (Amplified > 0f ? 3f : 1f));
            }
        }

        bool TryClaim(int i, Vector3 world)
        {
            if (Sim.Phase == Phase.Draft)
            {
                int card = view.CardAt(world);
                if (card >= 0) { view.CardPicked(card); Sim.ChooseMod(card); return true; }
            }
            if (i == 1 && PaletteOpen)
            {
                int orb = Nearest(paletteOrbs, world, 0.032f);
                if (orb >= 0) { SelectedCore = (Core)orb; return true; }
                int slot = Nearest(PaletteSlots, world, 0.07f);
                if (slot >= 0)
                {
                    handPod[i] = Sim.TakePod((TurretKind)slot, world, SelectedCore);
                    return true;
                }
            }
            foreach (var enemy in Sim.Enemies)
                if (enemy.Clamped != null && Vector3.Distance(world, enemy.Position) < 0.6f)
                {
                    Sim.RipLeech(enemy);
                    return true;
                }
            for (int r = 0; r < levers.Length; r++)
                if (Vector3.Distance(world, LeverGrip(r)) < 0.3f)
                {
                    if (Sim.Phase == Phase.Briefing || Sim.Phase == Phase.Intermission) Sim.ReadyUp();
                    else Sim.PullLever(r);
                    view.PullLever(r);
                    return true;
                }
            if (Sim.Phase == Phase.Briefing || Sim.Phase == Phase.Intermission)
                foreach (var t in Sim.Turrets)
                    if (Vector3.Distance(world, Sim.Position(t)) < 0.45f)
                    {
                        handPod[i] = Sim.Recall(t, world);
                        return true;
                    }
            return false;
        }

        static int Nearest(Transform[] items, Vector3 world, float reach)
        {
            int best = -1;
            for (int i = 0; i < items.Length; i++)
            {
                float d = Vector3.Distance(world, items[i].position);
                if (d < reach) { reach = d; best = i; }
            }
            return best;
        }

        bool OverPalette(Vector3 world)
        {
            if (!PaletteOpen) return false;
            foreach (var slot in PaletteSlots)
                if (Vector3.Distance(world, slot.position) < 0.12f) return true;
            return false;
        }

        /// <summary>Where the hand holds a lever: near the top of its tilted handle.</summary>
        public Vector3 LeverGrip(int ring)
        {
            var handle = levers[ring].Find("Handle");
            var bounds = handle.GetComponent<MeshFilter>().sharedMesh.bounds;
            return handle.TransformPoint(new Vector3(bounds.center.x, bounds.max.y - 0.12f, bounds.center.z));
        }

        Turret DamagedTurretAlong(Vector3 from, Vector3 direction)
        {
            foreach (var t in Sim.Turrets)
            {
                Vector3 to = Sim.Position(t) - from;
                if (t.Health < Sim.MaxHealth(t) && to.magnitude < 4f && Vector3.Angle(to, direction) < 14f)
                    return t;
            }
            return null;
        }

        void Cells(float dt)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = cells[i];
                if (cellRespawn[i] > 0f)
                {
                    cellRespawn[i] -= dt;
                    if (cellRespawn[i] > 0f) continue;
                    // The reactor ejects a fresh cell.
                    Vector3 port = Quaternion.Euler(0f, i * 90f + Sim.Time * 20f, 0f) * new Vector3(0f, 0.6f, 1f).normalized;
                    cell.transform.position = port * (Balance.CoreRadius + 0.5f);
                    cell.velocity = port * 1.2f;
                    cell.gameObject.SetActive(true);
                }
                if (!cell.gameObject.activeSelf) continue;
                if (cell.held) { cellHeld[i] = true; cellLive[i] = false; continue; }
                if (cellHeld[i])
                {
                    cellHeld[i] = false;
                    cellLive[i] = true;
                    cell.velocity = Assist(cell.transform.position, cell.velocity);
                }
                if (cellLive[i] && Sim.CellImpact(cell.transform.position, cell.velocity))
                {
                    cellLive[i] = false;
                    cellRespawn[i] = 12f;
                    cell.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>Mild release aim-assist: bend a near miss toward a turret.</summary>
        Vector3 Assist(Vector3 from, Vector3 velocity)
        {
            float best = 10f;
            Vector3 result = velocity;
            foreach (var t in Sim.Turrets)
            {
                Vector3 to = Sim.Position(t) - from;
                float angle = Vector3.Angle(to, velocity);
                if (angle >= best) continue;
                best = angle;
                result = to.normalized * velocity.magnitude;
            }
            return result;
        }

        void Movement()
        {
            var surface = player.GrabbedSurface;
            bool launched = lastSurface != null && surface == null && lastSurface.shape == Surface.Shape.Ring;
            bool boosted = player.BoostReadyIn > lastBoost;
            if ((launched || boosted) && Sim.Has(Boost.LaunchPower)) Amplified = 2f;
            lastSurface = surface;
            lastBoost = player.BoostReadyIn;

            // Boost-bash: ramming light drones at speed shatters them.
            if (player.Velocity.magnitude < 8f) return;
            foreach (var e in Sim.Enemies)
                if ((e.Kind == EnemyKind.Swarmer || e.Stun > 0f) && !e.Dead &&
                    Vector3.Distance(player.head.position, e.Position) < 1.1f)
                    Sim.DamageEnemy(e, 999f, player.head.position, piercing: true);
        }

        void End(float dt)
        {
            if (Sim.Phase != Phase.Won && Sim.Phase != Phase.Lost) return;
            if (endTime < 0f) return; // shown once
            endTime += dt;
            if (endTime < 2f) return;
            endTime = -1f;
            Menu.Show(Screen.Results);
        }
    }
}
