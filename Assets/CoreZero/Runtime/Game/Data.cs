using UnityEngine;

namespace CoreZero
{
    public enum TurretKind { Repeater, Arc, Rail, Aegis, Siphon }
    public enum EnemyKind { Swarmer, Leech, Breacher, Disruptor, Hijacker }
    public enum Mod { ChainCell, RingFireRate, LaunchPower, CoreArmour, Calibration, Salvage, Magnet, LongOverdrive }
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
        public static readonly TurretStats[] Turrets =
        {
            new TurretStats("Pulse Repeater", 40, 100f, 18f, 7f, 0.18f),
            new TurretStats("Arc Pylon", 60, 100f, 15f, 14f, 0.9f),
            new TurretStats("Rail Lance", 100, 80f, 24f, 55f, 3f),
            new TurretStats("Aegis Projector", 50, 180f, 6f, 0f, 1f),
            new TurretStats("Tether Siphon", 50, 100f, 9f, 0f, 1f),
        };

        public static readonly EnemyStats[] Enemies =
        {
            new EnemyStats(22f, 5.5f, 0.35f, 6),
            new EnemyStats(45f, 3.8f, 0.4f, 10),
            new EnemyStats(220f, 1.8f, 1.1f, 30),
            new EnemyStats(60f, 2.4f, 0.6f, 16),
            new EnemyStats(600f, 3f, 1.1f, 90),
        };

        public static readonly string[] ModText =
        {
            "Cells chain to a second turret",
            "Ring spin boosts Repeater fire rate",
            "Launching amplifies your palm blaster",
            "Reactor +150 max, repairs 250",
            "All turrets +25% damage",
            "Turrets cost 20% less",
            "Flux magnet reach doubled",
            "Overdrive lasts 10 s longer",
        };

        /// <summary>How often each mod can be drafted, in Mod order. Every offer needs three different ones.</summary>
        public static readonly int[] ModCap = { 1, 1, 1, 99, 99, 2, 2, 99 };

        public const int MaxLevel = 3;
        static readonly float[] LevelScale = { 1f, 1.6f, 2.2f };
        public static float Damage(int level) => LevelScale[level - 1];
        public static float MaxHealth(TurretKind kind, int level) => Turrets[(int)kind].Health * (1f + 0.35f * (level - 1));
        public static float Reach(TurretKind kind, int level) => Turrets[(int)kind].Range *
            (1f + (kind == TurretKind.Aegis || kind == TurretKind.Siphon ? 0.3f : 0.08f) * (level - 1));

        /// <summary>Per wave: swarmers, leeches, breachers, disruptors, hijackers. A new type arrives nearly alone.</summary>
        public static readonly int[][] WaveTable =
        {
            new[] { 8, 0, 0, 0, 0 }, new[] { 6, 4, 0, 0, 0 }, new[] { 18, 4, 0, 0, 0 }, new[] { 6, 0, 2, 0, 0 },
            new[] { 22, 6, 2, 0, 0 }, new[] { 8, 0, 0, 3, 0 }, new[] { 30, 8, 3, 2, 0 }, new[] { 14, 4, 2, 0, 1 },
            new[] { 36, 10, 4, 3, 0 }, new[] { 18, 8, 6, 2, 0 }, new[] { 44, 12, 5, 4, 1 }, new[] { 48, 14, 8, 5, 2 },
        };
        public const float HealthGrowth = 1.23f, SwarmGap = 0.7f, HeavyGap = 2.2f;

        /// <summary>Enemy health grows each wave; the player's blaster and cells keep partial pace.</summary>
        public const float PlayerGrowth = 1.15f;
        public static float HealthScale(int wave) => Mathf.Pow(HealthGrowth, wave - 1);
        public static float PlayerScale(int wave) => Mathf.Pow(PlayerGrowth, wave - 1);
        public const float BoltDamage = 9f, RailFalloff = 0.5f;

        public const int Waves = 12;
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
        public Fx(FxKind kind, Vector3 from, Vector3 to) { Kind = kind; From = from; To = to; }
        public Fx(FxKind kind, Vector3 at) : this(kind, at, at) { }
    }

    public class Turret
    {
        public TurretKind Kind;
        public int Ring, Socket, Id;
        public float Health, Cooldown, Overdrive, Silenced;
        public int Leeches, Level = 1, Invested;
        public Vector3 Aim = Vector3.forward;
        public bool Disabled => Silenced > 0f || Leeches > 0;
    }

    public class Enemy
    {
        public EnemyKind Kind;
        public int Id;
        public Vector3 Position, Velocity;
        public float Health, Timer, Stun;
        public int Shots;
        public bool Shield; // breacher front plate
        public Turret Clamped; // leech on a turret
        public int Ring = -1; // hijacker on a ring
        public Vector3 RingLocal;
        public bool Dead;
    }

    public class Projectile { public Vector3 Position, Velocity; public float Damage, Life; public bool Hostile; public Turret Target; }
    public class Pickup { public Vector3 Position, Velocity; public int Value; }
    public class Pod
    {
        public TurretKind Kind;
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
