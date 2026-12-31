using UnityEngine;

namespace CoreZero
{
    public enum Phase { Briefing, Combat, Intermission, Draft, Won, Lost }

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

        public const int MaxLevel = 3;
        static readonly float[] LevelScale = { 1f, 1.6f, 2.2f };
        public static float Damage(int level) => LevelScale[level - 1];

        public const float HealthGrowth = 1.112f, SwarmGap = 0.6f, HeavyGap = 1.6f;

        /// <summary>Enemy health grows each wave; the player's blaster and cells keep partial pace.</summary>
        public const float PlayerGrowth = 1.09f;
        public static float HealthScale(int wave) => Mathf.Pow(HealthGrowth, wave - 1);
        public static float PlayerScale(int wave) => Mathf.Pow(PlayerGrowth, wave - 1);
        public const float BoltDamage = 9f, RailFalloff = 0.5f;

        public const float PlateLeak = 0.25f; // what a breacher plate lets through from the front
        public const int Waves = 20;
        public const float ReactorHealth = 1000f;
        public const int StartingFlux = 160;
        public const float OverdriveSeconds = 15f;
        public const float ShellRadius = 28f, CoreRadius = 4f;
    }

    public enum FxKind { Tracer, Bolt, Arc, Beam, Burst, Alarm, Deploy, Pickup, Hurt, Shift, Breach }

    /// <summary>Something the simulation did this tick that the view should show.</summary>
    public readonly struct Fx
    {
        public readonly FxKind Kind;
        public readonly Vector3 From, To;
        public readonly int Core; // tints tower effects; -1 = the usual colour
        public Fx(FxKind kind, Vector3 from, Vector3 to, int core = -1) { Kind = kind; From = from; To = to; Core = core; }
        public Fx(FxKind kind, Vector3 at) : this(kind, at, at) { }
    }

    public class Turret
    {
        public TurretKind Kind;
        public Core Core;
        public int Ring, Socket, Id, Shots;
        public float Ramp; // laser warm-up
        public Enemy Locked;
        public readonly System.Collections.Generic.List<Vector3> Drones = new System.Collections.Generic.List<Vector3>();
        public float Health, Cooldown, Overdrive, Silenced;
        public int Leeches, Level = 1, Invested;
        public Vector3 Aim = Vector3.forward;
        public bool Disabled => Silenced > 0f || Leeches > 0;
    }

    public class Enemy
    {
        public EnemyKind Kind;
        public Trait Trait;
        public int Id;
        public float MaxHealth, Barrier, BarrierDelay, Burn, BurnTime, Chill, ChillStrength, Exposed, Revealed;
        public float SalvageBonus; // extra flux if it dies marked
        public bool Guarded; // a Warden is covering it
        public int Launched;
        public bool Cloaked => Kind == EnemyKind.Phantom && Revealed <= 0f && Position.magnitude > 10f;
        public Vector3 Position, Velocity;
        public float Health, Timer, Stun;
        public int Shots;
        public bool Shield; // breacher front plate
        public Turret Clamped; // leech on a turret
        public int Ring = -1; // hijacker on a ring
        public Vector3 RingLocal;
        public bool Dead;
    }

    public class Projectile
    {
        public Vector3 Position, Velocity;
        public float Damage, Life, Blast; // Blast > 0: explodes with this radius
        public bool Hostile;
        public Turret Target; // hostile shells
        public Turret Source; // tower shots: carries the core
        public Enemy Homing;
    }
    public class Mine { public Vector3 Position, Velocity; public Turret Owner; }
    public class Pickup { public Vector3 Position, Velocity; public int Value; }
    public class Pod
    {
        public TurretKind Kind;
        public Core Core;
        public Vector3 Position, Velocity;
        public float Life, Condition = 1f; // health fraction carried over when a turret is moved
        public int Paid, Invested, Level = 1; // Paid comes back on a miss or a sale
        public bool Fresh => Paid == Invested; // only a new pod upgrades; a moved turret just re-seats
    }

    public struct Socket
    {
        public int Ring;
        public Vector3 Local, LocalUp; // ring space
        public Turret Turret;
    }
}
