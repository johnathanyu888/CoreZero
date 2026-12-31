using System.Collections.Generic;
using UnityEngine;

namespace CoreZero
{
    public partial class Sim
    {
        // ---------------------------------------------------------------- enemies

        void StepEnemies(float dt)
        {
            foreach (var e in Enemies) e.Guarded = false;
            foreach (var w in Enemies)
            {
                if (w.Dead || w.Kind != EnemyKind.Warden) continue;
                foreach (var e in Enemies)
                    if (e != w && !e.Dead && Vector3.Distance(e.Position, w.Position) < 5f) e.Guarded = true;
            }
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                if (e.Dead) continue;
                Afflictions(e, dt);
                if (e.Dead) continue;
                if (e.Stun > 0f) { e.Stun -= dt; e.Position += e.Velocity * dt; continue; }
                e.Timer -= dt;
                var stats = Balance.Enemies[(int)e.Kind];
                switch (e.Kind)
                {
                    case EnemyKind.Swarmer: Charge(e, stats.Speed, 18f, dt); break;
                    case EnemyKind.Splitter: Charge(e, stats.Speed, 40f, dt); break;
                    case EnemyKind.Phantom: Charge(e, stats.Speed, 30f, dt); break;
                    case EnemyKind.Warden: Charge(e, stats.Speed, 50f, dt); break;
                    case EnemyKind.Dart:
                        // Jinks across its own path, hard to lead.
                        Vector3 side = Vector3.Cross(e.Position, Vector3.up).normalized;
                        e.Position += side * Mathf.Sin(Time * 6f + e.Id) * 4f * dt;
                        Charge(e, stats.Speed, 14f, dt);
                        break;
                    case EnemyKind.Leech: StepLeech(e, stats, dt); break;
                    case EnemyKind.Breacher:
                        if (e.Position.magnitude > 13f) Steer(e, Vector3.zero, stats.Speed, dt);
                        else
                        {
                            Drift(e, dt);
                            if (e.Timer <= 0f) FireAt(e);
                        }
                        break;
                    case EnemyKind.Disruptor: StepDisruptor(e, stats, dt); break;
                    case EnemyKind.Hijacker: StepHijacker(e, stats, dt); break;
                    case EnemyKind.Carrier: StepCarrier(e, stats, dt); break;
                    case EnemyKind.Mender: StepMender(e, stats, dt); break;
                    case EnemyKind.Bomber: StepBomber(e, stats, dt); break;
                }
            }
        }

        /// <summary>Burning, regeneration, shield recharge and timed effects.</summary>
        void Afflictions(Enemy e, float dt)
        {
            e.Chill = Mathf.Max(0f, e.Chill - dt);
            e.Exposed = Mathf.Max(0f, e.Exposed - dt);
            e.Revealed = Mathf.Max(0f, e.Revealed - dt);
            e.BarrierDelay -= dt;
            if (e.Trait == Trait.Shielded && e.BarrierDelay <= 0f)
                e.Barrier = Mathf.Min(e.MaxHealth * 0.6f, e.Barrier + e.MaxHealth * 0.2f * dt);
            if (e.BurnTime > 0f)
            {
                e.BurnTime -= dt;
                e.Health -= e.Burn * dt;
                if (e.Health <= 0f) Kill(e, true);
                if (e.BurnTime <= 0f) e.Burn = 0f;
            }
            else if (e.Trait == Trait.Regenerating) e.Health = Mathf.Min(e.MaxHealth, e.Health + e.MaxHealth * 0.04f * dt);
        }

        void Drift(Enemy e, float dt)
        {
            e.Velocity = ZeroG.Damp(e.Velocity, 3f, dt);
            e.Position += e.Velocity * dt;
        }

        /// <summary>Straight for the reactor, spending itself on arrival.</summary>
        void Charge(Enemy e, float speed, float damage, float dt)
        {
            Steer(e, Vector3.zero, speed, dt);
            if (e.Position.magnitude >= Balance.CoreRadius + 0.8f) return;
            DamageReactor(damage);
            Kill(e, false);
        }

        void StepCarrier(Enemy e, EnemyStats stats, float dt)
        {
            if (e.Launched >= 8) { Charge(e, stats.Speed, 80f, dt); return; }
            if (e.Position.magnitude > 16f) { Steer(e, Vector3.zero, stats.Speed, dt); return; }
            Drift(e, dt);
            if (e.Timer > 0f) return;
            e.Timer = 4f;
            e.Launched++;
            Spawn(EnemyKind.Swarmer, e.Position - e.Position.normalized * 1.8f);
        }

        void StepMender(Enemy e, EnemyStats stats, float dt)
        {
            Enemy patient = null;
            float best = float.MaxValue;
            foreach (var other in Enemies)
            {
                if (other == e || other.Dead || other.Kind == EnemyKind.Mender) continue;
                float d = Vector3.Distance(other.Position, e.Position);
                if (d < 6f) other.Health = Mathf.Min(other.MaxHealth, other.Health + 12f * Balance.HealthScale(Wave) * dt);
                if (d < best) { best = d; patient = other; }
            }
            if (patient == null) Charge(e, stats.Speed, 20f, dt);
            else if (best > 3f) Steer(e, patient.Position, stats.Speed, dt);
            else Drift(e, dt);
        }

        void StepBomber(Enemy e, EnemyStats stats, float dt)
        {
            var target = NearestTurret(e.Position);
            if (target == null) { Charge(e, stats.Speed, 40f, dt); return; }
            Vector3 goal = Position(target);
            Steer(e, goal, stats.Speed, dt, ignoreRings: (goal - e.Position).magnitude < 3f);
            if (Vector3.Distance(e.Position, goal) >= 1.2f) return;
            DamageTurret(target, 70f);
            Kill(e, false);
        }

        Turret NearestTurret(Vector3 from)
        {
            Turret target = null;
            float best = float.MaxValue;
            foreach (var t in Turrets)
            {
                float d = (Position(t) - from).sqrMagnitude;
                if (d < best) { best = d; target = t; }
            }
            return target;
        }

        /// <summary>A breacher shells the reactor and the nearest turret by turns.</summary>
        void FireAt(Enemy e)
        {
            e.Timer = 2.5f;
            Turret target = null;
            float best = 24f;
            if (e.Shots++ % 2 == 0)
                foreach (var t in Turrets)
                {
                    float d = Vector3.Distance(Position(t), e.Position);
                    if (d < best && !Blocked(e.Position, Position(t))) { best = d; target = t; }
                }
            Vector3 goal = target != null ? Position(target) : Vector3.zero;
            Projectiles.Add(new Projectile
            { Position = e.Position, Velocity = (goal - e.Position).normalized * 9f, Damage = target != null ? 45f : 30f, Life = 5f, Hostile = true, Target = target });
        }

        void StepLeech(Enemy e, EnemyStats stats, float dt)
        {
            if (e.Clamped != null)
            {
                var host = e.Clamped;
                e.Position = Position(host) + SocketUp(host.Socket) * 0.5f;
                e.Velocity = Vector3.zero;
                DamageTurret(host, 6f * dt);
                return;
            }
            var target = NearestTurret(e.Position);
            if (target == null)
            {
                Steer(e, Vector3.zero, stats.Speed, dt);
                if (e.Position.magnitude < Balance.CoreRadius + 0.8f) { DamageReactor(30f); Kill(e, false); }
                return;
            }
            Vector3 goal = Position(target);
            Steer(e, goal, stats.Speed, dt, ignoreRings: (goal - e.Position).magnitude < 3f);
            if (Vector3.Distance(e.Position, goal) < 1f)
            {
                e.Clamped = target;
                target.Leeches++;
                Events.Add(new Fx(FxKind.Alarm, goal));
            }
        }

        void StepDisruptor(Enemy e, EnemyStats stats, float dt)
        {
            Vector3 goal = Vector3.zero;
            float best = float.MaxValue;
            foreach (var t in Turrets)
            {
                float d = (Position(t) - e.Position).sqrMagnitude;
                if (d < best) { best = d; goal = Position(t); }
            }
            float distance = Vector3.Distance(e.Position, goal);
            if (distance > 4f) Steer(e, goal, stats.Speed, dt);
            else { e.Velocity = ZeroG.Damp(e.Velocity, 3f, dt); e.Position += e.Velocity * dt; }
            if (e.Timer > 0f) return;
            e.Timer = 6f;
            Events.Add(new Fx(FxKind.Burst, e.Position));
            foreach (var t in Turrets)
                if (Vector3.Distance(Position(t), e.Position) < 7f) t.Silenced = 3f;
            if (Turrets.Count == 0) DamageReactor(15f);
        }

        void StepHijacker(Enemy e, EnemyStats stats, float dt)
        {
            if (e.Ring >= 0)
            {
                e.Position = Rings[e.Ring].transform.TransformPoint(e.RingLocal);
                e.Velocity = Vector3.zero;
                DamageReactor(2f * dt);
                return;
            }
            int ring = Rings.Length - 1;
            Vector3 local = Rings[ring].transform.InverseTransformPoint(e.Position);
            local.y = 0f;
            Vector3 onRing = (local.sqrMagnitude > 0.01f ? local.normalized : Vector3.right) * Rings[ring].radius;
            Vector3 goal = Rings[ring].transform.TransformPoint(onRing);
            Steer(e, goal, stats.Speed, dt, ignoreRings: true);
            if (Vector3.Distance(e.Position, goal) < 1.2f)
            {
                e.Ring = ring;
                e.RingLocal = onRing;
                Events.Add(new Fx(FxKind.Alarm, goal));
            }
        }

        /// <summary>Seek plus analytic avoidance of the core, the rings and flock mates. No navmesh.</summary>
        void Steer(Enemy e, Vector3 goal, float speed, float dt, bool ignoreRings = false)
        {
            float radius = Balance.Enemies[(int)e.Kind].Radius;
            Vector3 to = goal - e.Position;
            Vector3 desired = to.normalized;

            // Go around the reactor when it sits between the enemy and a goal elsewhere.
            if (goal.sqrMagnitude > 1f)
            {
                float t = Mathf.Clamp01(Vector3.Dot(-e.Position, to) / Mathf.Max(0.01f, to.sqrMagnitude));
                Vector3 closest = e.Position + to * t;
                if (closest.magnitude < Balance.CoreRadius + 1.5f)
                    desired += (closest.sqrMagnitude > 0.01f ? closest.normalized : Vector3.up) * 1.5f;
            }
            if (!ignoreRings)
                foreach (var ring in Rings)
                {
                    float gap = ring.Distance(e.Position + e.Velocity * 0.35f, out var normal) - radius;
                    if (gap < 1.2f) desired += normal * ((1.2f - gap) * 1.6f);
                }
            foreach (var other in Enemies)
            {
                if (other == e || other.Dead) continue;
                Vector3 apart = e.Position - other.Position;
                float want = radius + Balance.Enemies[(int)other.Kind].Radius + 0.4f;
                float d = apart.magnitude;
                if (d < want && d > 0.001f) desired += apart / d * (want - d);
            }
            if (e.Trait == Trait.Swift) speed *= 1.5f;
            if (e.Chill > 0f) speed *= 1f - e.ChillStrength;
            foreach (var t in Turrets)
                if (t.Kind == TurretKind.Siphon && !t.Disabled && Vector3.Distance(Position(t), e.Position) < Reach(t))
                {
                    float slow = (t.Overdrive > 0f ? 0.7f : 0.5f) + 0.06f * (t.Level - 1) + 0.1f * Count(Boost.Signature, t.Kind);
                    speed *= 1f - Mathf.Min(0.85f, e.Trait == Trait.Coldproof ? slow * 0.5f : slow);
                    break;
                }
            e.Velocity = Vector3.Lerp(e.Velocity, desired.normalized * speed, 1f - Mathf.Exp(-2.5f * dt));
            e.Position += e.Velocity * dt;
        }

        public void DamageTurret(Turret turret, float amount)
        {
            turret.Health -= amount;
            if (turret.Health > 0f) return;
            foreach (var e in Enemies) if (e.Clamped == turret) e.Clamped = null;
            turret.Leeches = 0;
            Events.Add(new Fx(FxKind.Burst, Position(turret)));
            Mines.RemoveAll(m => m.Owner == turret);
            Sockets[turret.Socket].Turret = null;
            Turrets.Remove(turret);
        }

        // ---------------------------------------------------------------- turrets

        void StepTurrets(float dt)
        {
            for (int index = 0; index < Turrets.Count; index++)
            {
                var t = Turrets[index];
                t.Silenced = Mathf.Max(0f, t.Silenced - dt);
                t.Overdrive = Mathf.Max(0f, t.Overdrive - dt);
                t.Cooldown -= dt;
                if (t.Disabled) continue;
                var stats = Balance.Turrets[(int)t.Kind];
                float reach = Reach(t), damage = stats.Damage * Power(t);
                float speed = 1f + 0.15f * Count(Boost.Rate, t.Kind);
                int signature = Count(Boost.Signature, t.Kind);
                bool hot = t.Overdrive > 0f;
                Vector3 muzzle = Position(t);

                if (t.Kind == TurretKind.Aegis || t.Kind == TurretKind.Siphon)
                {
                    // For these two the rate upgrade is self-repair.
                    RepairTurret(t, 4f * Count(Boost.Rate, t.Kind) * dt);
                    speed = 1f;
                }

                switch (t.Kind)
                {
                    case TurretKind.Siphon: // always tethering; overdriven it reels the small ones in
                        foreach (var e in InRange(muzzle, reach))
                        {
                            if (hot && (e.Kind == EnemyKind.Swarmer || e.Kind == EnemyKind.Leech) && e.Trait != Trait.Grounded)
                                e.Position = Vector3.MoveTowards(e.Position, muzzle, 2f * dt);
                            Hit(e, t, damage * (hot ? 7f : 1f) * dt, muzzle, dt);
                        }
                        break;
                    case TurretKind.Aegis: // anything inside the dome sizzles
                        if (t.Cooldown > 0f) break;
                        t.Cooldown = stats.Interval;
                        foreach (var e in InRange(muzzle, reach)) Hit(e, t, damage, muzzle);
                        break;
                    case TurretKind.Pulse:
                    {
                        if (t.Cooldown > 0f) break;
                        var near = InRange(muzzle, reach);
                        if (near.Count == 0) break;
                        t.Cooldown = stats.Interval / speed * (hot ? 0.5f : 1f);
                        Events.Add(new Fx(FxKind.Burst, muzzle, muzzle, (int)t.Core));
                        foreach (var e in near)
                        {
                            Events.Add(new Fx(FxKind.Arc, muzzle, e.Position, (int)t.Core));
                            if (e.Trait != Trait.Grounded) e.Position += (e.Position - muzzle).normalized * 0.8f * signature;
                            Hit(e, t, damage, muzzle);
                        }
                        break;
                    }
                    case TurretKind.Mine:
                        if (t.Cooldown > 0f || MineCount(t) >= 6 + 2 * signature) break;
                        t.Cooldown = stats.Interval / speed * (hot ? 0.3f : 1f);
                        // Thrown outward, where trouble comes from, and left drifting.
                        var toss = muzzle.normalized * 2f + new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f));
                        // With anyone within twice its reach, it throws at them instead.
                        var prey = Target(muzzle, reach * 2f, piercing: true);
                        if (prey != null) toss = (prey.Position - muzzle).normalized * 6f + toss * 0.2f;
                        Mines.Add(new Mine { Position = muzzle, Velocity = toss.normalized * reach * 0.8f, Owner = t });
                        break;
                    case TurretKind.Drone:
                        StepDrones(t, muzzle, reach, damage, speed, signature, hot, dt);
                        break;
                    default:
                        Aimed(t, stats, muzzle, reach, damage, speed, signature, hot, dt);
                        break;
                }
            }
            StepFences(dt);
        }

        /// <summary>Frames that pick one target and shoot at it.</summary>
        void Aimed(Turret t, TurretStats stats, Vector3 muzzle, float reach, float damage, float speed, int signature, bool hot, float dt)
        {
            var target = Target(muzzle, reach, t.Kind == TurretKind.Rail, t.Core == Core.Photon);
            if (target == null) { t.Ramp = 0f; return; }
            t.Aim = (target.Position - muzzle).normalized;
            int core = (int)t.Core;
            float falloff = Mathf.Min(1f, Balance.RailFalloff + 0.15f * signature);

            if (t.Kind == TurretKind.Laser)
            {
                if (t.Locked != target) { t.Locked = target; t.Ramp = 0f; }
                t.Ramp = hot ? 1f : Mathf.Min(1f, t.Ramp + dt * (1f + signature) / 3f);
                float tick = damage * speed * Mathf.Lerp(1f, 4f, t.Ramp) * (hot ? 1.5f : 1f) * dt;
                Events.Add(new Fx(FxKind.Beam, muzzle, target.Position, core));
                Hit(target, t, tick, muzzle, dt);
                return;
            }
            if (t.Kind == TurretKind.Rail && hot)
            {
                // Continuous sweeping beam.
                Line(muzzle, t.Aim, reach, 0.7f, 60f * Power(t) * dt, falloff, t, dt);
                Events.Add(new Fx(FxKind.Beam, muzzle, muzzle + t.Aim * reach, core));
                return;
            }
            if (t.Cooldown > 0f) return;
            float interval = stats.Interval / speed;
            if (t.Kind == TurretKind.Repeater)
            {
                if (hot) interval *= 0.5f;
                if (Has(Boost.SpinUp)) interval /= 1f + Mathf.Abs(Rings[t.Ring].spinSpeed) / 40f;
            }
            t.Cooldown = interval;
            t.Shots++;

            switch (t.Kind)
            {
                case TurretKind.Repeater:
                    Events.Add(new Fx(FxKind.Tracer, muzzle, target.Position, core));
                    Hit(target, t, damage, muzzle);
                    if (hot) Splash(target.Position, 2.5f, damage * 0.7f);
                    if (signature > 0 && t.Shots % 4 == 0)
                    {
                        var others = InRange(muzzle, reach);
                        for (int i = 0, extra = signature; i < others.Count && extra > 0; i++)
                        {
                            if (others[i] == target) continue;
                            Events.Add(new Fx(FxKind.Tracer, muzzle, others[i].Position, core));
                            Hit(others[i], t, damage, muzzle);
                            extra--;
                        }
                    }
                    break;
                case TurretKind.Arc:
                    Chain(muzzle, target, (hot ? 8 : 3) + t.Level - 1 + 2 * signature, damage, hot, t);
                    break;
                case TurretKind.Rail:
                    Events.Add(new Fx(FxKind.Beam, muzzle, muzzle + t.Aim * reach, core));
                    Line(muzzle, t.Aim, reach, 0.3f, damage, falloff, t);
                    break;
                case TurretKind.Flak:
                    float cone = 30f * (1f + 0.3f * signature) * (hot ? 1.6f : 1f);
                    foreach (var e in InRange(muzzle, reach))
                    {
                        if (Vector3.Angle(t.Aim, e.Position - muzzle) > cone) continue;
                        Events.Add(new Fx(FxKind.Tracer, muzzle, e.Position, core));
                        Hit(e, t, damage, muzzle);
                    }
                    break;
                case TurretKind.Mortar:
                {
                    const float shell = 16f;
                    Vector3 lead = target.Position + target.Velocity * (Vector3.Distance(muzzle, target.Position) / shell);
                    Projectiles.Add(new Projectile
                    {
                        Position = muzzle, Velocity = (lead - muzzle).normalized * shell, Damage = damage * (hot ? 1.6f : 1f),
                        Life = Vector3.Distance(muzzle, lead) / shell, Blast = 3f * (1f + 0.4f * signature), Source = t
                    });
                    Events.Add(new Fx(FxKind.Bolt, muzzle, lead, core));
                    break;
                }
                case TurretKind.Missile:
                {
                    var others = InRange(muzzle, reach);
                    int salvo = 3 + signature + (hot ? 2 : 0);
                    for (int i = 0; i < salvo; i++)
                    {
                        var quarry = others.Count > 0 ? others[i % others.Count] : target;
                        var fan = Quaternion.AngleAxis((i - (salvo - 1) * 0.5f) * 18f, muzzle.normalized) * t.Aim;
                        Projectiles.Add(new Projectile
                        { Position = muzzle, Velocity = fan * 14f, Damage = damage, Life = 4f, Homing = quarry, Source = t });
                    }
                    Events.Add(new Fx(FxKind.Bolt, muzzle, target.Position, core));
                    break;
                }
            }
        }

        void StepDrones(Turret t, Vector3 muzzle, float reach, float damage, float speed, int signature, bool hot, float dt)
        {
            int wing = 2 + signature + (hot ? 2 : 0);
            while (t.Drones.Count < wing) t.Drones.Add(muzzle);
            if (t.Drones.Count > wing) t.Drones.RemoveRange(wing, t.Drones.Count - wing);
            var targets = InRange(muzzle, reach);
            if (t.Core != Core.Photon) targets.RemoveAll(e => e.Cloaked);
            targets.Sort((a, b) => a.Position.sqrMagnitude.CompareTo(b.Position.sqrMagnitude));
            bool fire = t.Cooldown <= 0f;
            if (fire) t.Cooldown = Balance.Turrets[(int)t.Kind].Interval / speed;
            for (int i = 0; i < t.Drones.Count; i++)
            {
                Enemy target = targets.Count > 0 ? targets[i % targets.Count] : null;
                Vector3 station = target != null
                    ? target.Position + Quaternion.Euler(0f, i * 90f + Time * 90f, 0f) * Vector3.forward * 1.5f
                    : muzzle + Quaternion.Euler(0f, i * 360f / wing + Time * 60f, 0f) * Vector3.forward * 1.4f;
                t.Drones[i] = Vector3.MoveTowards(t.Drones[i], station, 14f * dt);
                if (!fire || target == null || Vector3.Distance(t.Drones[i], target.Position) > 3f) continue;
                Events.Add(new Fx(FxKind.Tracer, t.Drones[i], target.Position, (int)t.Core));
                Hit(target, t, damage, t.Drones[i]);
            }
        }

        int MineCount(Turret owner)
        {
            int n = 0;
            foreach (var m in Mines) if (m.Owner == owner) n++;
            return n;
        }

        void StepMines(float dt)
        {
            for (int i = Mines.Count - 1; i >= 0; i--)
            {
                if (i >= Mines.Count) continue;
                var m = Mines[i];
                m.Velocity = ZeroG.Damp(m.Velocity, 1.2f, dt);
                // Magnetic: creeps after anything within two reaches, so none sits forever just short of a parked breacher.
                var near = Target(m.Position, 2f * Reach(m.Owner), piercing: true);
                if (near != null) m.Velocity = Vector3.Lerp(m.Velocity, (near.Position - m.Position).normalized * 6f, 1f - Mathf.Exp(-3f * dt));
                m.Position += m.Velocity * dt;
                foreach (var e in Enemies)
                {
                    if (e.Dead || Vector3.Distance(e.Position, m.Position) > 2.2f + Balance.Enemies[(int)e.Kind].Radius) continue;
                    Mines.RemoveAt(i);
                    Events.Add(new Fx(FxKind.Burst, m.Position, m.Position, (int)m.Owner.Core));
                    foreach (var caught in InRange(m.Position, 2.5f))
                        Hit(caught, m.Owner, Balance.Turrets[(int)TurretKind.Mine].Damage * Power(m.Owner), m.Position);
                    break;
                }
            }
        }

        List<Enemy> InRange(Vector3 from, float range)
        {
            var list = new List<Enemy>();
            foreach (var e in Enemies)
                if (!e.Dead && Vector3.Distance(from, e.Position) < range + Balance.Enemies[(int)e.Kind].Radius &&
                    !Blocked(from, e.Position)) list.Add(e);
            return list;
        }

        /// <summary>A tower's hit: damage, then whatever its core does. Weight is the tick length for beams.</summary>
        void Hit(Enemy e, Turret tower, float damage, Vector3 from, float weight = 1f, bool piercing = false, bool splash = true)
        {
            if (e.Dead) return;
            Core core = tower.Core;
            float potency = 1f + 0.5f * Count(Boost.Potency, core), duration = 1f + 0.5f * Count(Boost.Duration, core);
            bool grounded = e.Trait == Trait.Grounded;
            switch (core)
            {
                case Core.Kinetic:
                    if (!grounded) Shove(e, 0.25f * Count(Boost.Duration, core) * weight);
                    break;
                case Core.Incendiary:
                    if (e.Trait == Trait.Fireproof) break;
                    e.Burn = Mathf.Max(e.Burn, (weight < 1f ? damage / weight * 0.3f : damage * 0.4f) * potency);
                    e.BurnTime = 3f * duration;
                    break;
                case Core.Cryo:
                    if (e.Trait == Trait.Coldproof) break;
                    e.Chill = 2f * duration;
                    e.ChillStrength = Mathf.Min(0.7f, 0.35f * potency);
                    break;
                case Core.Shock:
                    if (!grounded && random.NextDouble() < 0.12f * potency * weight) e.Stun = Mathf.Max(e.Stun, 0.8f * duration);
                    break;
                case Core.Corrosive:
                    e.Exposed = 3f * duration;
                    break;
                case Core.Void:
                    if (!grounded) Shove(e, 0.45f * potency * duration * weight);
                    break;
                case Core.Photon:
                    e.Revealed = 3f * duration;
                    break;
                case Core.Salvage:
                    e.SalvageBonus = 0.35f * potency;
                    break;
            }
            DamageEnemy(e, damage, from, piercing, core);
            if (core != Core.Plasma || !splash) return;
            float radius = 2.5f * duration;
            for (int i = Enemies.Count - 1; i >= 0; i--)
            {
                var other = Enemies[i];
                if (other != e && !other.Dead && other.Trait != Trait.Fireproof && Vector3.Distance(other.Position, e.Position) < radius)
                    DamageEnemy(other, damage * 0.35f * potency, e.Position, false, core);
            }
        }

        static void Shove(Enemy e, float distance)
        {
            if (distance <= 0f || e.Ring >= 0 || e.Clamped != null) return;
            e.Position = Vector3.ClampMagnitude(e.Position + e.Position.normalized * distance, Balance.ShellRadius - 1f);
        }

        /// <summary>Two Arc Pylons that drift close enough form a live lightning fence.</summary>
        void StepFences(float dt)
        {
            for (int i = 0; i < Turrets.Count; i++)
                for (int j = i + 1; j < Turrets.Count; j++)
                {
                    Turret a = Turrets[i], b = Turrets[j];
                    if (a.Kind != TurretKind.Arc || b.Kind != TurretKind.Arc || a.Ring == b.Ring) continue;
                    if (a.Disabled || b.Disabled) continue;
                    Vector3 from = Position(a), to = Position(b);
                    if (Vector3.Distance(from, to) > 11f) continue;
                    Events.Add(new Fx(FxKind.Arc, from, to, (int)a.Core));
                    Line(from, (to - from).normalized, Vector3.Distance(from, to), 0.8f, 35f * Mathf.Min(Power(a), Power(b)) * dt, 1f, a, dt);
                }
        }

        /// <summary>Of the enemies in range, the one nearest the reactor; plates that would stop the shot come last.</summary>
        public Enemy Target(Vector3 from, float range, bool piercing = false, bool seesCloaked = false)
        {
            Enemy best = null;
            float bestScore = float.MaxValue;
            foreach (var e in Enemies)
            {
                if (e.Dead || (e.Cloaked && !seesCloaked) || Vector3.Distance(from, e.Position) >= range || Blocked(from, e.Position)) continue;
                bool plated = e.Shield && !piercing && Vector3.Dot((from - e.Position).normalized, -e.Position.normalized) > 0.35f;
                float score = e.Position.magnitude + (plated ? 100f : 0f);
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        /// <summary>The reactor blocks line of sight.</summary>
        public static bool Blocked(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float t = Mathf.Clamp01(Vector3.Dot(-from, d) / Mathf.Max(0.0001f, d.sqrMagnitude));
            return (from + d * t).magnitude < Balance.CoreRadius * 0.95f;
        }

        /// <summary>Hits everything along a segment, nearest first; each body passed through can soak up some of the shot.</summary>
        void Line(Vector3 from, Vector3 direction, float length, float width, float damage, float falloff, Turret tower, float weight = 1f)
        {
            var hits = new List<(float along, Enemy enemy)>();
            foreach (var e in Enemies)
            {
                float t = Vector3.Dot(e.Position - from, direction);
                if (e.Dead || t < 0f || t > length) continue;
                if (Vector3.Distance(from + direction * t, e.Position) < width + Balance.Enemies[(int)e.Kind].Radius)
                    hits.Add((t, e));
            }
            hits.Sort((a, b) => a.along.CompareTo(b.along));
            foreach (var (_, e) in hits)
            {
                Hit(e, tower, damage, from, weight, piercing: true);
                damage *= falloff;
            }
        }

        void Splash(Vector3 at, float radius, float damage)
        {
            Events.Add(new Fx(FxKind.Burst, at));
            for (int i = Enemies.Count - 1; i >= 0; i--)
                if (Vector3.Distance(Enemies[i].Position, at) < radius) DamageEnemy(Enemies[i], damage, at);
        }

        void Chain(Vector3 from, Enemy first, int links, float damage, bool stun, Turret tower)
        {
            var hit = new HashSet<Enemy>();
            var current = first;
            Vector3 origin = from;
            for (int i = 0; i < links && current != null; i++)
            {
                Events.Add(new Fx(FxKind.Arc, origin, current.Position, (int)tower.Core));
                hit.Add(current);
                if (stun && current.Trait != Trait.Grounded) current.Stun = 1f;
                Hit(current, tower, damage, origin);
                origin = current.Position;
                Enemy next = null;
                float best = 6f;
                foreach (var e in Enemies)
                {
                    float d = Vector3.Distance(origin, e.Position);
                    if (!e.Dead && !hit.Contains(e) && d < best) { best = d; next = e; }
                }
                current = next;
            }
        }

        // ---------------------------------------------------------------- shots

        public void FireBolt(Vector3 from, Vector3 direction, float damage)
        {
            Projectiles.Add(new Projectile { Position = from, Velocity = direction.normalized * 35f, Damage = damage * Balance.PlayerScale(Wave) * (1f + 0.3f * Count(Boost.Blaster)), Life = 1.6f });
            Events.Add(new Fx(FxKind.Bolt, from, from + direction));
        }

        void StepProjectiles(float dt)
        {
            for (int i = Projectiles.Count - 1; i >= 0; i--)
            {
                var p = Projectiles[i];
                Vector3 previous = p.Position;
                if (p.Hostile && p.Target != null && Sockets[p.Target.Socket].Turret == p.Target) // shells track their turret
                    p.Velocity = (Position(p.Target) - p.Position).normalized * p.Velocity.magnitude;
                if (p.Homing != null && !p.Homing.Dead)
                    p.Velocity = Vector3.Lerp(p.Velocity, (p.Homing.Position - p.Position).normalized * 18f, 1f - Mathf.Exp(-6f * dt));
                p.Position += p.Velocity * dt;
                p.Life -= dt;
                if (p.Blast > 0f) // mortar shells burst on arrival, whatever is there
                {
                    if (p.Life > 0f) continue;
                    Events.Add(new Fx(FxKind.Burst, p.Position, p.Position, (int)p.Source.Core));
                    foreach (var caught in InRange(p.Position, p.Blast)) Hit(caught, p.Source, p.Damage, p.Position);
                    Projectiles.RemoveAt(i);
                    continue;
                }
                bool gone = p.Life <= 0f || p.Position.magnitude > Balance.ShellRadius;
                if (!gone && p.Hostile)
                {
                    foreach (var t in Turrets)
                    {
                        if (t.Kind != TurretKind.Aegis || t.Disabled ||
                            Vector3.Distance(Position(t), p.Position) > Reach(t)) continue;
                        Events.Add(new Fx(FxKind.Burst, p.Position));
                        if (t.Overdrive > 0f) { p.Velocity = -p.Velocity; p.Hostile = false; p.Target = null; p.Source = t; p.Damage = 60f * Power(t) * Balance.PlayerScale(Wave); p.Life = 4f; }
                        else { DamageTurret(t, p.Damage * 0.3f); gone = true; }
                        break;
                    }
                    if (!gone && p.Hostile)
                    {
                        Turret hit = null;
                        foreach (var t in Turrets)
                            if (Vector3.Distance(Position(t), p.Position) < 0.8f) { hit = t; break; }
                        if (hit != null) { DamageTurret(hit, p.Damage); gone = true; }
                    }
                    if (!gone && p.Hostile && p.Position.magnitude < Balance.CoreRadius + 0.3f)
                    {
                        DamageReactor(p.Damage);
                        gone = true;
                    }
                }
                else if (!gone)
                {
                    Vector3 segment = p.Position - previous;
                    foreach (var e in Enemies)
                    {
                        if (e.Dead) continue;
                        float t = Mathf.Clamp01(Vector3.Dot(e.Position - previous, segment) / Mathf.Max(0.0001f, segment.sqrMagnitude));
                        if (Vector3.Distance(previous + segment * t, e.Position) > Balance.Enemies[(int)e.Kind].Radius + 0.15f) continue;
                        if (p.Source == null) DamageEnemy(e, p.Damage, previous);
                        else
                        {
                            Hit(e, p.Source, p.Damage, previous);
                            if (p.Source.Kind == TurretKind.Aegis && Count(Boost.Signature, TurretKind.Aegis) > 0)
                                foreach (var caught in InRange(p.Position, 3f)) Hit(caught, p.Source, p.Damage * 0.5f, p.Position, splash: false);
                        }
                        Events.Add(new Fx(FxKind.Burst, p.Position));
                        gone = true;
                        break;
                    }
                    if (!gone && p.Position.magnitude < Balance.CoreRadius) gone = true;
                }
                if (gone) Projectiles.RemoveAt(i);
            }
        }

        /// <summary>A thrown, live Energy Cell: overdrives a turret, mends the reactor or cracks armour. True when used up.</summary>
        public bool CellImpact(Vector3 position, Vector3 velocity)
        {
            if (velocity.magnitude < 2f) return false;
            foreach (var t in Turrets)
                if (Vector3.Distance(position, Position(t)) < 1.3f) { OverchargeTurret(t); return true; }
            if (position.magnitude < Balance.CoreRadius + 0.6f)
            {
                RestoreReactor(60f);
                Events.Add(new Fx(FxKind.Deploy, position));
                return true;
            }
            foreach (var e in Enemies)
            {
                if (e.Dead || Vector3.Distance(position, e.Position) > Balance.Enemies[(int)e.Kind].Radius + 0.5f) continue;
                e.Shield = false;
                e.Stun = 2.5f;
                float punch = Balance.PlayerScale(Wave) * (1f + 0.3f * Count(Boost.Cells));
                DamageEnemy(e, 80f * punch, position, piercing: true);
                Splash(position, 4f, 40f * punch);
                return true;
            }
            return false;
        }
    }
}
