using System.Collections.Generic;
using UnityEngine;

namespace CoreZero
{
    /// <summary>What the player's own hands do to the fight: guns, blade, tether, EMP mines and the overclock. And what combines with what.</summary>
    public partial class Sim
    {
        // ---------------------------------------------------------------- guns

        public readonly bool[] Owned = { true, false, false, false };
        /// <summary>The long gun on your back. There is room for one: the others wait on the bench.</summary>
        public Gun Equipped { get; private set; } = Gun.Sidearm;
        public int GunTier { get; private set; } = 1;

        /// <summary>Buy a gun, or take one you own onto your back.</summary>
        public bool BuyGun(Gun gun)
        {
            if (gun == Gun.Sidearm || gun == Equipped) return false;
            if (!Owned[(int)gun])
            {
                int cost = WeaponRegistry.Of(gun).Cost;
                if (Phase != Phase.Build || cost > Flux) return false;
                Flux -= cost;
                Owned[(int)gun] = true;
            }
            Equipped = gun;
            Purchases++;
            return true;
        }

        /// <summary>Better ammunition for every gun and the saber.</summary>
        public int GunUpgradeCost => 120 * GunTier * GunTier;
        public bool UpgradeGuns()
        {
            if (Phase != Phase.Build || GunTier >= 4 || GunUpgradeCost > Flux) return false;
            Flux -= GunUpgradeCost;
            GunTier++;
            return true;
        }

        float Arm => Balance.PlayerScale(Wave) * (1f + 0.6f * (GunTier - 1)) * (1f + 0.3f * Count(Boost.Blaster)) * (Run.Class == ReactorClass.Vanguard ? 1.25f : 1f);
        /// <summary>One bullet, pellet or full rail shot, with everything bought for the guns so far.</summary>
        public float ShotDamage(Gun gun) => WeaponRegistry.Of(gun).Damage * Arm;

        /// <summary>Power is what GunState.Pull gave: over 1 is the pistol's shield breaker.</summary>
        public void Fire(Gun gun, Vector3 from, Vector3 direction, float power = 1f)
        {
            if (!Owned[(int)gun]) return;
            var def = WeaponRegistry.Of(gun);
            direction = direction.normalized;
            if (def.Action == Trigger.Charge) { RailShot(from, direction, ShotDamage(gun) * power); return; }
            for (int i = 0; i < def.Pellets; i++)
            {
                var spread = i == 0 && def.Pellets > 1 ? Vector3.zero : new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f)) * def.Spread;
                Projectiles.Add(new Projectile
                {
                    Position = from, Velocity = (direction + spread).normalized * def.Speed, Damage = ShotDamage(gun) * power, Life = def.Life,
                    Strike = def.Strike, Breaker = gun == Gun.Sidearm && power >= 4f
                });
            }
            Events.Add(new Fx(gun == Gun.Rifle ? FxKind.Rifle : gun == Gun.Scattergun ? FxKind.Scatter : FxKind.Bolt, from, from + direction));
        }

        /// <summary>Straight through plates, shields and every body on the line, to the first obstacle.</summary>
        void RailShot(Vector3 from, Vector3 direction, float damage)
        {
            float length = 110f;
            foreach (var box in Layout.Obstacles)
                for (float d = 1f; d < length; d += 0.5f)
                    if (box.Contains(from + direction * d, 0f)) length = d;
            Events.Add(new Fx(FxKind.Rail, from, from + direction * length));
            Intercept(from, from + direction * length, damage);
            foreach (var e in Enemies.ToArray())
            {
                float along = Vector3.Dot(e.Position - from, direction);
                if (e.Dead || along < 0f || along > length || Vector3.Distance(from + direction * along, e.Position) > e.Radius + 0.15f) continue;
                DamageEnemy(e, damage, from, piercing: true, strike: Strike.Kinetic, through: true);
                Events.Add(new Fx(FxKind.Hit, e.Position));
            }
        }

        // ---------------------------------------------------------------- blade

        public float Saber { get; private set; } = 1f; // energy, 0..1
        public bool SaberLit { get; private set; }
        /// <summary>Built by turning shots aside; full, the next heavy swing throws it as a wave.</summary>
        public float SlashCharge { get; private set; }

        public void SetSaber(bool lit) => SaberLit = lit && Jammed <= 0f && (SaberLit ? Saber > 0f : Saber > 0.15f);

        /// <summary>
        /// The blade from hilt to tip cuts whatever it passes through while lit. Swing is the tip's velocity: a moving blade sends shots
        /// back, a still one only stops them. Aim is where you look, which is where a wave goes. True when it met a shot or threw a wave.
        /// </summary>
        public bool Slice(Vector3 hilt, Vector3 tip, float dt, Vector3 swing = default, Vector3 aim = default)
        {
            if (!SaberLit) return false;
            Vector3 blade = tip - hilt;
            float OnBlade(Vector3 p) => Mathf.Clamp01(Vector3.Dot(p - hilt, blade) / Mathf.Max(0.0001f, blade.sqrMagnitude));
            foreach (var e in Enemies.ToArray())
                if (!e.Dead && Vector3.Distance(hilt + blade * OnBlade(e.Position), e.Position) < e.Radius + 0.1f)
                    DamageEnemy(e, 70f * Arm * dt, hilt, piercing: true);

            bool met = false;
            for (int i = Projectiles.Count - 1; i >= 0; i--)
            {
                var p = Projectiles[i];
                if (!p.Hostile || p.Held) continue;
                // Where it is, and where it will be by the next tick: shots are fast and the blade is thin.
                Vector3 ahead = p.Position + p.Velocity * dt;
                if (Vector3.Distance(hilt + blade * OnBlade(p.Position), p.Position) > 0.35f && Vector3.Distance(hilt + blade * OnBlade(ahead), ahead) > 0.35f) continue;
                met = true;
                Events.Add(new Fx(FxKind.Deflect, p.Position));
                if (Has(Augment.Vampiric)) RestoreReactor(8f);
                if (swing.magnitude < 1.5f) { Projectiles.RemoveAt(i); SlashCharge = Mathf.Min(1f, SlashCharge + 0.12f); continue; }
                SlashCharge = Mathf.Min(1f, SlashCharge + 0.34f);
                Return(p, -p.Velocity.normalized, 40f);
            }
            if (SlashCharge < 1f || swing.magnitude < 5f || aim == default) return met;
            SlashCharge = 0f;
            Projectiles.Add(new Projectile { Position = tip, Velocity = aim.normalized * 34f, Damage = 90f * Arm, Life = WaveLife, Cut = new HashSet<Enemy>() });
            Events.Add(new Fx(FxKind.Slash, tip, tip + aim));
            return true;
        }

        /// <summary>A shot turned round: at the enemy nearest that way, else straight back.</summary>
        void Return(Projectile p, Vector3 way, float speed)
        {
            float best = 50f;
            Vector3 aim = way;
            foreach (var e in Enemies)
            {
                float off = Vector3.Angle(way, e.Position - p.Position);
                if (e.Dead || off >= best) continue;
                best = off;
                aim = (e.Position - p.Position).normalized;
            }
            p.Hostile = false;
            p.Lob = Vector3.zero;
            if (p.Bomb) { p.Blast = 5f; p.Strike = Strike.Blast; } // it goes off among them
            p.Velocity = aim * speed;
            p.Damage = Mathf.Max(20f, p.Damage) * Arm;
            p.Life = 4f;
        }

        public const float CrescentReach = 2.6f, WaveLife = 1.1f;

        /// <summary>A crescent of plasma, six metres across: everything it sweeps over is cut once. True when spent.</summary>
        bool Sweep(Projectile p, Vector3 previous)
        {
            foreach (var e in Enemies.ToArray())
            {
                if (e.Dead || p.Cut.Contains(e) || Vector3.Distance(p.Position, e.Position) > CrescentReach + e.Radius) continue;
                p.Cut.Add(e);
                DamageEnemy(e, p.Damage, previous, piercing: true);
            }
            return p.Life <= 0f || !Layout.Inside(p.Position);
        }

        void StepSaber(float dt)
        {
            Saber = Mathf.Clamp01(Saber + (SaberLit ? -dt / Balance.SaberSeconds : dt / Balance.SaberRecharge));
            if (Saber <= 0f) SaberLit = false;
        }

        // ---------------------------------------------------------------- the empty hand

        /// <summary>What one hand's tether holds: a small drone or a shot.</summary>
        public class Catch
        {
            public Enemy Body;
            public Projectile Shot;
            public float Time = 4f; // then it slips
            public Vector3 Position => Body != null ? Body.Position : Shot.Position;
        }

        static bool Small(Enemy e) => e.Radius <= 0.6f * EnemyRegistry.Scale;

        /// <summary>Catch the thing nearest to where the palm points.</summary>
        public Catch Seize(Vector3 from, Vector3 direction)
        {
            const float reach = 24f;
            float best = 12f;
            Catch found = null;
            foreach (var p in Projectiles)
            {
                float off = Vector3.Angle(direction, p.Position - from);
                if (p.Hostile && !p.Held && off < best && Vector3.Distance(from, p.Position) < reach) { best = off; found = new Catch { Shot = p }; }
            }
            foreach (var e in Enemies)
            {
                float off = Vector3.Angle(direction, e.Position - from);
                if (e.Dead || e.Held || !Small(e) || off >= best || Vector3.Distance(from, e.Position) > reach || Walled(from, e.Position)) continue;
                best = off;
                found = new Catch { Body = e };
            }
            foreach (var b in Enemies) // a shield-bearer is too heavy to carry, but its shield can be hauled aside
                if (!b.Dead && b.Shield && b.Turned <= 0f && Vector3.Angle(direction, b.Position - from) < best && Vector3.Distance(from, b.Position) < reach)
                {
                    b.Turned = 3f;
                    Events.Add(new Fx(FxKind.Repulse, from, b.Position));
                    return null;
                }
            if (found == null) return null;
            if (found.Body != null) { Unclamp(found.Body); found.Body.Held = true; }
            else found.Shot.Held = true;
            Events.Add(new Fx(FxKind.Repulse, from, found.Position));
            return found;
        }

        /// <summary>Bring it to where the hand holds it. False once it is gone or has slipped.</summary>
        public bool Carry(Catch held, Vector3 to, float dt)
        {
            held.Time -= dt;
            if (held.Body != null ? held.Body.Dead : !Projectiles.Contains(held.Shot)) return false;
            if (held.Time <= 0f) { Fling(held, Vector3.zero); return false; }
            Vector3 at = Vector3.MoveTowards(held.Position, to, 36f * dt);
            if (held.Body != null) { held.Body.Position = Layout.Clamp(at, 0.3f); held.Body.Velocity = Vector3.zero; held.Body.Stun = 0.4f; }
            else held.Shot.Position = at;
            return true;
        }

        public void Fling(Catch held, Vector3 velocity)
        {
            velocity = Vector3.ClampMagnitude(velocity * 1.5f, 36f);
            if (held.Body != null)
            {
                held.Body.Held = false;
                if (velocity.magnitude < 2f) return; // just let go
                held.Body.Velocity = velocity;
                held.Body.Stun = held.Body.Flung = 2.5f;
            }
            else
            {
                held.Shot.Held = false;
                if (Has(Augment.Palm)) held.Shot.Damage *= 2f;
                Return(held.Shot, velocity.sqrMagnitude > 1f ? velocity.normalized : held.Shot.Velocity.normalized, Mathf.Max(8f, velocity.magnitude));
            }
        }

        /// <summary>A thrown drone breaks on walls and on its fellows, and breaks them.</summary>
        void Crash(Enemy e, bool wall)
        {
            float speed = e.Velocity.magnitude / 1.5f;
            if (speed < 3f) { e.Flung = 0f; return; }
            Enemy other = null;
            foreach (var o in Enemies)
                if (o != e && !o.Dead && !o.Held && Vector3.Distance(o.Position, e.Position) < 0.15f + o.Radius + e.Radius) { other = o; break; }
            if (!wall && other == null) return;
            e.Flung = 0f;
            e.Velocity *= 0.2f;
            Events.Add(new Fx(FxKind.Burst, e.Position));
            float blow = speed * 4f * Arm * (Has(Augment.Palm) ? 2f : 1f);
            if (other != null) { other.Stun = Mathf.Max(other.Stun, 0.6f); DamageEnemy(other, blow, e.Position, piercing: true); }
            DamageEnemy(e, blow, e.Position, piercing: true);
        }

        /// <summary>A shove from the open palm: small drones are thrown back, shots knocked away.</summary>
        public void Repulse(Vector3 from, Vector3 direction)
        {
            Events.Add(new Fx(FxKind.Repulse, from, from + direction));
            bool Caught(Vector3 p) => Vector3.Distance(from, p) < 10f && Vector3.Angle(direction, p - from) < 40f;
            foreach (var e in Enemies)
            {
                if (e.Shield && Caught(e.Position)) e.Turned = 3f;
                if (e.Dead || e.Held || !Small(e) || !Caught(e.Position)) continue;
                Unclamp(e);
                e.Velocity = (e.Position - from).normalized * 18f;
                e.Stun = e.Flung = 1.2f;
            }
            foreach (var p in Projectiles)
                if (p.Hostile && !p.Held && Caught(p.Position)) Return(p, direction, 28f);
        }

        /// <summary>Loose flux in front of the palm comes to the hand.</summary>
        public bool Reel(Vector3 from, Vector3 direction, float dt)
        {
            bool any = false;
            for (int i = Pickups.Count - 1; i >= 0; i--)
            {
                var p = Pickups[i];
                Vector3 to = from - p.Position;
                if (to.magnitude > 32f || Vector3.Angle(direction, -to) > 20f && to.magnitude > 1f) continue;
                any = true;
                p.Velocity = to.normalized * 28f;
                p.Position = Vector3.MoveTowards(p.Position, from, 28f * dt);
                if (Vector3.Distance(p.Position, from) < 0.3f) CollectFlux(p);
            }
            return any;
        }

        // ---------------------------------------------------------------- EMP mines

        public const float EmpRadius = 9f;

        void StepTraps(float dt)
        {
            for (int i = Traps.Count - 1; i >= 0; i--)
            {
                var trap = Traps[i];
                trap.Age += dt;
                trap.Velocity = ZeroG.Damp(trap.Velocity, 1.5f, dt);
                trap.Position = Layout.Clamp(trap.Position + trap.Velocity * dt, 0.3f);
                if (trap.Age < 0.6f || !Near(trap.Position, 3.2f)) continue;
                Traps.RemoveAt(i);
                Emp(trap.Position);
            }
        }

        /// <summary>Every shield and plate in the dome goes down, and what wore them hangs there, electrified.</summary>
        public void Emp(Vector3 at)
        {
            Events.Add(new Fx(FxKind.Emp, at));
            foreach (var e in Enemies.ToArray())
            {
                if (e.Dead || Vector3.Distance(e.Position, at) > EmpReach) continue;
                e.Shield = false;
                e.Barrier = 0f;
                e.BarrierDelay = 6f;
                if (!Fixed(e)) { e.Stun = Mathf.Max(e.Stun, Has(Augment.WideField) ? 4f : 2f); e.Velocity = Vector3.zero; }
                e.Jolt = 5f;
                DamageEnemy(e, 15f * Arm, at, piercing: true);
            }
        }

        bool Near(Vector3 at, float gap)
        {
            foreach (var e in Enemies)
                if (!e.Dead && Vector3.Distance(e.Position, at) < gap + e.Radius) return true;
            return false;
        }

        // ---------------------------------------------------------------- overclock

        /// <summary>Seconds of surge left, of the slump after it, and until the button works again.</summary>
        public float Surge { get; private set; }
        public float Sag { get; private set; }
        public float SurgeWait { get; private set; }
        float Pace => Surge > 0f ? Balance.SurgePace : Sag > 0f ? Balance.SagPace : 1f;

        /// <summary>Every weapon in the bay runs wild for a few seconds, then limps for a few.</summary>
        public bool Overclock()
        {
            if (Phase != Phase.Combat || SurgeWait > 0f) return false;
            Surge = Balance.SurgeSeconds * (Has(Augment.TwinOverclock) ? 2f : 1f);
            SurgeWait = Balance.SurgeWait;
            Events.Add(new Fx(FxKind.Surge, Vector3.zero));
            return true;
        }

        void StepSurge(float dt)
        {
            sinceHurt += dt;
            SurgeWait = Mathf.Max(0f, SurgeWait - dt);
            Sag = Mathf.Max(0f, Sag - dt);
            if (Surge <= 0f) return;
            Surge = Mathf.Max(0f, Surge - dt);
            if (Surge <= 0f) Sag = Balance.SagSeconds;
        }

        // ---------------------------------------------------------------- stasis and nanites

        /// <summary>Everything in reach is slowed, and the light ones are drawn to one point off the weapon's face.</summary>
        void Well(Turret t, Vector3 muzzle, float reach, float damage, int signature, bool hot, float dt)
        {
            Vector3 eye = WellEye(t);
            float pull = (hot ? 6f : 3f) * (1f + 0.5f * signature);
            foreach (var e in InRange(muzzle, reach))
            {
                if (e.Dragged >= GripSeconds) continue;
                e.Dragged += dt;
                if (e.Dragged >= GripSeconds) e.Dragged += 6f; // free for that long
                e.Stasis = 0.4f;
                if (e.Trait != Trait.Grounded && e.Clamped == null && !e.Held && !Fixed(e) && Vector3.Distance(e.Position, eye) > 0.7f)
                {
                    e.Position = Vector3.MoveTowards(e.Position, eye, pull * (Small(e) ? 1f : 0.3f) * dt);
                    Collide(e);
                }
                Hit(e, t, damage * dt, muzzle, dt);
            }
        }

        public const float GripSeconds = 8f;
        public static Vector3 WellEye(Turret t) => t.At + t.Up * 5.5f;

        float sinceHurt;

        /// <summary>Each drone goes to the weapon worst off. With none hurt they tend the reactor, once nothing has hit it for a while.</summary>
        void StepNanites(Turret t, Vector3 muzzle, float reach, float heal, int signature, float dt)
        {
            int wing = 2 + signature;
            while (t.Drones.Count < wing) t.Drones.Add(muzzle);
            if (t.Drones.Count > wing) t.Drones.RemoveRange(wing, t.Drones.Count - wing);
            var patients = new List<Turret>();
            foreach (var other in Turrets)
                if (other.Health < MaxHealth(other) && Vector3.Distance(other.Position, muzzle) < reach) patients.Add(other);
            patients.Sort((a, b) => (a.Health / MaxHealth(a)).CompareTo(b.Health / MaxHealth(b)));
            if (patients.Count == 0 && Phase == Phase.Combat && sinceHurt > 5f) RestoreReactor(heal * 0.1f * dt);
            for (int i = 0; i < wing; i++)
            {
                var patient = patients.Count > 0 ? patients[i % patients.Count] : null;
                Vector3 about = Quaternion.Euler(0f, i * 360f / wing + Time * 70f, 0f) * Vector3.forward;
                t.Drones[i] = Vector3.MoveTowards(t.Drones[i], patient != null ? patient.Position + about * 1.1f : muzzle + about * 1.4f, 16f * dt);
                if (patient != null && Vector3.Distance(t.Drones[i], patient.Position) < 1.4f) RepairTurret(patient, heal * dt);
            }
        }

        // ---------------------------------------------------------------- combinations

        /// <summary>What kind of blow a tower strikes.</summary>
        static Strike Nature(Turret t) =>
            t.Kind == TurretKind.Laser ? (t.Ramp > 0.4f ? Strike.Heat : Strike.None) :
            t.Kind == TurretKind.Flak || t.Kind == TurretKind.Mortar ? Strike.Blast :
            t.Kind == TurretKind.Rail || t.Kind == TurretKind.Repeater && t.Core == Core.Kinetic ? Strike.Kinetic : Strike.None;

        bool combining; // a combination's own damage starts no other

        /// <summary>
        /// SHATTER: a hard blow on something frozen. OVERLOAD: a hot beam on something electrified. CRUSH: a blast on what a well holds.
        /// The first two use up what they needed and leave a pause, so a fast gun does not get one a shot. Returns the blow's new weight.
        /// </summary>
        float Combine(Enemy e, Strike strike, float amount)
        {
            if (strike == Strike.None || combining) return amount;
            if (strike == Strike.Blast)
            {
                if (e.Stasis <= 0f) return amount;
                if (e.Combo <= 0f) { e.Combo = 0.5f; Events.Add(new Fx(FxKind.Crush, e.Position)); }
                return amount * ((Has(Augment.Horizon) ? 2.4f : 1.6f) + (Run.Class == ReactorClass.ArcTech ? 0.3f : 0f));
            }
            bool shatter = strike == Strike.Kinetic && e.Chill > 0f, overload = strike == Strike.Heat && e.Jolt > 0f;
            if (e.Combo > 0f || !shatter && !overload) return amount;
            e.Combo = 1.5f;
            e.Chill = shatter ? 0f : e.Chill;
            e.Jolt = overload ? 0f : e.Jolt;
            combining = true;
            Events.Add(new Fx(shatter ? FxKind.Shatter : FxKind.Overload, e.Position));
            float burst = e.MaxHealth * (shatter ? 0.12f : 0.08f) * (Fixed(e) ? 0.2f : 1f) * (Run.Class == ReactorClass.ArcTech ? 1.5f : 1f) * (overload && Has(Augment.Conductor) ? 1.5f : 1f);
            int arcs = overload && Has(Augment.Conductor) ? 8 : 4;
            if (shatter && Has(Augment.CryoNova))
                foreach (var other in Enemies)
                    if (other != e && !other.Dead && other.Trait != Trait.Coldproof && Vector3.Distance(other.Position, e.Position) < 8f) { other.Chill = 3f; other.ChillStrength = 0.5f; }
            foreach (var other in Enemies.ToArray())
            {
                if (other == e || other.Dead || arcs == 0 || Vector3.Distance(other.Position, e.Position) > (shatter ? 4f : 10f)) continue;
                arcs--;
                if (overload) { Events.Add(new Fx(FxKind.Arc, e.Position, other.Position)); other.Jolt = 0f; }
                DamageEnemy(other, burst * (shatter ? 0.5f : 1f), e.Position, piercing: true);
            }
            combining = false;
            return amount * (shatter ? 2f : 1f) + burst;
        }
    }
}
