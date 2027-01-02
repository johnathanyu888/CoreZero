using UnityEngine;

namespace CoreZero
{
    /// <summary>One weapon frame: its figures, its model and everything the shop says about it.</summary>
    public sealed class TurretDef
    {
        public string Name, Label;       // on the screen, and short enough for a tag
        public string Class, Role;
        public string Model;             // in Art/Hero
        public int Cost;
        public float Health, Range, Damage, Interval; // continuous frames read damage as per second
        /// <summary>Its parts: damage, range, rate, armour, economy, signature. "name|effect", or a plain name for the usual effect.</summary>
        public string[] Parts;
    }

    /// <summary>Every weapon frame, in TurretKind order. To add one: a TurretKind, a row here, and what it does in Sim.StepTurrets.</summary>
    public static class TurretRegistry
    {
        public static readonly TurretDef[] All =
        {
            new TurretDef
            {
                Name = "Pulse Repeater", Label = "REPEATER", Class = "ROTARY GUN", Role = "Fast and cheap. One target at a time.", Model = "Repeater",
                Cost = 40, Health = 100f, Range = 41f, Damage = 3.5f, Interval = 0.18f,
                Parts = new[] { "Tungsten Feed", "Long Barrels", "Belt Motor", "Repeater Plating", "Cheap Receivers", "Twin Tap|Every 4th shot hits a second target" },
            },
            new TurretDef
            {
                Name = "Tesla Arc Coil", Label = "TESLA", Class = "CHAIN LIGHTNING", Role = "Arcs jump 4 enemies, further by relay prism.", Model = "ArcPylon",
                Cost = 60, Health = 100f, Range = 35f, Damage = 10f, Interval = 0.9f,
                Parts = new[] { "High Voltage", "Tall Coils", "Fast Capacitors", "Insulators", "Coil Recycling", "Long Chain|Arcs jump to 2 more targets" },
            },
            new TurretDef
            {
                Name = "Rail Lance", Label = "RAIL LANCE", Class = "RAILGUN", Role = "Slow, long shots that pierce a whole file.", Model = "RailLance",
                Cost = 100, Health = 80f, Range = 52f, Damage = 45f, Interval = 3f,
                Parts = new[] { "Dense Slugs", "Extended Rails", "Quick Loader", "Rail Shroud", "Salvaged Rails", "Overpenetration|Loses less power per body pierced" },
            },
            new TurretDef
            {
                Name = "Aegis Projector", Label = "AEGIS", Class = "SHIELD PROJECTOR", Role = "A dome that burns what enters and stops shells.", Model = "Aegis",
                Cost = 50, Health = 180f, Range = 21f, Damage = 14f, Interval = 1f,
                Parts = new[] { "Hot Dome", "Wide Dome", "Nanoweave|Repairs itself 4/s", "Layered Field", "Field Surplus", "Burst Mirror|Reflected shells explode" },
            },
            new TurretDef
            {
                Name = "Tether Siphon", Label = "SIPHON", Class = "GRAVITY TETHER", Role = "Tethers slow everything in reach.", Model = "Siphon",
                Cost = 50, Health = 100f, Range = 27f, Damage = 10f, Interval = 1f,
                Parts = new[] { "Sharp Tethers", "Long Tethers", "Living Hull|Repairs itself 4/s", "Anchor Frame", "Spool Reuse", "Deep Drag|Slows 10% more" },
            },
            new TurretDef
            {
                Name = "Flak Mortar", Label = "FLAK MORTAR", Class = "PROXIMITY FLAK", Role = "Shells burst beside what they pass.", Model = "Mortar",
                Cost = 70, Health = 90f, Range = 49f, Damage = 45f, Interval = 2.4f,
                Parts = new[] { "Heavy Shells", "High Arc", "Auto Breech", "Blast Shield", "Cast Tubes", "Wide Blast|Blast radius +40%" },
            },
            new TurretDef
            {
                Name = "Cutting Laser", Label = "LASER", Class = "ENERGY BEAM", Role = "A beam that grows hotter on one target.", Model = "Laser",
                Cost = 70, Health = 90f, Range = 41f, Damage = 17f, Interval = 1f,
                Parts = new[] { "Focus Crystal", "Collimator", "Coolant Loop|Deals damage 20% faster", "Heat Jacket", "Lens Recycling", "Quick Ramp|Reaches full power sooner" },
            },
            new TurretDef
            {
                Name = "Missile Rack", Label = "MISSILE", Class = "GUIDED MISSILES", Role = "Homing missiles, longest reach.", Model = "Missile",
                Cost = 80, Health = 90f, Range = 56f, Damage = 19f, Interval = 2.4f,
                Parts = new[] { "Warheads", "Booster Stage", "Rack Feeder", "Armoured Rack", "Bulk Ordnance", "Extra Tube|Fires 1 more missile" },
            },
            new TurretDef
            {
                Name = "Shrapnel Gun", Label = "SHRAPNEL", Class = "CLOSE DEFENCE", Role = "Short, wide blasts of shrapnel.", Model = "Flak",
                Cost = 60, Health = 120f, Range = 31f, Damage = 14f, Interval = 0.7f,
                Parts = new[] { "Flechettes", "Choke", "Drum Feed", "Flak Apron", "Scrap Shot", "Wide Spread|Cone 30% wider" },
            },
            new TurretDef
            {
                Name = "Mine Layer", Label = "MINELAYER", Class = "MINE LAYER", Role = "Lays mines that chase what comes close.", Model = "MineLayer",
                Cost = 60, Health = 100f, Range = 27f, Damage = 52f, Interval = 2f,
                Parts = new[] { "Shaped Charges", "Launch Springs", "Fast Arming", "Sealed Bay", "Simple Fuses", "Minefield|Holds 2 more mines" },
            },
            new TurretDef
            {
                Name = "Pulse Emitter", Label = "PULSE", Class = "SHOCKWAVE EMITTER", Role = "Pulses hit everything around it.", Model = "Pulse",
                Cost = 60, Health = 140f, Range = 27f, Damage = 23f, Interval = 1.6f,
                Parts = new[] { "Resonator", "Broadcast Horn", "Short Cycle", "Shock Mounts", "Lean Emitter", "Repulsor|Pulses shove enemies back" },
            },
            new TurretDef
            {
                Name = "Drone Bay", Label = "DRONE BAY", Class = "DRONE HANGAR", Role = "Launches drones that hunt on their own.", Model = "DroneBay",
                Cost = 100, Health = 80f, Range = 44f, Damage = 5f, Interval = 0.4f,
                Parts = new[] { "Drone Lasers", "Signal Mast", "Quick Cells|Drones fire 20% faster", "Hangar Doors", "Printed Drones", "Third Wing|Launches 1 more drone" },
            },
            new TurretDef
            {
                Name = "Stasis Well", Label = "STASIS", Class = "GRAVITY WELL", Role = "Drags drones into one clump and slows them.", Model = "Stasis",
                Cost = 70, Health = 120f, Range = 25f, Damage = 4f, Interval = 1f,
                Parts = new[] { "Crushing Field", "Wide Horizon", "Living Core|Repairs itself 4/s", "Anchor Ring", "Spare Coils", "Deep Well|Pulls 50% harder" },
            },
            new TurretDef
            {
                Name = "Nanite Bay", Label = "NANITES", Class = "REPAIR DRONES", Role = "Drones mend weapons, then the reactor.", Model = "NaniteBay",
                Cost = 90, Health = 110f, Range = 49f, Damage = 12f, Interval = 1f,
                Parts = new[] { "Fine Welders|Mends 35% more per tier", "Long Leash", "Swift Nanites|Mends 20% faster per tier", "Armoured Hive", "Printed Nanites", "Third Hand|Launches 1 more drone" },
            },
        };

        public static TurretDef Of(TurretKind kind) => All[(int)kind];
    }

    /// <summary>How a gun answers the trigger.</summary>
    public enum Trigger { Semi, Auto, Charge, Pump }

    /// <summary>One gun for the hand: its figures, its feel and what the shop says about it.</summary>
    public sealed class WeaponDef
    {
        public string Name, Class, Role;
        public Trigger Action;
        public int Cost, Pellets = 1;
        public float Damage, Delay, Speed = 70f, Life = 1.4f, Spread;
        public float Heat;       // per shot, of a store of 1
        public float ChargeTime; // for a full charge
        public float Kick, KickTime; // in the controller
        public Strike Strike;
    }

    /// <summary>Every gun, in Gun order.</summary>
    public static class WeaponRegistry
    {
        public static readonly WeaponDef[] All =
        {
            new WeaponDef
            {
                Name = "Pulse Pistol", Class = "STARTER SIDEARM", Role = "One pull, one shot. Hold, then let go: a bolt that breaks shields.",
                Action = Trigger.Semi, Damage = 7f, Delay = 0.22f, ChargeTime = 0.8f, Kick = 0.35f, KickTime = 0.05f,
            },
            new WeaponDef
            {
                Name = "Kinetic Rifle", Class = "AUTOMATIC RIFLE", Role = "Hold to fire. When it overheats, raise the muzzle to vent it.",
                Action = Trigger.Auto, Cost = 120, Damage = 4.5f, Delay = 0.11f, Speed = 105f, Spread = 0.012f, Heat = 0.045f, Kick = 0.3f, KickTime = 0.04f, Strike = Strike.Kinetic,
            },
            new WeaponDef
            {
                Name = "Arc Rail-Carbine", Class = "PIERCING RAILGUN", Role = "Hold to charge, let go to fire through plates, shields and whole files.",
                Action = Trigger.Charge, Cost = 300, Damage = 60f, Delay = 0.5f, ChargeTime = 1f, Kick = 1f, KickTime = 0.16f, Strike = Strike.Kinetic,
            },
            new WeaponDef
            {
                Name = "Plasma Scattergun", Class = "PUMP ACTION", Role = "Seven plasma pellets. Rack the pump with your other hand, or flick the gun.",
                Action = Trigger.Pump, Cost = 220, Pellets = 7, Damage = 6f, Delay = 0.3f, Life = 0.45f, Spread = 0.08f, Kick = 0.8f, KickTime = 0.11f, Strike = Strike.Blast,
            },
        };

        public static WeaponDef Of(Gun gun) => All[(int)gun];
    }

    /// <summary>The state of one gun between shots. Knows nothing of hands: Defense tells it what the trigger does.</summary>
    public sealed class GunState
    {
        public float Cooldown, Heat, Charge;
        public bool Overheated, Spent; // Spent: waiting for the pump

        /// <summary>Every gun cools, in the hand or on the back. A raised muzzle dumps the heat.</summary>
        public void Cool(float dt, bool venting)
        {
            Cooldown = Max(0f, Cooldown - dt);
            if (Cooldown <= 0f || venting) Heat = Max(0f, Heat - dt * (venting ? 1.6f : 0.3f));
            if (Heat <= 0f) Overheated = false;
        }

        /// <summary>0 = no shot, 1 = a plain one; a charged pistol bolt is 4, a rail shot its charge.</summary>
        public float Pull(WeaponDef def, bool down, bool was, float dt)
        {
            bool pressed = down && !was, released = !down && was;
            float held = Charge;
            if (def.ChargeTime > 0f) Charge = down && Cooldown <= 0f ? System.Math.Min(1f, Charge + dt / def.ChargeTime) : down ? Charge : 0f;
            switch (def.Action)
            {
                case Trigger.Semi:
                    if (released && held >= 1f) return Fired(def, 4f);
                    return pressed && Cooldown <= 0f ? Fired(def, 1f) : 0f;
                case Trigger.Auto:
                    if (!down || Overheated || Cooldown > 0f) return 0f;
                    Heat += def.Heat;
                    if (Heat >= 1f) { Heat = 1f; Overheated = true; }
                    return Fired(def, 1f);
                case Trigger.Charge:
                    return released && held >= 0.35f ? Fired(def, held) : 0f;
                default:
                    if (!pressed || Spent || Cooldown > 0f) return 0f;
                    Spent = true;
                    return Fired(def, 1f);
            }
        }

        float Fired(WeaponDef def, float power) { Cooldown = def.Delay; Charge = 0f; return power; }
        static float Max(float a, float b) => a > b ? a : b;
    }

    /// <summary>One enemy body: how tough it is, how it fights and when it joins.</summary>
    public sealed class EnemyDef
    {
        public string Name, Model;            // in traits and previews, and in Art/Hero
        public float Health, Speed, Radius;
        public int Flux;
        public float Impact;                  // what reaching the reactor does
        public float Cost;                    // of a wave's budget
        public int Wave;                      // joins from this one on
        /// <summary>Ranged ones shell the reactor once within Range. For the rest Range is how far off they notice a weapon or shield, and Damage is per second in contact.</summary>
        public bool Ranged;
        public float Range, Damage, Interval;
        public bool Special; // a boss or part of one: never bought for a wave, and wears no trait
    }

    /// <summary>Every enemy body, in EnemyKind order.</summary>
    public static class EnemyRegistry
    {
        /// <summary>Drones and bosses are drawn this much larger than they were modelled, to read across the bay. Radius is the finished size.</summary>
        public const float Scale = 1.5f;

        public static readonly EnemyDef[] All =
        {
            new EnemyDef { Name = "SWARM", Model = "Swarmer", Health = 22f, Speed = 9.62f, Radius = 0.52f, Flux = 6, Impact = 18f, Cost = 1f, Wave = 1, Ranged = false, Range = 5.25f, Damage = 10f, Interval = 0f },
            new EnemyDef { Name = "SAPPER", Model = "Leech", Health = 45f, Speed = 6.65f, Radius = 0.6f, Flux = 10, Impact = 30f, Cost = 2f, Wave = 2, Ranged = false, Range = 14f, Damage = 7f, Interval = 0f },
            new EnemyDef { Name = "SHIELDBEARER", Model = "Breacher", Health = 220f, Speed = 3.15f, Radius = 1.65f, Flux = 30, Impact = 60f, Cost = 8f, Wave = 4, Ranged = true, Range = 31.5f, Damage = 30f, Interval = 2.5f },
            new EnemyDef { Name = "EMP", Model = "Disruptor", Health = 60f, Speed = 4.2f, Radius = 0.9f, Flux = 16, Impact = 25f, Cost = 3.5f, Wave = 6, Ranged = false, Range = 14f, Damage = 8f, Interval = 0f },
            new EnemyDef { Name = "HIJACK", Model = "Hijacker", Health = 420f, Speed = 4.55f, Radius = 1.65f, Flux = 60, Impact = 180f, Cost = 10f, Wave = 17, Ranged = false, Range = 10.5f, Damage = 30f, Interval = 0f },
            new EnemyDef { Name = "WASP", Model = "Dart", Health = 18f, Speed = 14f, Radius = 0.45f, Flux = 7, Impact = 14f, Cost = 1.5f, Wave = 3, Ranged = true, Range = 17.5f, Damage = 5f, Interval = 1.2f },
            new EnemyDef { Name = "SPLIT", Model = "Splitter", Health = 90f, Speed = 5.25f, Radius = 1.05f, Flux = 14, Impact = 40f, Cost = 4f, Wave = 5, Ranged = false, Range = 5.25f, Damage = 14f, Interval = 0f },
            new EnemyDef { Name = "CARRIER", Model = "Carrier", Health = 420f, Speed = 2.62f, Radius = 2.1f, Flux = 60, Impact = 80f, Cost = 12f, Wave = 15, Ranged = true, Range = 42f, Damage = 0f, Interval = 4f }, // launches swarmers
            new EnemyDef { Name = "MENDER", Model = "Mender", Health = 70f, Speed = 5.25f, Radius = 0.75f, Flux = 18, Impact = 20f, Cost = 4f, Wave = 9, Ranged = true, Range = 21f, Damage = 6f, Interval = 2f },
            new EnemyDef { Name = "BOMBER", Model = "Bomber", Health = 80f, Speed = 7f, Radius = 0.9f, Flux = 14, Impact = 40f, Cost = 3.5f, Wave = 7, Ranged = false, Range = 14f, Damage = 0f, Interval = 0f }, // rams
            new EnemyDef { Name = "WARDEN", Model = "Warden", Health = 170f, Speed = 3.85f, Radius = 1.2f, Flux = 28, Impact = 50f, Cost = 6f, Wave = 13, Ranged = true, Range = 22.75f, Damage = 18f, Interval = 2.5f },
            new EnemyDef { Name = "PHANTOM", Model = "Phantom", Health = 45f, Speed = 7f, Radius = 0.68f, Flux = 14, Impact = 30f, Cost = 2.5f, Wave = 11, Ranged = true, Range = 19.25f, Damage = 14f, Interval = 1.6f },
            new EnemyDef { Name = "ARTILLERY", Model = "Artillery", Health = 120f, Speed = 4.55f, Radius = 1.05f, Flux = 22, Impact = 40f, Cost = 5f, Wave = 8, Ranged = true, Range = 71.75f, Damage = 50f, Interval = 6f }, // lobs bombs from the deep bay
            new EnemyDef { Name = "BRUISER", Model = "Bruiser", Health = 340f, Speed = 2.98f, Radius = 1.35f, Flux = 40, Impact = 150f, Cost = 9f, Wave = 12, Ranged = false, Range = 0f, Damage = 0f, Interval = 0f }, // arms, then rushes the reactor
            new EnemyDef { Name = "BOSS", Model = "BossHull", Health = 1000f, Radius = 2.85f, Flux = 150, Special = true },
            new EnemyDef { Name = "POD", Model = "BossPod", Health = 200f, Radius = 1.12f, Flux = 20, Special = true },
        };

        public static EnemyDef Of(EnemyKind kind) => All[(int)kind];
    }

    /// <summary>One boss. Its core opens once its pods are gone, and closes again at each stage.</summary>
    public sealed class BossDef
    {
        public string Name;
        public int Hull;             // which model
        public int Stages;
        public float Health, PodHealth;
        public Vector3[] Pods;       // where they are bolted, in the boss's own space
        public EnemyKind Minion;
        public int Brood;
        public float Size = 1.7f;    // times the model, its pods' places and its reach
        public float Bow = 3.9f, Lift; // from its core to its beam's muzzle, before Size; how far above the middle it flies
        public bool Crosswise, Bombs; // its beam may also sweep top to bottom; it lobs bombs with each brood
    }

    /// <summary>One boss for every fifth round, then round again in endless play.</summary>
    public static class BossRegistry
    {
        static readonly Vector3[] Pair = { new Vector3(-3.45f, 0.15f, -0.45f), new Vector3(3.45f, 0.15f, -0.45f) };
        static readonly Vector3[] Four = { new Vector3(-3.75f, 1.5f, -0.9f), new Vector3(3.75f, 1.5f, -0.9f), new Vector3(-3.75f, -1.5f, -0.9f), new Vector3(3.75f, -1.5f, -0.9f) };

        // Along the flanks of the warship, two forward and two aft, standing well out from the hull.
        static readonly Vector3[] Broadside = { new Vector3(-5.3f, 1.7f, 3f), new Vector3(5.3f, 1.7f, 3f), new Vector3(-5.3f, -2f, -7f), new Vector3(5.3f, -2f, -7f) };

        public static readonly BossDef[] All =
        {
            new BossDef { Name = "RAMPART", Hull = 0, Stages = 2, Health = 520f, PodHealth = 130f, Pods = Pair, Minion = EnemyKind.Swarmer, Brood = 3 },
            new BossDef { Name = "HARBINGER", Hull = 1, Stages = 2, Health = 1300f, PodHealth = 260f, Pods = Pair, Minion = EnemyKind.Dart, Brood = 3, Crosswise = true },
            new BossDef { Name = "SIEGEBREAKER", Hull = 0, Stages = 3, Health = 750f, PodHealth = 120f, Pods = Four, Minion = EnemyKind.Swarmer, Brood = 4, Bombs = true },
            new BossDef { Name = "DREADNOUGHT", Hull = 2, Size = 1f, Bow = 12f, Lift = 3f, Stages = 3, Health = 800f, PodHealth = 120f, Pods = Broadside, Minion = EnemyKind.Dart, Brood = 4, Crosswise = true, Bombs = true },
        };

        public static BossDef For(int wave) => All[(wave / 5 - 1) % All.Length];
    }

    public enum Augment { Ricochet, Vampiric, CryoNova, VolatileFlux, TwinOverclock, Conductor, Horizon, WideField, DeepVent, HairTrigger, Palm, HardMounts, SecondWind, Weave }

    public sealed class AugmentDef { public string Name, Text, Stat; }

    /// <summary>The cards of the draft, in Augment order. Each one's picture is Resources/UI/Cards/aug_(name of the Augment).</summary>
    public static class AugmentRegistry
    {
        static AugmentDef Card(string name, string stat, string text) => new AugmentDef { Name = name, Stat = stat, Text = text };
        public static readonly AugmentDef[] All =
        {
            Card("PRISM RICOCHET", "+1 BOUNCE", "Cutting lasers jump on to a second enemy."),
            Card("VAMPIRIC EDGE", "+8 REACTOR", "Every shot the blade meets mends the reactor."),
            Card("CRYO NOVA", "5 M CHILL", "SHATTER freezes everything near it."),
            Card("VOLATILE FLUX", "+25% FLUX", "Enemies pay more, and burst when they die."),
            Card("TWIN OVERCLOCK", "X2 TIME", "The overclock lasts twice as long."),
            Card("STORM CONDUCTOR", "+4 ARCS", "OVERLOAD strikes further and 50% harder."),
            Card("EVENT HORIZON", "X2.4 CRUSH", "Blasts hit what a stasis well holds even harder."),
            Card("WIDE FIELD", "+50% RADIUS", "EMP mines reach further and stun for 4 s."),
            Card("DEEP VENT", "-50% WAIT", "The purge vent is ready twice as often."),
            Card("HAIR TRIGGER", "+40% SPEED", "Your guns charge, cool and cycle faster."),
            Card("KINETIC PALM", "X2 IMPACT", "What you throw by hand hits twice as hard."),
            Card("HARD MOUNTS", "+40% HEALTH", "Every weapon is tougher."),
            Card("SECOND WIND", "ONCE", "The reactor survives one fatal blow at 30%."),
            Card("NANOWEAVE", "+200 MAX", "A bigger reactor that mends 10% after each round."),
        };

        public static AugmentDef Of(Augment a) => All[(int)a];
    }
}
