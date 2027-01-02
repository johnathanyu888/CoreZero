using UnityEngine;

namespace CoreZero
{
    /// <summary>None, then the guns in Gun order, then the blade.</summary>
    public enum Tool { None, Sidearm, Rifle, Rail, Scattergun, Saber }

    /// <summary>Connects the simulation to the player's hands: buy, mount, wire, repair, start, and fight.</summary>
    public class Defense : MonoBehaviour
    {
        public Match match;
        public PlayerRig player;
        public DefenseView view;
        public Transform shopBench, inventoryBench, startButton, detonator, overclock, purge;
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
            public Sim.Catch Catch;    // what its tether holds
            public bool Reaching;      // the empty hand's trigger is down and has caught nothing yet
            public float Reached;
            public bool Pump;          // on the scattergun's pump, in the other hand
            public bool Claimed;
            public bool ByTrigger;     // bought from a screen with the trigger: held until it is let go
            public Vector3 At;         // world
            public Quaternion Facing = Quaternion.identity;

            public bool Holding => Tool != Tool.None || Pod != null || Part != null || Plug != null || Catch != null || Pump;
        }

        public readonly Grip[] Hands = { new Grip(), new Grip() };
        readonly Vector3[] previous = new Vector3[2];
        readonly VelocityBuffer[] motion = { new VelocityBuffer(), new VelocityBuffer() };
        readonly bool[] wasGrip = new bool[2], wasTrigger = new bool[2];
        /// <summary>One for each gun, in Gun order.</summary>
        public readonly GunState[] Guns = { new GunState(), new GunState(), new GunState(), new GunState() };
        /// <summary>How far back the scattergun's pump is, in metres.</summary>
        public float Slide { get; private set; }
        const float Stroke = 0.07f;
        bool racked;
        readonly Vector3?[] tips = new Vector3?[2]; // the blade's tip last tick, in the rig
        readonly float[] repulseWait = new float[2];
        readonly float[] cellRespawn = new float[8];
        readonly bool[] cellHeld = new bool[8], cellLive = new bool[8];
        Surface lastSurface;
        Surface[] fixedSurfaces;
        int shieldsKnown = -1;
        float endTime;
        bool startDown, detonateDown, overclockDown, purgeDown;
        public bool StartDown => startDown;
        public bool DetonateDown => detonateDown;
        public bool OverclockDown => overclockDown;
        public bool PurgeDown => purgeDown;
        int felt; // events already passed on to the hands
        int scored;
        /// <summary>This run beat the best one of its mode and difficulty.</summary>
        public bool Record { get; private set; }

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
            Sim = seed != 0 ? new Sim(seed) : new Sim(System.Environment.TickCount, PlayerPrefs.GetInt("bestRound", 1), RunConfig.Saved());
            scored = Sim.Wave;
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
            foreach (Tool tool in new[] { Tool.Sidearm, Tool.Rifle, Tool.Rail, Tool.Scattergun })
            {
                var held = Hands[0].Tool == tool ? Hands[0] : Hands[1].Tool == tool ? Hands[1] : null;
                Guns[(int)tool - 1].Cool(dt * Sim.GunPace, held != null && (held.Facing * Vector3.forward).y > 0.72f);
            }
            Hand(0, dt, ref left);
            Hand(1, dt, ref right);
            Buttons();
            Cells(dt);
            Movement();
            Sim.Step(dt, player.head.position);
            if (seed == 0 && Sim.Wave > PlayerPrefs.GetInt("bestRound", 1)) { PlayerPrefs.SetInt("bestRound", Sim.Wave); PlayerPrefs.Save(); }
            if (seed == 0 && Sim.Wave != scored) { scored = Sim.Wave; Record |= Sim.Run.Record(Sim.Wave, Sim.Score); } // kept even if you quit
            Feel();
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
            felt = 0; // it has cleared the list
        }

        /// <summary>A shield is held out ahead of the hand, so it never appears round your head.</summary>
        static Vector3 PodPoint(Grip hand) =>
            hand.Pod.Kind == PodKind.Shield ? hand.At + hand.Facing * Vector3.forward * 2.4f : hand.At;

        static bool IsGun(Tool tool) => tool != Tool.None && tool != Tool.Saber;

        /// <summary>Where a holstered tool hangs on the body.</summary>
        public Vector3 Holster(Tool tool)
        {
            Vector3 forward = Vector3.ProjectOnPlane(player.head.forward, Vector3.up);
            var yaw = Quaternion.LookRotation(forward.sqrMagnitude > 0.01f ? forward : Vector3.forward);
            Vector3 local = tool == Tool.Sidearm ? new Vector3(0.24f, -0.55f, 0.06f) :
                tool == Tool.Saber ? new Vector3(-0.24f, -0.55f, 0.06f) : new Vector3(0.26f, -0.16f, -0.18f);
            return player.head.position + yaw * local;
        }

        public bool Stowed(Tool tool) => Hands[0].Tool != tool && Hands[1].Tool != tool &&
            (tool == Tool.Sidearm || tool == Tool.Saber || Sim.Equipped == (Gun)(tool - 1));

        void Hand(int i, float dt, ref HandInput input)
        {
            var rig = player.transform;
            var hand = Hands[i];
            hand.At = rig.TransformPoint(input.position);
            hand.Facing = rig.rotation * input.rotation;
            motion[i].Add(rig.rotation * ((input.position - previous[i]) / dt));
            previous[i] = input.position;
            bool was = wasTrigger[i];
            bool onCard = view.Draft.Point(i, hand.At, hand.Facing * Vector3.forward, input.trigger, hand.Holding || hand.Claimed);
            bool onButton = Shop.Point(i, hand.At, hand.Facing * Vector3.forward, hand.Holding || hand.Claimed || onCard);
            if (!input.trigger) hand.ByTrigger = false;
            else if (onButton && !wasTrigger[i]) hand.ByTrigger = true;
            wasTrigger[i] = input.trigger;
            input.grip |= hand.ByTrigger;
            bool pressed = input.grip && !wasGrip[i], released = !input.grip && wasGrip[i];
            wasGrip[i] = input.grip;

            if (hand.Pod != null) hand.Pod.Position = PodPoint(hand);
            if (pressed && !player.HandBusy(i)) hand.Claimed = Claim(i, hand);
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

            if (hand.Pump) Rack(hand, Hands[1 - i], 1 - i);
            if (hand.Tool == Tool.Saber) Blade(i, hand, dt);
            else if (IsGun(hand.Tool)) Shoot(i, hand, input.trigger, was, dt);
            else Palm(i, hand, input.trigger, was, !onButton && !onCard && !hand.Claimed && !hand.Holding && !player.HandBusy(i), dt);

            if (hand.Claimed)
            {
                if (!input.grip) hand.Claimed = false;
                input.grip = false; // the body must not also grab a surface with this hand
            }
        }

        void Shoot(int i, Grip hand, bool trigger, bool was, float dt)
        {
            var gun = (Gun)(hand.Tool - 1);
            var def = WeaponRegistry.Of(gun);
            var state = Guns[(int)gun];
            if (state.Spent && !Hands[1 - i].Pump && motion[i].Average.magnitude > 2.6f) Racked(state, i); // flicked, one-handed
            bool full = state.Charge >= 1f;
            if (Sim.Jammed > 0f) { state.Charge = 0f; return; } // the boss's beam went over you: dead, and the charge is lost
            float power = state.Pull(def, trigger, was, dt * Sim.GunPace);
            if (!full && state.Charge >= 1f) Buzz(i, 0.3f, 0.08f); // charged
            if (power > 0f)
            {
                Sim.Fire(gun, hand.At + hand.Facing * view.Muzzle(hand.Tool), hand.Facing * Vector3.forward, power * (Amplified > 0f ? 2f : 1f));
                Buzz(i, Mathf.Clamp01(def.Kick * (power > 1f ? 2f : 1f)), def.KickTime);
                if (Hands[1 - i].Pump) Buzz(1 - i, def.Kick * 0.5f, def.KickTime);
                if (state.Overheated) { Sim.Events.Add(new Fx(FxKind.Alarm, hand.At)); Buzz(i, 0.6f, 0.3f); }
            }
            else if (trigger && !was && (state.Spent || state.Overheated)) { Sim.Events.Add(new Fx(FxKind.Click, hand.At)); Buzz(i, 0.15f, 0.02f); }
        }

        /// <summary>The other hand works the pump: back a hand's width, then home again.</summary>
        void Rack(Grip hand, Grip holder, int holding)
        {
            if (holder.Tool != Tool.Scattergun) { hand.Pump = false; Slide = 0f; return; }
            Vector3 home = holder.At + holder.Facing * view.PumpPoint;
            Slide = Mathf.Clamp(Vector3.Dot(home - hand.At, holder.Facing * Vector3.forward), 0f, Stroke);
            if (Slide > Stroke * 0.8f && !racked) { racked = true; Buzz(1 - holding, 0.5f, 0.03f); Sim.Events.Add(new Fx(FxKind.Pump, hand.At)); }
            if (Slide > Stroke * 0.25f || !racked) return;
            Racked(Guns[(int)Gun.Scattergun], 1 - holding);
        }

        void Racked(GunState state, int i)
        {
            racked = false;
            state.Spent = false;
            Sim.Events.Add(new Fx(FxKind.Pump, Hands[i].At));
            Buzz(i, 0.7f, 0.05f);
        }

        void Blade(int i, Grip hand, float dt)
        {
            Vector3 forward = hand.Facing * Vector3.forward, tip = hand.At + forward * 1.1f;
            Vector3 local = player.transform.InverseTransformPoint(tip); // your own flight is not a swing
            Vector3 swing = tips[i].HasValue ? player.transform.TransformVector((local - tips[i].Value) / dt) : Vector3.zero;
            tips[i] = local;
            bool charged = Sim.SlashCharge >= 1f;
            if (Sim.Slice(hand.At + forward * 0.12f, tip, dt, swing, player.head.forward)) Buzz(i, charged && Sim.SlashCharge < 1f ? 1f : 0.8f, 0.09f);
            else if (Sim.SaberLit && Random.value < dt * 8f) Buzz(i, 0.06f, 0.03f); // it hums
        }

        /// <summary>
        /// The empty hand's trigger. Held, it pulls: a small drone or a shot is caught and carried until you let go, which throws it, and
        /// loose flux flies to the palm. Tapped, it shoves.
        /// </summary>
        void Palm(int i, Grip hand, bool trigger, bool was, bool free, float dt)
        {
            Vector3 palm = hand.Facing * Vector3.forward;
            tips[i] = null;
            repulseWait[i] = Mathf.Max(0f, repulseWait[i] - dt);
            if (hand.Catch != null)
            {
                if (trigger && !hand.Claimed)
                {
                    if (!Sim.Carry(hand.Catch, hand.At + palm * 1.2f, dt)) hand.Catch = null;
                    else if (Random.value < dt * 12f) Buzz(i, 0.1f, 0.03f);
                    return;
                }
                Vector3 push = motion[i].Average;
                Sim.Fling(hand.Catch, hand.Claimed ? Vector3.zero : push.magnitude > 1f ? player.Velocity + push * 6f : palm * 16f);
                Buzz(i, 0.6f, 0.06f);
                hand.Catch = null;
                return;
            }
            if (!free) { hand.Reaching = false; return; }
            if (trigger && !was) { hand.Reaching = true; hand.Reached = 0f; }
            if (!hand.Reaching) return;
            if (trigger)
            {
                hand.Reached += dt;
                hand.Catch = Sim.Seize(hand.At, palm);
                if (hand.Catch != null) { hand.Reaching = false; Buzz(i, 0.4f, 0.05f); }
                else if (hand.Reached > 0.2f && Sim.Reel(hand.At, palm, dt) && Random.value < dt * 12f) Buzz(i, 0.1f, 0.03f);
                return;
            }
            hand.Reaching = false;
            if (hand.Reached > 0.25f || repulseWait[i] > 0f) return;
            repulseWait[i] = 1.5f;
            Sim.Repulse(hand.At, palm);
            Buzz(i, 0.8f, 0.08f);
        }

        /// <summary>A pulse in one controller. The last one is kept for the tests, which have none.</summary>
        public void Buzz(int i, float strength, float seconds)
        {
            LastBuzz = (i, strength);
            if (!Application.isPlaying) return;
            var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(i == 0 ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand);
            if (device.isValid) device.SendHapticImpulse(0, strength, seconds);
        }

        public (int hand, float strength) LastBuzz { get; private set; }

        /// <summary>What goes on in the bay, in the hands.</summary>
        void Feel()
        {
            for (; felt < Sim.Events.Count; felt++)
            {
                var fx = Sim.Events[felt];
                float near = Mathf.Clamp01(1f - Vector3.Distance(fx.From, player.head.position) / 30f);
                switch (fx.Kind)
                {
                    case FxKind.Hit: for (int i = 0; i < 2; i++) if (IsGun(Hands[i].Tool)) Buzz(i, 0.12f, 0.015f); break;
                    case FxKind.Lock: Both(0.1f * near, 0.02f); break;
                    case FxKind.Shatter: case FxKind.Overload: case FxKind.Crush: case FxKind.Shatterfield: Both(0.45f * near, 0.06f); break;
                    case FxKind.Nova: Both(0.9f * near, 0.2f); break;
                    case FxKind.Hurt: Both(0.35f, 0.08f); break;
                    case FxKind.Siren: Both(0.6f, 0.5f); break;
                    case FxKind.Critical: case FxKind.Fall: Both(1f, 0.4f); break;
                    case FxKind.Alert: Both(0.4f, 0.3f); break;
                    case FxKind.Jam: Both(1f, 0.25f); break;
                }
            }
        }

        public void Both(float strength, float seconds) { if (strength > 0.01f) { Buzz(0, strength, seconds); Buzz(1, strength, seconds); } }

        /// <summary>A new grip: the first thing within reach wins.</summary>
        bool Claim(int i, Grip hand)
        {
            Vector3 at = hand.At;
            var other = Hands[1 - i];
            if (other.Tool == Tool.Scattergun && Vector3.Distance(at, other.At + other.Facing * view.PumpPoint) < 0.13f) { hand.Pump = true; return true; }
            foreach (Tool tool in new[] { Tool.Sidearm, Tool.Saber, Tool.Rifle, Tool.Rail, Tool.Scattergun })
                if (Stowed(tool) && Vector3.Distance(at, Holster(tool)) < 0.17f) { hand.Tool = tool; return true; }

            foreach (var enemy in Sim.Enemies)
                if (enemy.Clamped != null && Vector3.Distance(at, enemy.Position) < 0.6f) { Sim.RipLeech(enemy); return true; }

            var item = Shop.Near(at);
            if (item != null) return Take(hand, item, true);
            item = Shop.Press(i);
            if (item != null) return Take(hand, item, false);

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

        /// <summary>Buy or use a thing from the bench: taken off it by the hand, or through its screen.</summary>
        bool Take(Grip hand, ShopItem item, bool lifted)
        {
            switch (item.Kind)
            {
                case ItemKind.Weapon:
                    Shop.Frame = (TurretKind)item.Index;
                    hand.Pod = Sim.Buy(PodKind.Weapon, hand.At, Shop.Frame, Shop.Core);
                    break;
                case ItemKind.Core: // a lifted core is to be carried to a weapon; the screen's button fits it to what you buy next
                    if (lifted) hand.Pod = Sim.Buy(PodKind.Core, hand.At, core: (Core)item.Index);
                    else Shop.Core = (Core)item.Index;
                    break;
                case ItemKind.Emp: hand.Pod = Sim.Buy(PodKind.Emp, hand.At); break;
                case ItemKind.Shield: hand.Pod = Sim.Buy(PodKind.Shield, hand.At); break;
                case ItemKind.Charge: hand.Pod = Sim.Buy(PodKind.Charge, hand.At); break;
                case ItemKind.Part: hand.Part = Sim.BuyPart(item.Index, Shop.Tier); break;
                case ItemKind.Upgrade: Sim.BuyUpgrade(item.Index); break;
                case ItemKind.Gun:
                    if (Sim.BuyGun((Gun)item.Index)) Sim.Events.Add(new Fx(FxKind.Deploy, hand.At));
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

        /// <summary>A core, part or plug seats: felt as well as heard.</summary>
        void Snap(Grip hand) => Buzz(System.Array.IndexOf(Hands, hand), 0.8f, 0.05f);

        void LetGo(Grip hand, Vector3 velocity)
        {
            if (hand.Pod != null)
            {
                if (Vector3.Distance(hand.At, shopBench.position) < 0.7f) Sim.Scrap(hand.Pod); // back on the bench
                else if (hand.Pod.Kind == PodKind.Core && Sim.Seat(hand.Pod)) Snap(hand);
                else Sim.Release(hand.Pod, velocity, hand.Facing * Vector3.forward);
            }
            if (hand.Part != null)
                foreach (var t in Sim.Turrets)
                    if (Vector3.Distance(hand.At, t.Position) < 0.9f && Sim.Fit(t, hand.Part)) { Snap(hand); break; }
            if (hand.Plug != null && Vector3.Distance(hand.At, Mounting.Socket(hand.Plug, hand.PlugSlot)) < 0.14f)
            {
                Sim.Plug(hand.Plug, hand.PlugSlot);
                Snap(hand);
            }
            if (hand.Tool == Tool.Saber) tips[0] = tips[1] = null;
            hand.Tool = Tool.None;
            if (hand.Pump) Slide = 0f;
            hand.Pump = false;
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
            if (Pressed(startButton, ref startDown)) { Sim.StartRound(); Sim.Events.Add(new Fx(FxKind.Click, startButton.position)); }
            if (Pressed(overclock, ref overclockDown))
            {
                bool ran = Sim.Overclock();
                Sim.Events.Add(new Fx(FxKind.Click, overclock.position));
                if (ran) for (int i = 0; i < 2; i++) Buzz(i, 0.7f, 0.25f);
            }
            if (Pressed(purge, ref purgeDown))
            {
                Sim.Events.Add(new Fx(FxKind.Click, purge.position));
                if (Sim.Purge()) Both(0.9f, 0.35f);
            }
            if (!Pressed(detonator, ref detonateDown)) return;
            Sim.Events.Add(new Fx(FxKind.Click, detonator.position));
            Sim.DetonateAll();
        }

        bool Pressed(Transform console, ref bool down)
        {
            Vector3 pad = console.position; // the consoles are modelled round the middle of their touchpad
            float near = Mathf.Min(Vector3.Distance(Hands[0].At, pad), Vector3.Distance(Hands[1].At, pad));
            bool pressed = !down && near < 0.1f;
            down = near < (down ? 0.16f : 0.1f);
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
                    // A fresh cell in its dock.
                    cell.transform.SetPositionAndRotation(Layout.CellDock(i), Quaternion.identity);
                    cell.velocity = Vector3.zero;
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
            if (seed == 0) Record |= Sim.Run.Record(Sim.Wave, Sim.Score);
            Menu.Show(Screen.Results);
        }
    }
}
