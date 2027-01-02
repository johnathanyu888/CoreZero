using System.Collections.Generic;
using UnityEngine;

namespace CoreZero
{
    public partial class Sim
    {
        // ---------------------------------------------------------------- enemies

        void StepEnemies(float dt, Vector3 player)
        {
            foreach (var e in Enemies) e.Guarded = false;
            foreach (var w in Enemies)
            {
                if (w.Dead || w.Kind != EnemyKind.Warden) continue;
                foreach (var e in Enemies)
                    if (e != w && !e.Dead && Vector3.Distance(e.Position, w.Position) < 8f) e.Guarded = true;
            }
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                if (e.Dead) continue;
                Afflictions(e, dt);
                if (e.Dead) continue;
                e.Remaining = Flow.Distance(e.Position);
                e.Age += dt;
                if (e.Kind == EnemyKind.Boss) { Command(e, dt, player); continue; }
                if (e.Parent != null) { e.Facing = e.Parent.Facing; e.Position = e.Parent.Position + Quaternion.LookRotation(e.Facing) * e.Mount; continue; }
                if (e.Held) continue; // the hand moves it
                if (e.Stun > 0f)
                {
                    e.Stun -= dt;
                    e.Flung = Mathf.Max(0f, e.Flung - dt);
                    e.Position += e.Velocity * dt;
                    Vector3 went = e.Position;
                    Collide(e);
                    if (e.Flung > 0f) Crash(e, (e.Position - went).sqrMagnitude > 1e-6f);
                    continue;
                }
                e.Flung = 0f;
                e.Timer -= dt;
                var stats = EnemyRegistry.Of(e.Kind);
                if (e.Kind == EnemyKind.Dart) // jinks across its own path, hard to lead
                    e.Position += Vector3.Cross(e.Facing, Vector3.up).normalized * Mathf.Sin(Time * 6f + e.Id) * 6f * dt;
                if (e.Kind == EnemyKind.Bruiser && (e.Fuse > 0f || e.Position.magnitude < 26f))
                {
                    if (e.Fuse <= 0f) Events.Add(new Fx(FxKind.Alarm, e.Position));
                    e.Fuse += dt;
                }
                if (e.Kind == EnemyKind.Disruptor) Jam(e);
                if (e.Kind == EnemyKind.Mender) Mend(e, dt);
                if (EnemyRegistry.Of(e.Kind).Ranged) Shell(e, stats, dt);
                else Raid(e, stats, dt);
                if (e.Turned > 0f) { e.Turned -= dt; e.Facing = -e.Facing; } // a hand has hold of its shield
                Collide(e);
            }
        }

        /// <summary>Burning, regeneration, shield recharge and timed effects.</summary>
        void Afflictions(Enemy e, float dt)
        {
            e.Chill = Mathf.Max(0f, e.Chill - dt);
            e.Exposed = Mathf.Max(0f, e.Exposed - dt);
            e.Revealed = Mathf.Max(0f, e.Revealed - dt);
            e.Stasis = Mathf.Max(0f, e.Stasis - dt);
            if (e.Stasis <= 0f) e.Dragged = Mathf.Max(0f, e.Dragged - dt);
            e.Jolt = Mathf.Max(0f, e.Jolt - dt);
            e.Combo = Mathf.Max(0f, e.Combo - dt);
            e.BarrierDelay -= dt;
            if (e.Trait == Trait.Shielded && e.BarrierDelay <= 0f)
                e.Barrier = Mathf.Min(e.MaxHealth * 0.6f, e.Barrier + e.MaxHealth * 0.2f * dt);
            if (e.BurnTime > 0f)
            {
                e.BurnTime -= dt;
                if (Fixed(e)) DamageEnemy(e, e.Burn * dt, e.Position);
                else e.Health -= e.Burn * dt;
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

        /// <summary>Follow the path until the reactor is in range and in sight, then stand off and fire.</summary>
        void Shell(Enemy e, EnemyDef stats, float dt)
        {
            var attack = EnemyRegistry.Of(e.Kind);
            bool carrierEmpty = e.Kind == EnemyKind.Carrier && e.Launched >= 8;
            bool dry = e.Kind == EnemyKind.Artillery && e.Launched >= 8; // out of bombs: it comes to ram
            if (carrierEmpty || dry || e.Position.magnitude > attack.Range || Walled(e.Position, Vector3.zero))
            {
                Follow(e, stats, dt);
                return;
            }
            Drift(e, dt);
            e.Facing = -e.Position.normalized;
            if (e.Timer > 0f) return;
            e.Timer = attack.Interval;
            if (e.Kind == EnemyKind.Carrier)
            {
                e.Launched++;
                Spawn(EnemyKind.Swarmer, e.Position + e.Facing * 3f);
                return;
            }
            if (e.Kind == EnemyKind.Artillery)
            {
                e.Launched++;
                Lob(e, attack.Damage);
                return;
            }
            Projectiles.Add(new Projectile
            { Position = e.Position, Velocity = e.Facing * 21f, Damage = attack.Damage, Life = 6f, Hostile = true });
        }

        /// <summary>Go for a weapon or shield within notice; otherwise follow the path and spend itself on the reactor.</summary>
        void Raid(Enemy e, EnemyDef stats, float dt)
        {
            var attack = EnemyRegistry.Of(e.Kind);
            if (e.Clamped != null)
            {
                e.Position = e.Clamped.Position + e.Clamped.Up * 0.5f;
                e.Velocity = Vector3.zero;
                DamageTurret(e.Clamped, attack.Damage * dt);
                return;
            }

            Turret turret = null;
            Shield shield = null;
            bool sapper = e.Kind == EnemyKind.Leech && e.Age < 60f; // it wants a weapon, and only settles for the reactor in the end
            bool lost = sapper && e.Position.magnitude < 16f;         // none in sight on the way in: straight for the nearest
            float best = sapper ? 150f : attack.Range;
            foreach (var t in Turrets)
            {
                float d = Vector3.Distance(t.Position, e.Position) + (sapper && t.Leeches > 0 ? 35f : 0f);
                if (d < best && (lost || !Walled(e.Position, t.Position))) { best = d; turret = t; }
            }
            foreach (var s in Shields)
            {
                float d = s.Box.Distance(e.Position, out _);
                if (d < best && d < 5f) { best = d; shield = s; turret = null; }
            }

            float radius = e.Radius;
            if (turret != null)
            {
                Steer(e, turret.Position, stats.Speed, dt);
                if (Vector3.Distance(e.Position, turret.Position) >= radius + 0.8f) return;
                if (e.Kind == EnemyKind.Leech)
                {
                    e.Clamped = turret;
                    turret.Leeches++;
                    Events.Add(new Fx(FxKind.Alarm, turret.Position));
                }
                else if (e.Kind == EnemyKind.Bomber) { DamageTurret(turret, 70f); Kill(e, false); }
                else DamageTurret(turret, attack.Damage * dt);
            }
            else if (shield != null)
            {
                float gap = shield.Box.Distance(e.Position, out var normal);
                if (gap > radius + 0.4f) Steer(e, e.Position - normal * gap, stats.Speed, dt);
                else if (e.Kind == EnemyKind.Bomber) { DamageShield(shield, 140f); Kill(e, false); }
                else { Drift(e, dt); DamageShield(shield, Mathf.Max(attack.Damage, 6f) * dt); }
            }
            else Follow(e, stats, dt);
        }

        /// <summary>Along the flow field; arriving costs the reactor.</summary>
        void Follow(Enemy e, EnemyDef stats, float dt)
        {
            Vector3 goal = Flow.Next(e.Position);
            if (e.Kind == EnemyKind.Dart) // flanks along the floor or the roof, and closes in at the end
            {
                var lane = new Vector3(goal.x, Mathf.Lerp(goal.y, e.Lane, Mathf.Clamp01((e.Position.magnitude - 16f) / 10f)), goal.z);
                if (Flow.Clear(e.Position, lane)) goal = lane; // else round the obstacle with the rest
            }
            Steer(e, goal, stats.Speed * (e.Fuse > 0f ? 2f : 1f), dt);
            if (e.Position.magnitude >= Balance.CoreRadius + 1.2f) return;
            DamageReactor(EnemyRegistry.Of(e.Kind).Impact);
            if (e.Kind == EnemyKind.Bruiser) ChainBlast(e);
            Kill(e, false);
        }

        /// <summary>An EMP pulse silences weapons near the disruptor.</summary>
        void Jam(Enemy e)
        {
            if (e.Timer > 0f) return;
            e.Timer = 6f;
            Events.Add(new Fx(FxKind.Burst, e.Position));
            foreach (var t in Turrets)
                if (Vector3.Distance(t.Position, e.Position) < 10f) t.Silenced = 3f;
        }

        void Mend(Enemy e, float dt)
        {
            foreach (var other in Enemies)
                if (other != e && !other.Dead && other.Kind != EnemyKind.Mender && Vector3.Distance(other.Position, e.Position) < 10f)
                    other.Health = Mathf.Min(other.MaxHealth, other.Health + 12f * Balance.HealthScale(Wave) * dt);
        }

        /// <summary>Keep bodies out of blocks and inside the arena.</summary>
        void Collide(Enemy e)
        {
            if (e.Clamped != null || Fixed(e)) return;
            float radius = Mathf.Min(1.2f, e.Radius);
            foreach (var box in Layout.Obstacles) Push(e, box, radius);
            foreach (var shield in Shields) Push(e, shield.Box, radius);
            e.Position = Layout.Clamp(e.Position, radius);
        }

        static void Push(Enemy e, Box box, float radius)
        {
            float gap = box.Distance(e.Position, out var normal);
            if (gap < radius) e.Position += normal * (radius - gap);
        }

        /// <summary>Seek the goal, keeping apart from flock mates.</summary>
        void Steer(Enemy e, Vector3 goal, float speed, float dt)
        {
            float radius = e.Radius;
            Vector3 desired = (goal - e.Position).normalized;
            foreach (var other in Enemies)
            {
                if (other == e || other.Dead) continue;
                Vector3 apart = e.Position - other.Position;
                float want = radius + other.Radius + 0.2f;
                float d = apart.magnitude;
                if (d < want && d > 0.001f) desired += apart / d * (want - d) * 0.6f;
            }
            if (e.Position.z > Layout.Engage) speed = Mathf.Max(speed * Layout.Inbound, 24f);
            if (e.Trait == Trait.Swift) speed *= 1.5f;
            if (e.Chill > 0f) speed *= 1f - e.ChillStrength;
            if (e.Stasis > 0f) speed *= e.Trait == Trait.Coldproof ? 0.7f : 0.45f;
            foreach (var t in Turrets)
                if (t.Kind == TurretKind.Siphon && !t.Disabled && Vector3.Distance(t.Position, e.Position) < Reach(t))
                {
                    float slow = (t.Overdrive > 0f ? 0.7f : 0.5f) + 0.1f * Count(Boost.Signature, t);
                    speed *= 1f - Mathf.Min(0.85f, e.Trait == Trait.Coldproof ? slow * 0.5f : slow);
                    break;
                }
            e.Velocity = Vector3.Lerp(e.Velocity, desired.normalized * speed, 1f - Mathf.Exp(-4f * dt));
            e.Position += e.Velocity * dt;
            if (e.Velocity.sqrMagnitude > 0.05f) e.Facing = e.Velocity.normalized;
        }

        public void DamageTurret(Turret turret, float amount)
        {
            turret.Health -= amount * Run.Harm;
            if (turret.Health > 0f || !Turrets.Contains(turret)) return;
            Remove(turret);
        }

        void Remove(Turret turret)
        {
            foreach (var e in Enemies) if (e.Clamped == turret) e.Clamped = null;
            turret.Leeches = 0;
            Events.Add(new Fx(FxKind.Burst, turret.Position));
            Mines.RemoveAll(m => m.Owner == turret);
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
                float tick = dt * Pace; // the overclock hurries everything but a weapon's own timers
                t.Cooldown -= tick;
                if (t.Disabled) continue;
                var stats = TurretRegistry.Of(t.Kind);
                float reach = Reach(t), damage = stats.Damage * Power(t);
                float speed = 1f + 0.2f * Count(Boost.Rate, t);
                int signature = Count(Boost.Signature, t);
                bool hot = t.Overdrive > 0f;
                Vector3 muzzle = t.Position;

                if (t.Kind == TurretKind.Aegis || t.Kind == TurretKind.Siphon || t.Kind == TurretKind.Stasis)
                {
                    // For these three the rate upgrade is self-repair.
                    RepairTurret(t, 4f * Count(Boost.Rate, t) * dt);
                    speed = 1f;
                }

                switch (t.Kind)
                {
                    case TurretKind.Siphon: // always tethering; overdriven it reels the small ones in
                        foreach (var e in InRange(muzzle, reach))
                        {
                            if (hot && (e.Kind == EnemyKind.Swarmer || e.Kind == EnemyKind.Leech) && e.Trait != Trait.Grounded)
                                e.Position = Vector3.MoveTowards(e.Position, muzzle, 3.5f * tick);
                            Hit(e, t, damage * (hot ? 7f : 1f) * tick, muzzle, tick);
                        }
                        break;
                    case TurretKind.Stasis:
                        Well(t, muzzle, reach, damage, signature, hot, tick);
                        break;
                    case TurretKind.Repair:
                        StepNanites(t, muzzle, reach, damage * speed * (hot ? 2f : 1f), signature, tick);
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
                            if (e.Trait != Trait.Grounded && !Fixed(e)) e.Position += (e.Position - muzzle).normalized * 1.4f * signature;
                            Hit(e, t, damage, muzzle);
                        }
                        break;
                    }
                    case TurretKind.Mine:
                        if (t.Cooldown > 0f || MineCount(t) >= 6 + 2 * signature) break;
                        t.Cooldown = stats.Interval / speed * (hot ? 0.3f : 1f);
                        // Thrown outward, where trouble comes from, and left drifting.
                        var toss = t.Up * 2f + new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f));
                        // With anyone within twice its reach, it throws at them instead.
                        var prey = Target(muzzle, reach * 2f, piercing: true);
                        if (prey != null) toss = (prey.Position - muzzle).normalized * 6f + toss * 0.1f;
                        Mines.Add(new Mine { Position = muzzle, Velocity = toss.normalized * reach * 0.8f, Owner = t });
                        break;
                    case TurretKind.Drone:
                        StepDrones(t, muzzle, reach, damage, speed, signature, hot, tick);
                        break;
                    default:
                        Aimed(t, stats, muzzle, reach, damage, speed, signature, hot, tick);
                        break;
                }
            }
            StepFences(dt * Pace);
        }

        /// <summary>Frames that pick one target and shoot at it.</summary>
        void Aimed(Turret t, TurretDef stats, Vector3 muzzle, float reach, float damage, float speed, int signature, bool hot, float dt)
        {
            var target = Target(muzzle, reach, t.Kind == TurretKind.Rail, t.Core == Core.Photon, t.Priority);
            if (target != null && !t.Tracking) Events.Add(new Fx(FxKind.Lock, t.Position));
            t.Tracking = target != null;
            if (target == null)
            {
                t.Ramp = t.Kind == TurretKind.Repeater ? Mathf.Max(0f, t.Ramp - dt) : 0f;
                return;
            }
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
                if (!Has(Augment.Ricochet)) return;
                Enemy second = null;
                float near = 12f;
                foreach (var e in InRange(target.Position, near))
                {
                    float d = Vector3.Distance(e.Position, target.Position);
                    if (e != target && !Sealed(e) && d < near) { near = d; second = e; }
                }
                if (second == null) return;
                Events.Add(new Fx(FxKind.Beam, target.Position, second.Position, core));
                Hit(second, t, tick * 0.6f, target.Position, dt);
                return;
            }
            if (t.Kind == TurretKind.Rail && hot)
            {
                // Continuous sweeping beam.
                Line(muzzle, t.Aim, reach, 1f, 60f * Power(t) * dt, falloff, t, dt);
                Events.Add(new Fx(FxKind.Beam, muzzle, muzzle + t.Aim * reach, core));
                return;
            }
            if (t.Cooldown > 0f) return;
            float interval = stats.Interval / speed;
            if (t.Kind == TurretKind.Repeater)
            {
                if (hot) interval *= 0.5f;
                if (Has(Boost.SpinUp))
                {
                    t.Ramp = Mathf.Min(1f, t.Ramp + interval / 4f);
                    interval /= 1f + 0.6f * t.Ramp;
                }
            }
            t.Cooldown = interval;
            t.Shots++;

            switch (t.Kind)
            {
                case TurretKind.Repeater:
                    Events.Add(new Fx(FxKind.Tracer, muzzle, target.Position, core));
                    Hit(target, t, damage, muzzle);
                    if (hot) Splash(target.Position, 4f, damage * 0.7f);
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
                    Chain(muzzle, target, (hot ? 8 : 4) + 2 * signature, damage, hot, t);
                    break;
                case TurretKind.Rail:
                    Events.Add(new Fx(FxKind.Beam, muzzle, muzzle + t.Aim * reach, core));
                    Line(muzzle, t.Aim, reach, 0.5f, damage, falloff, t);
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
                    const float shell = 30f;
                    Vector3 lead = target.Position + target.Velocity * (Vector3.Distance(muzzle, target.Position) / shell);
                    Projectiles.Add(new Projectile
                    {
                        Position = muzzle, Velocity = (lead - muzzle).normalized * shell, Damage = damage * (hot ? 1.6f : 1f),
                        Life = Vector3.Distance(muzzle, lead) / shell, Blast = 4.8f * (1f + 0.4f * signature), Source = t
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
                        var fan = Quaternion.AngleAxis((i - (salvo - 1) * 0.5f) * 18f, t.Up) * t.Aim;
                        Projectiles.Add(new Projectile
                        { Position = muzzle, Velocity = fan * 24f, Damage = damage, Life = 4f, Homing = quarry, Source = t });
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
            targets.Sort((a, b) => a.Remaining.CompareTo(b.Remaining));
            bool fire = t.Cooldown <= 0f;
            if (fire) t.Cooldown = TurretRegistry.Of(t.Kind).Interval / speed;
            for (int i = 0; i < t.Drones.Count; i++)
            {
                Enemy target = targets.Count > 0 ? targets[i % targets.Count] : null;
                Vector3 station = target != null
                    ? target.Position + Quaternion.Euler(0f, i * 90f + Time * 90f, 0f) * Vector3.forward * 2.2f
                    : muzzle + Quaternion.Euler(0f, i * 360f / wing + Time * 60f, 0f) * Vector3.forward * 1.4f;
                t.Drones[i] = Vector3.MoveTowards(t.Drones[i], station, 25f * dt);
                if (!fire || target == null || Vector3.Distance(t.Drones[i], target.Position) > 5f) continue;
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
                if (near != null) m.Velocity = Vector3.Lerp(m.Velocity, (near.Position - m.Position).normalized * 11f, 1f - Mathf.Exp(-3f * dt));
                m.Position += m.Velocity * dt;
                foreach (var e in Enemies)
                {
                    if (e.Dead || Vector3.Distance(e.Position, m.Position) > 3.2f + e.Radius) continue;
                    Mines.RemoveAt(i);
                    Events.Add(new Fx(FxKind.Burst, m.Position, m.Position, (int)m.Owner.Core));
                    foreach (var caught in InRange(m.Position, 4f))
                        Hit(caught, m.Owner, TurretRegistry.Of(TurretKind.Mine).Damage * Power(m.Owner), m.Position);
                    break;
                }
            }
        }

        List<Enemy> InRange(Vector3 from, float range)
        {
            var list = new List<Enemy>();
            foreach (var e in Enemies)
                if (!e.Dead && Vector3.Distance(from, e.Position) < range + e.Radius &&
                    !Walled(from, e.Position)) list.Add(e);
            return list;
        }

        /// <summary>A tower's hit: damage, then whatever its core does. Weight is the tick length for beams.</summary>
        void Hit(Enemy e, Turret tower, float damage, Vector3 from, float weight = 1f, bool piercing = false, bool splash = true)
        {
            if (e.Dead || Sealed(e)) return;
            damage = Combine(e, Nature(tower), damage);
            if (e.Dead) return;
            Core core = tower.Core;
            float potency = 1f + 0.5f * Count(Boost.Potency, tower), duration = 1f + 0.5f * Count(Boost.Duration, tower);
            bool grounded = e.Trait == Trait.Grounded;
            if (!grounded && (core == Core.Shock || tower.Kind == TurretKind.Arc)) e.Jolt = 2f;
            switch (core)
            {
                case Core.Kinetic:
                    if (!grounded) Shove(e, 0.25f * Count(Boost.Duration, tower) * weight);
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
                    e.Mend = 2f * Count(Boost.Duration, tower);
                    break;
            }
            DamageEnemy(e, damage, from, piercing, core, tower);
            if (core != Core.Plasma || !splash) return;
            float radius = 4f * duration;
            for (int i = Enemies.Count - 1; i >= 0; i--)
            {
                var other = Enemies[i];
                if (other != e && !other.Dead && other.Trait != Trait.Fireproof && Vector3.Distance(other.Position, e.Position) < radius)
                    DamageEnemy(other, damage * 0.35f * potency, e.Position, false, core, tower);
            }
        }

        /// <summary>Back along the way it came.</summary>
        void Shove(Enemy e, float distance)
        {
            if (distance <= 0f || e.Clamped != null || Fixed(e)) return;
            e.Position -= e.Facing * distance;
            Collide(e);
        }

        /// <summary>Two Arc Pylons mounted close enough form a live lightning fence.</summary>
        void StepFences(float dt)
        {
            for (int i = 0; i < Turrets.Count; i++)
                for (int j = i + 1; j < Turrets.Count; j++)
                {
                    Turret a = Turrets[i], b = Turrets[j];
                    if (a.Kind != TurretKind.Arc || b.Kind != TurretKind.Arc) continue;
                    if (a.Disabled || b.Disabled) continue;
                    Vector3 from = a.Position, to = b.Position;
                    if (Vector3.Distance(from, to) > 21f || Walled(from, to)) continue;
                    Events.Add(new Fx(FxKind.Arc, from, to, (int)a.Core));
                    Line(from, (to - from).normalized, Vector3.Distance(from, to), 0.8f, 35f * Mathf.Min(Power(a), Power(b)) * dt, 1f, a, dt);
                }
        }

        /// <summary>The enemy this priority picks; plates that would stop the shot come last.</summary>
        public Enemy Target(Vector3 from, float range, bool piercing = false, bool seesCloaked = false, Priority priority = Priority.First)
        {
            Enemy best = null;
            float bestScore = float.MaxValue;
            foreach (var e in Enemies)
            {
                if (e.Dead || (e.Cloaked && !seesCloaked) || Sealed(e)) continue;
                float distance = Vector3.Distance(from, e.Position);
                if (distance >= range) continue;
                float score = priority == Priority.First ? e.Remaining : priority == Priority.Last ? -e.Remaining :
                    priority == Priority.Strongest ? -e.Health : distance;
                if (e.Shield && !piercing && Vector3.Dot((from - e.Position).normalized, e.Facing) > 0.35f || !piercing && Screen(from, e.Position, e) != null) score += 1e6f;
                if (score < bestScore && !Walled(from, e.Position)) { bestScore = score; best = e; }
            }
            return best;
        }

        /// <summary>The reactor and the obstacles block line of sight. Your own nanoshields let shots through.</summary>
        public static bool Walled(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float t = Mathf.Clamp01(Vector3.Dot(-from, d) / Mathf.Max(0.0001f, d.sqrMagnitude));
            // A point already at the reactor is aiming at it, not through it.
            if (to.magnitude > Balance.CoreRadius && (from + d * t).magnitude < Balance.CoreRadius * 0.95f) return true;
            float near = Mathf.Min(from.z, to.z), far = Mathf.Max(from.z, to.z);
            foreach (var box in Layout.Obstacles)
                if (box.Center.z + box.Half.z >= near && box.Center.z - box.Half.z <= far && box.Crosses(from, to)) return true;
            return false;
        }

        /// <summary>Hits everything along a segment, nearest first; each body passed through can soak up some of the shot.</summary>
        void Line(Vector3 from, Vector3 direction, float length, float width, float damage, float falloff, Turret tower, float weight = 1f)
        {
            var hits = new List<(float along, Enemy enemy)>();
            foreach (var e in Enemies)
            {
                float t = Vector3.Dot(e.Position - from, direction);
                if (e.Dead || t < 0f || t > length) continue;
                if (Vector3.Distance(from + direction * t, e.Position) < width + e.Radius)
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
                float best = 10.5f;
                foreach (var e in Enemies)
                {
                    float d = Vector3.Distance(origin, e.Position);
                    if (!e.Dead && !hit.Contains(e) && d < best) { best = d; next = e; }
                }
                if (next == null && Relay(ref origin, hit, out next)) Events.Add(new Fx(FxKind.Arc, current.Position, origin, (int)tower.Core));
                current = next;
            }
        }

        /// <summary>Nobody left within a jump: go by way of a relay prism, which throws the arc further.</summary>
        bool Relay(ref Vector3 origin, HashSet<Enemy> hit, out Enemy next)
        {
            next = null;
            Vector3 from = origin;
            float best = RelayThrow;
            foreach (var prism in Relays)
            {
                if (Vector3.Distance(from, prism) > RelayReach || Walled(from, prism)) continue;
                foreach (var e in Enemies)
                {
                    float d = Vector3.Distance(prism, e.Position);
                    if (e.Dead || hit.Contains(e) || d >= best) continue;
                    best = d;
                    next = e;
                    origin = prism;
                }
            }
            return next != null;
        }

        public const float RelayReach = 12f, RelayThrow = 18f;

        // ---------------------------------------------------------------- shots

        void StepProjectiles(float dt)
        {
            for (int i = Projectiles.Count - 1; i >= 0; i--)
            {
                var p = Projectiles[i];
                if (p.Held) continue;
                Vector3 previous = p.Position;
                if (p.Homing != null && !p.Homing.Dead)
                    p.Velocity = Vector3.Lerp(p.Velocity, (p.Homing.Position - p.Position).normalized * 32f, 1f - Mathf.Exp(-6f * dt));
                p.Velocity += p.Lob * dt;
                p.Position += p.Velocity * dt;
                p.Life -= dt;
                if (p.Cut != null)
                {
                    if (Sweep(p, previous)) Projectiles.RemoveAt(i);
                    continue;
                }
                if (p.Blast > 0f) // flak bursts beside the first body it passes, or where it was aimed
                {
                    if (p.Life > 0f && !Near(p.Position, 1.6f)) continue;
                    Events.Add(new Fx(FxKind.Burst, p.Position, p.Position, p.Source != null ? (int)p.Source.Core : -1));
                    foreach (var caught in InRange(p.Position, p.Blast))
                        if (p.Source != null) Hit(caught, p.Source, p.Damage, p.Position);
                        else DamageEnemy(caught, p.Damage, p.Position, strike: Strike.Blast); // a bomb sent back
                    Projectiles.RemoveAt(i);
                    continue;
                }
                bool gone = p.Life <= 0f || !Layout.Inside(p.Position);
                if (!gone && p.Hostile)
                {
                    foreach (var t in Turrets)
                    {
                        if (t.Kind != TurretKind.Aegis || t.Disabled || Vector3.Distance(t.Position, p.Position) > Reach(t)) continue;
                        Events.Add(new Fx(FxKind.Burst, p.Position));
                        if (t.Overdrive > 0f) { p.Velocity = -p.Velocity; p.Hostile = false; p.Source = t; p.Damage = 60f * Power(t) * Balance.PlayerScale(Wave); p.Life = 4f; }
                        else { DamageTurret(t, p.Damage * 0.3f); gone = true; } // the dome soaks what it catches
                        break;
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
                    if (Intercept(previous, p.Position, p.Damage, p.Source == null)) { Projectiles.RemoveAt(i); continue; }
                    // A field stops a shot in the air, unless it is light itself or made to break shields.
                    var bearer = p.Source != null && p.Source.Core == Core.Photon ? null : Screen(previous, p.Position);
                    if (bearer != null)
                    {
                        if (p.Breaker) { bearer.Field = 0f; WearField(bearer, 1f); }
                        else DamageEnemy(bearer, p.Damage, previous, strike: p.Strike);
                        if (p.Source == null) Events.Add(new Fx(FxKind.Hit, p.Position));
                        Projectiles.RemoveAt(i);
                        continue;
                    }
                    foreach (var e in Enemies)
                    {
                        if (e.Dead) continue;
                        float t = Mathf.Clamp01(Vector3.Dot(e.Position - previous, segment) / Mathf.Max(0.0001f, segment.sqrMagnitude));
                        if (Vector3.Distance(previous + segment * t, e.Position) > e.Radius + 0.15f) continue;
                        if (p.Breaker) { e.Shield = false; e.Barrier = 0f; e.BarrierDelay = 3f; }
                        if (p.Source == null) { DamageEnemy(e, p.Damage, previous, strike: p.Strike); Events.Add(new Fx(FxKind.Hit, p.Position)); }
                        else
                        {
                            Hit(e, p.Source, p.Damage, previous);
                            if (p.Source.Kind == TurretKind.Aegis && Count(Boost.Signature, p.Source) > 0)
                                foreach (var caught in InRange(p.Position, 4.8f)) Hit(caught, p.Source, p.Damage * 0.5f, p.Position, splash: false);
                        }
                        Events.Add(new Fx(FxKind.Burst, p.Position));
                        gone = true;
                        break;
                    }
                    if (!gone)
                        foreach (var box in Layout.Obstacles)
                            if (box.Crosses(previous, p.Position)) { gone = true; break; }
                }
                if (gone) Projectiles.RemoveAt(i);
            }
        }

        /// <summary>A thrown, live Energy Cell: overdrives a turret, mends the reactor or cracks armour. True when used up.</summary>
        public bool CellImpact(Vector3 position, Vector3 velocity)
        {
            if (velocity.magnitude < 2f) return false;
            foreach (var t in Turrets)
                if (Vector3.Distance(position, t.Position) < 1.3f) { OverchargeTurret(t); return true; }
            if (position.magnitude < Balance.CoreRadius + 0.6f)
            {
                RestoreReactor(60f);
                Events.Add(new Fx(FxKind.Deploy, position));
                return true;
            }
            foreach (var e in Enemies)
            {
                if (e.Dead || Vector3.Distance(position, e.Position) > e.Radius + 0.5f) continue;
                e.Shield = false;
                e.Stun = 2.5f;
                float punch = Balance.PlayerScale(Wave) * (1f + 0.3f * Count(Boost.Cells));
                DamageEnemy(e, 80f * punch, position, piercing: true);
                Splash(position, 6f, 40f * punch);
                return true;
            }
            return false;
        }
    }
}
