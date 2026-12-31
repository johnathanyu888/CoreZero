using UnityEngine;

namespace CoreZero
{
    public enum Tool { None, Sidearm, Scattergun, Saber }

    /// <summary>Connects the simulation to the player's hands: buy, mount, wire, repair, start, and fight.</summary>
    public class Defense : MonoBehaviour
    {
        public Match match;
        public PlayerRig player;
        public DefenseView view;
        public Transform shopBench, inventoryBench, startButton, detonator;
        public EnergyCell[] cells;
        public int seed; // 0 = a new run each time

        public Sim Sim { get; private set; }
        public Menu Menu { get; private set; }
        public Shop Shop { get; private set; }
        public float Amplified { get; private set; }

        /// <summary>What one hand is doing.</summary>
        public class Grip
        {
            public Tool Tool;
            public Pod Pod;
            public Part Part;          // an inventory part being carried
            public Turret Plug;        // weapon whose wire is being carried
            public Slot PlugSlot;
            public Turret Knob;        // weapon whose selector is being twisted
            public ShopItem Dial;      // shop knob being twisted
            public float Twist;
            public Turret Repair;
            public bool Claimed;
            public Vector3 At;         // world
            public Quaternion Facing = Quaternion.identity;

            public bool Holding => Tool != Tool.None || Pod != null || Part != null || Plug != null;
        }

        public readonly Grip[] Hands = { new Grip(), new Grip() };
        readonly Vector3[] previous = new Vector3[2];
        readonly VelocityBuffer[] motion = { new VelocityBuffer(), new VelocityBuffer() };
        readonly bool[] wasGrip = new bool[2];
        readonly float[] fireCooldown = new float[2], cellRespawn = new float[8];
        readonly bool[] cellHeld = new bool[8], cellLive = new bool[8];
        Surface lastSurface;
        Surface[] fixedSurfaces;
        int shieldsKnown = -1;
        float endTime;
        bool startDown, detonateDown;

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
                wasGrip[i] = false;
                Hands[i].Claimed = false;
            }
            return true;
        }

        public void Initialise()
        {
            if (Sim != null) return;
            // A fixed seed means a test or a capture: it neither reads nor writes the saved unlocks.
            Sim = seed != 0 ? new Sim(seed) : new Sim(System.Environment.TickCount, PlayerPrefs.GetInt("bestRound", 1));
            fixedSurfaces = match.surfaces;
            Shop = new Shop(this);
            view.Initialise(this);
            Menu = new Menu(this, view.glow);
        }

        public void Step(float dt, ref HandInput left, ref HandInput right)
        {
            Initialise();
            Amplified = Mathf.Max(0f, Amplified - dt);
            Sim.SetSaber((Hands[0].Tool == Tool.Saber && left.trigger) || (Hands[1].Tool == Tool.Saber && right.trigger));
            Hand(0, dt, ref left);
            Hand(1, dt, ref right);
            Buttons();
            Cells(dt);
            Movement();
            Sim.Step(dt, player.head.position);
            if (seed == 0 && Sim.Wave > PlayerPrefs.GetInt("bestRound", 1)) { PlayerPrefs.SetInt("bestRound", Sim.Wave); PlayerPrefs.Save(); }
            ShieldSurfaces();
            End(dt);
        }

        /// <summary>Drawn after the player has moved, so held things do not trail the hands.</summary>
        public void Render(float dt)
        {
            for (int i = 0; i < 2; i++)
            {
                Hands[i].At = player.transform.TransformPoint(previous[i]);
                if (Hands[i].Pod != null) Hands[i].Pod.Position = PodPoint(Hands[i]);
            }
            view.Render(dt);
        }

        /// <summary>A shield is held out ahead of the hand, so it never appears round your head.</summary>
        static Vector3 PodPoint(Grip hand) =>
            hand.Pod.Kind == PodKind.Shield ? hand.At + hand.Facing * Vector3.forward * 2.4f : hand.At;

        /// <summary>Where a holstered tool hangs on the body.</summary>
        public Vector3 Holster(Tool tool)
        {
            Vector3 forward = Vector3.ProjectOnPlane(player.head.forward, Vector3.up);
            var yaw = Quaternion.LookRotation(forward.sqrMagnitude > 0.01f ? forward : Vector3.forward);
            Vector3 local = tool == Tool.Sidearm ? new Vector3(0.26f, -0.72f, -0.04f) :
                tool == Tool.Saber ? new Vector3(-0.26f, -0.72f, -0.04f) : new Vector3(0.26f, -0.16f, -0.18f);
            return player.head.position + yaw * local;
        }

        public bool Stowed(Tool tool) => Hands[0].Tool != tool && Hands[1].Tool != tool &&
            (tool != Tool.Scattergun || Sim.Owned[(int)Gun.Scattergun]);

        void Hand(int i, float dt, ref HandInput input)
        {
            var rig = player.transform;
            var hand = Hands[i];
            hand.At = rig.TransformPoint(input.position);
            hand.Facing = rig.rotation * input.rotation;
            motion[i].Add(rig.rotation * ((input.position - previous[i]) / dt));
            previous[i] = input.position;
            bool pressed = input.grip && !wasGrip[i], released = !input.grip && wasGrip[i];
            wasGrip[i] = input.grip;

            if (hand.Pod != null) hand.Pod.Position = PodPoint(hand);
            if (pressed && !player.HandBusy(i)) hand.Claimed = Claim(hand);
            if (released && hand.Claimed) LetGo(hand, player.Velocity + motion[i].Average);
            if (hand.Knob != null || hand.Dial != null) Twist(hand, input.rotation);
            if (hand.Repair != null)
            {
                if (Sim.Turrets.Contains(hand.Repair) && Vector3.Distance(hand.At, hand.Repair.Position) < 1f)
                {
                    Sim.RepairTurret(hand.Repair, 30f * (1f + 0.5f * Sim.Count(Boost.Repair)) * dt);
                    if (Random.value < dt * 12f) Sim.Events.Add(new Fx(FxKind.Pickup, hand.At));
                }
                else hand.Repair = null;
            }

            fireCooldown[i] -= dt;
            Vector3 forward = hand.Facing * Vector3.forward;
            if (hand.Tool == Tool.Saber) Sim.Slice(hand.At + forward * 0.12f, hand.At + forward * 1.1f, dt);
            else if (hand.Tool != Tool.None && input.trigger && fireCooldown[i] <= 0f)
            {
                var gun = hand.Tool == Tool.Sidearm ? Gun.Sidearm : Gun.Scattergun;
                fireCooldown[i] = Sim.FireDelay(gun);
                Sim.Fire(gun, hand.At + forward * (gun == Gun.Sidearm ? 0.25f : 0.5f), forward, Amplified > 0f ? 2f : 1f);
            }

            if (hand.Claimed)
            {
                if (!input.grip) hand.Claimed = false;
                input.grip = false; // the body must not also grab a surface with this hand
            }
        }

        /// <summary>A new grip: the first thing within reach wins.</summary>
        bool Claim(Grip hand)
        {
            Vector3 at = hand.At;
            foreach (Tool tool in new[] { Tool.Sidearm, Tool.Saber, Tool.Scattergun })
                if (Stowed(tool) && Vector3.Distance(at, Holster(tool)) < 0.17f) { hand.Tool = tool; return true; }

            foreach (var enemy in Sim.Enemies)
                if (enemy.Clamped != null && Vector3.Distance(at, enemy.Position) < 0.6f) { Sim.RipLeech(enemy); return true; }

            var item = Shop.Near(at);
            if (item != null) return Take(hand, item);

            foreach (var t in Sim.Turrets)
            {
                if (Vector3.Distance(at, t.Position) > 1.3f) continue;
                if (Vector3.Distance(at, Mounting.Knob(t)) < 0.09f) { hand.Knob = t; hand.Twist = float.NaN; return true; }
                for (int s = 0; s < t.Parts.Length; s++)
                {
                    var slot = (Slot)s;
                    var part = t.Parts[s];
                    if (part == null) continue;
                    if (Sim.IsWired(slot))
                    {
                        Vector3 plug = part.Wired ? Mounting.Socket(t, slot) : Mounting.Part(t, slot) + t.Up * 0.12f;
                        if (Vector3.Distance(at, plug) < 0.09f)
                        {
                            if (part.Wired && !Sim.Unplug(t, slot)) return true; // locked during a round
                            hand.Plug = t;
                            hand.PlugSlot = slot;
                            return true;
                        }
                    }
                    if (Vector3.Distance(at, Mounting.Part(t, slot)) < 0.09f)
                    {
                        hand.Part = Sim.Pull(t, slot); // null while still wired: the hand just stops there
                        return true;
                    }
                }
                if (Vector3.Distance(at, t.Position) < 0.6f && t.Health < Sim.MaxHealth(t)) { hand.Repair = t; return true; }
            }
            return false;
        }

        bool Take(Grip hand, ShopItem item)
        {
            switch (item.Kind)
            {
                case ItemKind.Weapon:
                    Shop.Frame = (TurretKind)item.Index;
                    hand.Pod = Sim.Buy(PodKind.Weapon, hand.At, Shop.Frame, Shop.Core);
                    break;
                case ItemKind.Core: Shop.Core = (Core)item.Index; break;
                case ItemKind.Shield: hand.Pod = Sim.Buy(PodKind.Shield, hand.At); break;
                case ItemKind.Charge: hand.Pod = Sim.Buy(PodKind.Charge, hand.At); break;
                case ItemKind.Part: hand.Part = Sim.BuyPart(item.Index, Shop.Tier); break;
                case ItemKind.Upgrade: Sim.BuyUpgrade(item.Index); break;
                case ItemKind.Scattergun:
                    if (Sim.Owned[(int)Gun.Scattergun] || Sim.BuyGun(Gun.Scattergun)) Sim.Events.Add(new Fx(FxKind.Deploy, hand.At));
                    break;
                case ItemKind.Ammo:
                    if (Sim.UpgradeGuns()) Sim.Events.Add(new Fx(FxKind.Deploy, hand.At));
                    break;
                case ItemKind.Stored: hand.Part = item.Part; break;
                case ItemKind.FrameDial:
                case ItemKind.TierDial: hand.Dial = item; hand.Twist = float.NaN; break;
            }
            return true;
        }

        /// <summary>Selectors click round one step for every 30 degrees of wrist roll.</summary>
        void Twist(Grip hand, Quaternion controller)
        {
            float roll = controller.eulerAngles.z;
            if (float.IsNaN(hand.Twist)) { hand.Twist = roll; return; }
            float turned = Mathf.DeltaAngle(hand.Twist, roll);
            if (Mathf.Abs(turned) < 30f) return;
            hand.Twist = roll;
            int step = turned < 0f ? 1 : -1; // clockwise goes forward
            if (hand.Knob != null) hand.Knob.Priority = (Priority)(((int)hand.Knob.Priority + step + 4) % 4);
            else if (hand.Dial.Kind == ItemKind.FrameDial) Shop.Frame = (TurretKind)(((int)Shop.Frame + step + Content.Frames) % Content.Frames);
            else Shop.Tier = Mathf.Clamp(Shop.Tier + step, 1, Sim.TierOnSale);
            Sim.Events.Add(new Fx(FxKind.Click, hand.At));
        }

        void LetGo(Grip hand, Vector3 velocity)
        {
            if (hand.Pod != null)
            {
                if (Vector3.Distance(hand.At, shopBench.position) < 0.7f) Sim.Scrap(hand.Pod); // back on the bench
                else Sim.Release(hand.Pod, velocity, hand.Facing * Vector3.forward);
            }
            if (hand.Part != null)
                foreach (var t in Sim.Turrets)
                    if (Vector3.Distance(hand.At, t.Position) < 0.9f && Sim.Fit(t, hand.Part)) break;
            if (hand.Plug != null && Vector3.Distance(hand.At, Mounting.Socket(hand.Plug, hand.PlugSlot)) < 0.14f)
                Sim.Plug(hand.Plug, hand.PlugSlot);
            hand.Tool = Tool.None;
            hand.Pod = null;
            hand.Part = null;
            hand.Plug = null;
            hand.Knob = null;
            hand.Dial = null;
            hand.Repair = null;
        }

        /// <summary>Palm presses: no grip needed, one press per visit.</summary>
        void Buttons()
        {
            if (Pressed(startButton, 0.09f, ref startDown)) { Sim.StartRound(); Sim.Events.Add(new Fx(FxKind.Click, startButton.position)); }
            if (!Pressed(detonator, 0.07f, ref detonateDown)) return;
            Sim.Events.Add(new Fx(FxKind.Click, detonator.position));
            Sim.DetonateAll();
        }

        bool Pressed(Transform button, float height, ref bool down)
        {
            Vector3 cap = button.position + Vector3.up * height;
            float near = Mathf.Min(Vector3.Distance(Hands[0].At, cap), Vector3.Distance(Hands[1].At, cap));
            bool pressed = !down && near < 0.11f;
            down = near < (down ? 0.17f : 0.11f);
            return pressed;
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
                Vector3 to = t.Position - from;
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
            bool launched = lastSurface != null && surface == null && player.Velocity.magnitude > 4f;
            if (launched && Sim.Has(Boost.LaunchPower)) Amplified = 2f;
            lastSurface = surface;

            // Boost-bash: ramming light drones at speed shatters them.
            if (player.Velocity.magnitude < 8f) return;
            foreach (var e in Sim.Enemies)
                if ((e.Kind == EnemyKind.Swarmer || e.Stun > 0f) && !e.Dead &&
                    Vector3.Distance(player.head.position, e.Position) < 1.1f)
                    Sim.DamageEnemy(e, 999f, player.head.position, piercing: true);
        }

        /// <summary>Nanoshields are solid to the player and to thrown cells.</summary>
        void ShieldSurfaces()
        {
            int stamp = Sim.PathVersion;
            if (stamp == shieldsKnown) return;
            shieldsKnown = stamp;
            var all = new System.Collections.Generic.List<Surface>(fixedSurfaces);
            all.AddRange(view.Shields());
            match.surfaces = all.ToArray();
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
