using UnityEngine;

namespace CoreZero
{
    public enum Phase { Build, Combat, Won, Lost }
    public enum Priority { First, Last, Strongest, Closest }
    public enum PodKind { Weapon, Shield, Charge }
    public enum Slot { Chamber, Barrel, Feed, Plating, Module, CoreMod }
    public enum Gun { Sidearm, Scattergun }

    public readonly struct TurretStats
    {
        public readonly string Name;
        public readonly int Cost;
        public readonly float Health, Range, Damage, Interval;
        public TurretStats(string name, int cost, float health, float range, float damage, float interval)
        { Name = name; Cost = cost; Health = health; Range = range; Damage = damage; Interval = interval; }
    }

    public readonly struct EnemyStats
    {
        public readonly float Health, Speed, Radius;
        public readonly int Flux;
        public EnemyStats(float health, float speed, float radius, int flux)
        { Health = health; Speed = speed; Radius = radius; Flux = flux; }
    }

    /// <summary>How a body fights: ranged ones shell the reactor once within Range, melee ones go for what they can reach.</summary>
    public readonly struct Attack
    {
        public readonly bool Ranged;
        public readonly float Range, Damage, Interval;
        public Attack(bool ranged, float range, float damage, float interval)
        { Ranged = ranged; Range = range; Damage = damage; Interval = interval; }
    }

    /// <summary>All balance numbers in one place.</summary>
    public static class Balance
    {
        // cost, health, range, damage, interval (continuous frames read damage as per second)
        public static readonly TurretStats[] Turrets =
        {
            new TurretStats("Pulse Repeater", 40, 100f, 18f, 3.5f, 0.18f),
            new TurretStats("Arc Pylon", 60, 100f, 15f, 12f, 0.9f),
            new TurretStats("Rail Lance", 100, 80f, 24f, 45f, 3f),
            new TurretStats("Aegis Projector", 50, 180f, 7f, 14f, 1f),
            new TurretStats("Tether Siphon", 50, 100f, 11f, 10f, 1f),
            new TurretStats("Mortar", 70, 90f, 22f, 45f, 2.4f),
            new TurretStats("Cutting Laser", 70, 90f, 18f, 17f, 1f),
            new TurretStats("Missile Rack", 80, 90f, 26f, 19f, 2.4f),
            new TurretStats("Flak Gun", 60, 120f, 13f, 16f, 0.7f),
            new TurretStats("Mine Layer", 60, 100f, 11f, 80f, 2f),
            new TurretStats("Pulse Emitter", 60, 140f, 11f, 34f, 1.6f),
            new TurretStats("Drone Bay", 100, 80f, 20f, 5f, 0.4f),
        };

        public static readonly EnemyStats[] Enemies =
        {
            new EnemyStats(22f, 5.5f, 0.35f, 6),
            new EnemyStats(45f, 3.8f, 0.4f, 10),
            new EnemyStats(220f, 1.8f, 1.1f, 30),
            new EnemyStats(60f, 2.4f, 0.6f, 16),
            new EnemyStats(600f, 3f, 1.1f, 90),
            new EnemyStats(18f, 8f, 0.3f, 7),
            new EnemyStats(90f, 3f, 0.7f, 14),
            new EnemyStats(420f, 1.5f, 1.4f, 60),
            new EnemyStats(70f, 3f, 0.5f, 18),
            new EnemyStats(80f, 4f, 0.6f, 14),
            new EnemyStats(170f, 2.2f, 0.8f, 28),
            new EnemyStats(45f, 4f, 0.45f, 14),
        };

        // For melee bodies: Range is how far off they notice a weapon or shield, Damage is per second in contact.
        public static readonly Attack[] Attacks =
        {
            new Attack(false, 3f, 10f, 0f),  // Swarmer
            new Attack(false, 8f, 7f, 0f),   // Leech
            new Attack(true, 18f, 30f, 2.5f), // Breacher
            new Attack(false, 8f, 8f, 0f),   // Disruptor
            new Attack(false, 6f, 30f, 0f),  // Hijacker
            new Attack(true, 10f, 5f, 1.2f), // Dart
            new Attack(false, 3f, 14f, 0f),  // Splitter
            new Attack(true, 24f, 0f, 4f),   // Carrier: launches swarmers
            new Attack(true, 12f, 6f, 2f),   // Mender
            new Attack(false, 8f, 0f, 0f),   // Bomber: rams
            new Attack(true, 13f, 18f, 2.5f), // Warden
            new Attack(true, 11f, 14f, 1.6f), // Phantom
        };

        /// <summary>After round ten health climbs faster than weapons can follow: the player has to join the fight.</summary>
        public const float HealthGrowth = 1.112f, LateGrowth = 1.14f, SwarmGap = 0.6f, HeavyGap = 1.6f;

        /// <summary>Enemy health grows each wave; the player's blaster and cells keep partial pace.</summary>
        public const float PlayerGrowth = 1.09f;
        public static float HealthScale(int wave) => Mathf.Pow(HealthGrowth, wave - 1) * Mathf.Pow(LateGrowth, Mathf.Max(0, wave - 10));
        public static float PlayerScale(int wave) => Mathf.Pow(PlayerGrowth, wave - 1);
        public const float BoltDamage = 9f, RailFalloff = 0.5f;

        public const float PlateLeak = 0.25f; // what a breacher plate lets through from the front
        public const int Waves = 20;
        public const float ReactorHealth = 1000f;
        public const int StartingFlux = 160;
        public const float OverdriveSeconds = 15f;
        public const float CoreRadius = 2.5f;
        public const int ShieldCost = 25, ChargeCost = 30;
        public const float ShieldHealth = 260f, SaberSeconds = 6f, SaberRecharge = 14f;
        public static readonly Vector3 ShieldHalf = new Vector3(2f, 2f, 0.3f);
        public static readonly int[] GunCost = { 0, 220 };
    }

    public enum FxKind { Tracer, Bolt, Arc, Beam, Burst, Alarm, Deploy, Pickup, Hurt, Breach, Click }

    /// <summary>Something the simulation did this tick that the view should show.</summary>
    public readonly struct Fx
    {
        public readonly FxKind Kind;
        public readonly Vector3 From, To;
        public readonly int Core; // tints tower effects; -1 = the usual colour
        public Fx(FxKind kind, Vector3 from, Vector3 to, int core = -1) { Kind = kind; From = from; To = to; Core = core; }
        public Fx(FxKind kind, Vector3 at) : this(kind, at, at) { }
    }

    /// <summary>A bought weapon part: which upgrade it is, how good, and whether its wires are plugged in.</summary>
    public class Part
    {
        public int Upgrade, Tier;
        public bool Wired;
    }

    public class Turret
    {
        public TurretKind Kind;
        public Core Core;
        public Priority Priority;
        public int Id, Shots;
        public Vector3 At, Up = Vector3.up; // where it is bolted, and the face's direction
        public Vector3 Position => At + Up * 0.8f;
        public readonly Part[] Parts = new Part[6];
        public float Ramp; // laser warm-up, repeater spin-up
        public Enemy Locked;
        public readonly System.Collections.Generic.List<Vector3> Drones = new System.Collections.Generic.List<Vector3>();
        public float Health, Cooldown, Overdrive, Silenced;
        public int Leeches;
        public bool Charged; // a C4 charge is stuck to it
        public Vector3 Aim = Vector3.forward;
        public bool Disabled => Silenced > 0f || Leeches > 0;
    }

    public class Shield
    {
        public int Id;
        public Box Box;
        public float Health;
        public bool Charged;
    }

    public class Enemy
    {
        public EnemyKind Kind;
        public Trait Trait;
        public int Id;
        public float MaxHealth, Barrier, BarrierDelay, Burn, BurnTime, Chill, ChillStrength, Exposed, Revealed;
        public float SalvageBonus, Mend; // extra flux, and reactor repair, if it dies marked
        public bool Guarded; // a Warden is covering it
        public int Launched;
        public float Remaining; // path left to the reactor
        public bool Cloaked => Kind == EnemyKind.Phantom && Revealed <= 0f && Remaining > 12f;
        public Vector3 Position, Velocity, Facing = Vector3.back;
        public float Health, Timer, Stun;
        public bool Shield; // breacher front plate
        public bool Dead;
        public Turret Clamped;
    }

    public class Projectile
    {
        public Vector3 Position, Velocity;
        public float Damage, Life;
        public bool Hostile; // bound for the reactor
        public float Blast; // mortar shells
        public Turret Source; // carries its weapon's core
        public Enemy Homing;
    }

    public class Mine
    {
        public Vector3 Position, Velocity;
        public Turret Owner;
    }

    public class Pickup
    {
        public Vector3 Position, Velocity;
        public int Value;
    }

    /// <summary>Something bought and in the hand, or thrown and looking for its place.</summary>
    public class Pod
    {
        public PodKind Kind;
        public TurretKind Frame;
        public Core Core;
        public Vector3 Position, Velocity;
        public float Life = -1f; // negative while held
        public int Paid;
    }
}
