using System.Collections.Generic;
using UnityEngine;

namespace CoreZero
{
    public enum Phase { Build, Combat, Won, Lost }
    public enum Priority { First, Last, Strongest, Closest }
    public enum PodKind { Weapon, Shield, Charge, Core, Emp }
    public enum Slot { Chamber, Barrel, Feed, Plating, Module, CoreMod }
    public enum Gun { Sidearm, Rifle, Rail, Scattergun }
    /// <summary>What kind of blow it is, where that matters to a combination.</summary>
    public enum Strike { None, Kinetic, Heat, Blast }

    /// <summary>All balance numbers in one place.</summary>
    public static class Balance
    {
        /// <summary>After round ten health climbs faster than weapons can follow: the player has to join the fight.</summary>
        public const float HealthGrowth = 1.136f, LateGrowth = 1.195f, SwarmGap = 0.6f, HeavyGap = 1.6f;

        /// <summary>Enemy health grows each wave; the player's blaster and cells keep partial pace.</summary>
        public const float PlayerGrowth = 1.09f;
        public static float HealthScale(int wave) => Mathf.Pow(HealthGrowth, wave - 1) * Mathf.Pow(LateGrowth, Mathf.Clamp(wave - 10, 0, 10)) * Mathf.Pow(1.07f, Mathf.Max(0, wave - 20)); // endless play climbs more gently
        public static float PlayerScale(int wave) => Mathf.Pow(PlayerGrowth, wave - 1);
        public const float BoltDamage = 9f, RailFalloff = 0.5f;

        public const float PlateLeak = 0.25f; // what a breacher plate lets through from the front
        public const int Waves = 20;
        public const float ReactorHealth = 1000f;
        public const int StartingFlux = 160;
        public const float OverdriveSeconds = 15f;
        public const float CoreRadius = 2.5f;
        public const int ShieldCost = 25, ChargeCost = 30, EmpCost = 35;
        public const float SurgeSeconds = 8f, SagSeconds = 4f, SurgeWait = 45f, SurgePace = 2.2f, SagPace = 0.6f;
        public const float ShieldHealth = 260f, SaberSeconds = 6f, SaberRecharge = 14f;
        public static readonly Vector3 ShieldHalf = new Vector3(3f, 3f, 0.3f);
    }

    public enum FxKind { Tracer, Bolt, Arc, Beam, Burst, Alarm, Deploy, Pickup, Hurt, Breach, Click,
        Shatter, Overload, Crush, Emp, Deflect, Slash, Rail, Repulse, Surge,
        Siren, Alert, Lock, Hit, Lob, Nova, Purge, Jam, Pick, Critical, Fall, Shatterfield, Rifle, Scatter, Pump }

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
        public bool Tracking; // has something to shoot at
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
        public float Stasis, Jolt, Combo; // held in a well, electrified, and the pause after a combination
        public float Dragged;    // seconds a well has pulled it: after GripSeconds it works loose, or a round might never end
        public float Flung;      // thrown by hand: it breaks on what it hits
        public bool Held;        // in a hand's tether
        public float SalvageBonus, Mend; // extra flux, and reactor repair, if it dies marked
        public bool Guarded; // a Warden is covering it
        public int Launched;
        public float Remaining; // path left to the reactor
        public bool Cloaked => Kind == EnemyKind.Phantom && Revealed <= 0f && Remaining > 21f;
        public Vector3 Position, Velocity, Facing = Vector3.back;
        public float Health, Timer, Stun;
        public bool Shield; // breacher front plate
        public bool Dead;
        public Turret Clamped;
        public float Age, Lane;     // since it came in; the height a wasp flies at
        public float Field, Turned; // a shield-bearer: what its field can still take, and seconds it is pulled aside
        public float Fuse;          // a bruiser: seconds since it armed
        public BossDef Boss;
        public float Girth = 1f;    // a boss and its pods come in sizes
        public float Radius => EnemyRegistry.Of(Kind).Radius * Girth;
        public int Stage;
        public readonly object Shown = new object(); // the view's key for its field or shell
        public float Beam;          // a boss: below zero resting, then warning, then sweeping
        public Vector3 BeamFrom, BeamTo, BeamAt;
        public Enemy Parent;        // a pod: what it is bolted to, and where
        public Vector3 Mount;
    }

    public class Projectile
    {
        public Vector3 Position, Velocity;
        public float Damage, Life;
        public bool Hostile; // bound for the reactor
        public float Blast; // mortar shells
        public Turret Source; // carries its weapon's core
        public Enemy Homing;
        public Strike Strike;
        public bool Bomb;           // slow, glowing, and can be shot down
        public float Health;
        public Vector3 Lob;         // what bends its flight
        public bool Breaker, Held;  // a charged pistol bolt; caught in a tether
        public HashSet<Enemy> Cut;  // a blade wave passes through each body once
    }

    public class Mine
    {
        public Vector3 Position, Velocity;
        public Turret Owner;
    }

    /// <summary>An EMP mine where it was thrown, waiting for company.</summary>
    public class Trap
    {
        public Vector3 Position, Velocity;
        public float Age;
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
