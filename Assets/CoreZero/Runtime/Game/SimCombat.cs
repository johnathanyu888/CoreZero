using System.Collections.Generic;
using UnityEngine;

namespace CoreZero
{
    public partial class Sim
    {
        // ---------------------------------------------------------------- enemies

        void StepEnemies(float dt)
        {
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                if (e.Dead) continue;
                if (e.Stun > 0f) { e.Stun -= dt; e.Position += e.Velocity * dt; continue; }
                e.Timer -= dt;
                var stats = Balance.Enemies[(int)e.Kind];
                switch (e.Kind)
                {
                    case EnemyKind.Swarmer:
                        Steer(e, Vector3.zero, stats.Speed, dt);
                        if (e.Position.magnitude < Balance.CoreRadius + 0.8f)
                        {
                            DamageReactor(18f);
                            Kill(e, false);
                        }
                        break;
                    case EnemyKind.Leech:
                        StepLeech(e, stats, dt);
                        break;
                    case EnemyKind.Breacher:
                        if (e.Position.magnitude > 13f) Steer(e, Vector3.zero, stats.Speed, dt);
                        else
                        {
                            e.Velocity = ZeroG.Damp(e.Velocity, 3f, dt);
                            e.Position += e.Velocity * dt;
                            if (e.Timer <= 0f) FireAt(e);
                        }
                        break;
                    case EnemyKind.Disruptor:
                        StepDisruptor(e, stats, dt);
                        break;
                    case EnemyKind.Hijacker:
                        StepHijacker(e, stats, dt);
                        break;
                }
            }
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
            Turret target = null;
            float best = float.MaxValue;
            foreach (var t in Turrets)
            {
                float d = (Position(t) - e.Position).sqrMagnitude;
                if (d < best) { best = d; target = t; }
            }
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
            foreach (var t in Turrets)
                if (t.Kind == TurretKind.Siphon && !t.Disabled &&
                    Vector3.Distance(Position(t), e.Position) < Balance.Reach(t.Kind, t.Level))
                {
                    speed *= (t.Overdrive > 0f ? 0.3f : 0.5f) - 0.06f * (t.Level - 1);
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
            Sockets[turret.Socket].Turret = null;
            Turrets.Remove(turret);
        }

        // ---------------------------------------------------------------- turrets

        void StepTurrets(float dt)
        {
            float calibration = 1f + 0.25f * Count(Mod.Calibration);
            foreach (var t in Turrets)
            {
                float damageScale = calibration * Balance.Damage(t.Level);
                t.Silenced = Mathf.Max(0f, t.Silenced - dt);
                t.Overdrive = Mathf.Max(0f, t.Overdrive - dt);
                t.Cooldown -= dt;
                if (t.Disabled) continue;
                var stats = Balance.Turrets[(int)t.Kind];
                float reach = Balance.Reach(t.Kind, t.Level);
                bool hot = t.Overdrive > 0f;
                Vector3 muzzle = Position(t);

                if (t.Kind == TurretKind.Siphon)
                {
                    if (!hot) continue;
                    foreach (var e in Enemies)
                        if ((e.Kind == EnemyKind.Swarmer || e.Kind == EnemyKind.Leech) && !e.Dead &&
                            Vector3.Distance(e.Position, muzzle) < reach)
                        {
                            e.Position = Vector3.MoveTowards(e.Position, muzzle, 2f * dt);
                            DamageEnemy(e, 30f * damageScale * dt, muzzle);
                        }
                    continue;
                }
                if (t.Kind == TurretKind.Aegis) continue;

                var target = Target(muzzle, reach, piercing: t.Kind == TurretKind.Rail);
                if (target == null) continue;
                t.Aim = (target.Position - muzzle).normalized;

                if (t.Kind == TurretKind.Rail && hot)
                {
                    // Continuous sweeping beam.
                    Line(muzzle, t.Aim, reach, 0.7f, 60f * damageScale * dt, Balance.RailFalloff);
                    Events.Add(new Fx(FxKind.Beam, muzzle, muzzle + t.Aim * reach));
                    continue;
                }
                if (t.Cooldown > 0f) continue;
                float interval = stats.Interval;
                if (t.Kind == TurretKind.Repeater)
                {
                    if (hot) interval *= 0.5f;
                    if (Has(Mod.RingFireRate)) interval /= 1f + Mathf.Abs(Rings[t.Ring].spinSpeed) / 40f;
                }
                t.Cooldown = interval;

                switch (t.Kind)
                {
                    case TurretKind.Repeater:
                        Events.Add(new Fx(FxKind.Tracer, muzzle, target.Position));
                        DamageEnemy(target, stats.Damage * damageScale, muzzle);
                        if (hot) Splash(target.Position, 2.5f, stats.Damage * 0.7f * damageScale);
                        break;
                    case TurretKind.Arc:
                        Chain(muzzle, target, (hot ? 8 : 3) + t.Level - 1, stats.Damage * damageScale, hot);
                        break;
                    case TurretKind.Rail:
                        Events.Add(new Fx(FxKind.Beam, muzzle, muzzle + t.Aim * reach));
                        Line(muzzle, t.Aim, reach, 0.3f, stats.Damage * damageScale, Balance.RailFalloff);
                        break;
                }
            }
            StepFences(dt, calibration);
        }

        /// <summary>Two Arc Pylons that drift close enough form a live lightning fence.</summary>
        void StepFences(float dt, float damageScale)
        {
            for (int i = 0; i < Turrets.Count; i++)
                for (int j = i + 1; j < Turrets.Count; j++)
                {
                    Turret a = Turrets[i], b = Turrets[j];
                    if (a.Kind != TurretKind.Arc || b.Kind != TurretKind.Arc || a.Ring == b.Ring) continue;
                    if (a.Disabled || b.Disabled) continue;
                    Vector3 from = Position(a), to = Position(b);
                    if (Vector3.Distance(from, to) > 11f) continue;
                    Events.Add(new Fx(FxKind.Arc, from, to));
                    Line(from, (to - from).normalized, Vector3.Distance(from, to), 0.8f, 35f * damageScale * Balance.Damage(Mathf.Min(a.Level, b.Level)) * dt);
                }
        }

        /// <summary>Of the enemies in range, the one nearest the reactor; plates that would stop the shot come last.</summary>
        public Enemy Target(Vector3 from, float range, bool piercing = false)
        {
            Enemy best = null;
            float bestScore = float.MaxValue;
            foreach (var e in Enemies)
            {
                if (e.Dead || Vector3.Distance(from, e.Position) >= range || Blocked(from, e.Position)) continue;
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
        void Line(Vector3 from, Vector3 direction, float length, float width, float damage, float falloff = 1f)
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
                DamageEnemy(e, damage, from, piercing: true);
                damage *= falloff;
            }
        }

        void Splash(Vector3 at, float radius, float damage)
        {
            Events.Add(new Fx(FxKind.Burst, at));
            for (int i = Enemies.Count - 1; i >= 0; i--)
                if (Vector3.Distance(Enemies[i].Position, at) < radius) DamageEnemy(Enemies[i], damage, at);
        }

        void Chain(Vector3 from, Enemy first, int links, float damage, bool stun)
        {
            var hit = new HashSet<Enemy>();
            var current = first;
            Vector3 origin = from;
            for (int i = 0; i < links && current != null; i++)
            {
                Events.Add(new Fx(FxKind.Arc, origin, current.Position));
                hit.Add(current);
                if (stun) current.Stun = 1f;
                DamageEnemy(current, damage, origin);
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
            Projectiles.Add(new Projectile { Position = from, Velocity = direction.normalized * 35f, Damage = damage * Balance.PlayerScale(Wave), Life = 1.6f });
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
                p.Position += p.Velocity * dt;
                p.Life -= dt;
                bool gone = p.Life <= 0f || p.Position.magnitude > Balance.ShellRadius;
                if (!gone && p.Hostile)
                {
                    foreach (var t in Turrets)
                    {
                        if (t.Kind != TurretKind.Aegis || t.Disabled ||
                            Vector3.Distance(Position(t), p.Position) > Balance.Reach(t.Kind, t.Level)) continue;
                        Events.Add(new Fx(FxKind.Burst, p.Position));
                        if (t.Overdrive > 0f) { p.Velocity = -p.Velocity; p.Hostile = false; p.Target = null; p.Damage = 60f * Balance.PlayerScale(Wave); p.Life = 4f; }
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
                        DamageEnemy(e, p.Damage, previous);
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
                DamageEnemy(e, 80f * Balance.PlayerScale(Wave), position, piercing: true);
                Splash(position, 4f, 40f * Balance.PlayerScale(Wave));
                return true;
            }
            return false;
        }
    }
}
