using System.Collections.Generic;
using UnityEngine;

namespace CoreZero
{
    public enum TurretKind { Repeater, Arc, Rail, Aegis, Siphon, Mortar, Laser, Missile, Flak, Mine, Pulse, Drone }
    public enum Core { Kinetic, Incendiary, Cryo, Shock, Corrosive, Void, Plasma, Photon, Salvage }
    public enum EnemyKind { Swarmer, Leech, Breacher, Disruptor, Hijacker, Dart, Splitter, Carrier, Mender, Bomber, Warden, Phantom }
    public enum Trait { Standard, Armoured, Shielded, Swift, Regenerating, Volatile, Fireproof, Coldproof, Grounded }

    /// <summary>The first six apply to one frame, the next three to one core, the rest to the whole station.</summary>
    public enum Boost
    {
        Damage, Range, Rate, Armour, Economy, Signature,
        Potency, Duration, CoreDamage,
        ChainCell, SpinUp, LaunchPower, CoreArmour, Calibration, Salvage, Magnet, LongOverdrive, Blaster, Cells, Repair, Resale,
    }

    public sealed class Upgrade
    {
        public int Id, Cap;
        public Boost Boost;
        public int Frame = -1, Core = -1; // -1 = not tied to one
        public string Name, Text;
    }

    /// <summary>One enemy of a wave.</summary>
    public readonly struct Spawnling
    {
        public readonly EnemyKind Kind;
        public readonly Trait Trait;
        public Spawnling(EnemyKind kind, Trait trait) { Kind = kind; Trait = trait; }
    }

    public static class Content
    {
        public const int Frames = 12, Cores = 9, Bodies = 12, Traits = 9;

        public static readonly string[] FrameNames =
            { "REPEATER", "ARC PYLON", "RAIL LANCE", "AEGIS", "SIPHON", "MORTAR", "LASER", "MISSILE", "FLAK", "MINELAYER", "PULSE", "DRONE BAY" };
        public static readonly string[] CoreNames =
            { "KINETIC", "FLAME", "CRYO", "SHOCK", "ACID", "VOID", "PLASMA", "PHOTON", "SALVAGE" };
        public static readonly string[] CoreText =
            { "+25% damage", "Sets targets burning", "Slows targets", "Chance to stun", "Melts armour and shields",
              "Drags targets away", "Splashes nearby", "Sees cloaked, ignores plates", "Kills pay more flux" };
        public static readonly int[] CoreCost = { 0, 10, 15, 15, 10, 15, 20, 10, 15 };
        public static readonly string[] BodyNames =
            { "SWARM", "LEECH", "BREACH", "EMP", "HIJACK", "DART", "SPLIT", "CARRIER", "MENDER", "BOMBER", "WARDEN", "PHANTOM" };
        public static readonly string[] TraitNames =
            { "", "ARMOUR", "SHIELD", "SWIFT", "REGEN", "VOLATILE", "FIREPROOF", "COLDPROOF", "GROUNDED" };

        public static readonly Color[] CoreColours =
        {
            // Saturated and far apart: pale ones all read as white once lit.
            new Color(0.15f, 0.85f, 0.9f), new Color(1f, 0.2f, 0.02f), new Color(0.12f, 0.3f, 1f), new Color(1f, 0.9f, 0.02f),
            new Color(0.25f, 1f, 0.08f), new Color(0.4f, 0.04f, 0.75f), new Color(1f, 0.08f, 0.65f), Color.white, new Color(0.85f, 0.45f, 0.03f),
        };
        public static readonly Color[] TraitColours =
        {
            new Color(1f, 0.02f, 0.07f), new Color(0.55f, 0.6f, 0.65f), new Color(0.1f, 0.5f, 1f), new Color(1f, 0.9f, 0.1f),
            new Color(0.2f, 1f, 0.3f), new Color(1f, 0.4f, 0f), new Color(1f, 0.15f, 0.55f), new Color(0.2f, 1f, 0.9f), new Color(0.6f, 0.3f, 0.1f),
        };

        public static string Name(TurretKind frame, Core core) => CoreNames[(int)core] + " " + FrameNames[(int)frame];
        public static string Name(EnemyKind body, Trait trait) =>
            trait == Trait.Standard ? BodyNames[(int)body] : TraitNames[(int)trait] + " " + BodyNames[(int)body];

        // ---------------------------------------------------------------- upgrades

        // Per frame: damage, range, rate, armour, economy, signature. "name|effect"
        static readonly string[][] FrameUpgrades =
        {
            new[] { "Tungsten Feed", "Long Barrels", "Belt Motor", "Repeater Plating", "Cheap Receivers", "Twin Tap|Every 4th shot hits a second target" },
            new[] { "High Voltage", "Tall Coils", "Fast Capacitors", "Insulators", "Coil Recycling", "Long Chain|Arcs jump to 2 more targets" },
            new[] { "Dense Slugs", "Extended Rails", "Quick Loader", "Rail Shroud", "Salvaged Rails", "Overpenetration|Loses less power per body pierced" },
            new[] { "Hot Dome", "Wide Dome", "Nanoweave|Repairs itself 4/s", "Layered Field", "Field Surplus", "Burst Mirror|Reflected shells explode" },
            new[] { "Sharp Tethers", "Long Tethers", "Living Hull|Repairs itself 4/s", "Anchor Frame", "Spool Reuse", "Deep Drag|Slows 10% more" },
            new[] { "Heavy Shells", "High Arc", "Auto Breech", "Blast Shield", "Cast Tubes", "Wide Blast|Blast radius +40%" },
            new[] { "Focus Crystal", "Collimator", "Coolant Loop|Deals damage 20% faster", "Heat Jacket", "Lens Recycling", "Quick Ramp|Reaches full power sooner" },
            new[] { "Warheads", "Booster Stage", "Rack Feeder", "Armoured Rack", "Bulk Ordnance", "Extra Tube|Fires 1 more missile" },
            new[] { "Flechettes", "Choke", "Drum Feed", "Flak Apron", "Scrap Shot", "Wide Spread|Cone 30% wider" },
            new[] { "Shaped Charges", "Launch Springs", "Fast Arming", "Sealed Bay", "Simple Fuses", "Minefield|Holds 2 more mines" },
            new[] { "Resonator", "Broadcast Horn", "Short Cycle", "Shock Mounts", "Lean Emitter", "Repulsor|Pulses shove enemies back" },
            new[] { "Drone Lasers", "Signal Mast", "Quick Cells|Drones fire 20% faster", "Hangar Doors", "Printed Drones", "Third Wing|Launches 1 more drone" },
        };

        static readonly string[][] CoreUpgrades =
        {
            new[] { "Hard Points|Kinetic bonus damage +50%", "Momentum|Kinetic hits shove back", "Balanced Mass" },
            new[] { "Thermite|Burns 50% hotter", "Slow Burn|Burns 50% longer", "Ignition" },
            new[] { "Deep Freeze|Slows 50% harder", "Permafrost|Slow lasts 50% longer", "Brittle" },
            new[] { "Overload|Stun chance +50%", "Long Jolt|Stuns last 50% longer", "Surge" },
            new[] { "Strong Acid|Exposed targets take more", "Clinging|Acid lasts 50% longer", "Caustic" },
            new[] { "Event Pull|Drags 50% harder", "Long Drag|Drags farther", "Null Charge" },
            new[] { "Hot Plasma|Splash damage +50%", "Big Bloom|Splash radius +50%", "Fusion" },
            new[] { "Glare|Extra damage to shields", "Tracer Paint|Reveals cloaked longer", "Lumen" },
            new[] { "Rich Seam|Kills pay even more", "Reactor Scrap|Salvage kills mend the core", "Bounty" },
        };

        static readonly (Boost boost, int cap, string name, string text)[] Station =
        {
            (Boost.ChainCell, 1, "Chain Cell", "Cells chain to a second turret"),
            (Boost.SpinUp, 1, "Spin Up", "Repeaters speed up as they keep firing"),
            (Boost.LaunchPower, 1, "Launch", "Launching amplifies your guns"),
            (Boost.CoreArmour, 99, "Armour", "Reactor +150 max, repairs 250"),
            (Boost.Calibration, 99, "Calibrate", "All weapons +12% damage"),
            (Boost.Salvage, 2, "Salvage", "Weapons cost 15% less"),
            (Boost.Magnet, 2, "Magnet", "Flux magnet reach +6 m"),
            (Boost.LongOverdrive, 99, "Overdrive", "Overdrive lasts 10 s longer"),
            (Boost.Blaster, 3, "Hot Loads", "Your guns hit 30% harder"),
            (Boost.Cells, 3, "Rich Cells", "Thrown cells hit 30% harder"),
            (Boost.Repair, 2, "Field Medic", "You repair weapons 50% faster"),
            (Boost.Resale, 1, "Demolition", "C4 charges cost half"),
        };

        public const int FirstCoreUpgrade = Frames * 6, FirstStationUpgrade = FirstCoreUpgrade + Cores * 3;
        public static readonly Upgrade[] Upgrades = BuildUpgrades();

        public static int Id(Boost boost, TurretKind frame) => (int)frame * 6 + (int)boost;
        public static int Id(Boost boost, Core core) => FirstCoreUpgrade + (int)core * 3 + (boost - Boost.Potency);
        public static int Id(Boost boost) => FirstStationUpgrade + (boost - Boost.ChainCell);

        static Upgrade[] BuildUpgrades()
        {
            var list = new List<Upgrade>();
            string[] plain = { "{0} damage +35% per tier", "{0} range +15% per tier", "{0} rate +20% per tier", "{0} health +30% per tier", "{0} costs 15% less" };
            for (int f = 0; f < Frames; f++)
                for (int b = 0; b < 6; b++)
                {
                    var parts = FrameUpgrades[f][b].Split('|');
                    list.Add(new Upgrade
                    {
                        Id = list.Count, Frame = f, Boost = (Boost)b, Cap = 3, Name = parts[0],
                        Text = parts.Length > 1 ? FrameNames[f] + ": " + parts[1].ToLowerInvariant() : string.Format(plain[b], FrameNames[f])
                    });
                }
            for (int c = 0; c < Cores; c++)
                for (int b = 0; b < 3; b++)
                {
                    var parts = CoreUpgrades[c][b].Split('|');
                    list.Add(new Upgrade
                    {
                        Id = list.Count, Core = c, Boost = Boost.Potency + b, Cap = 3, Name = parts[0],
                        Text = CoreNames[c] + ": " + (parts.Length > 1 ? parts[1].ToLowerInvariant() : "weapons +25% damage per tier")
                    });
                }
            foreach (var s in Station)
                list.Add(new Upgrade { Id = list.Count, Boost = s.boost, Cap = s.cap, Name = s.name, Text = s.text });
            return list.ToArray();
        }

        // ---------------------------------------------------------------- waves

        // Budget cost and first wave, in EnemyKind order. Hijackers are bosses, not bought.
        static readonly float[] BodyCost = { 1f, 2f, 8f, 3.5f, 0f, 1.5f, 4f, 12f, 4f, 3.5f, 6f, 2.5f };
        public static readonly int[] BodyWave = { 1, 2, 4, 6, 5, 3, 5, 15, 9, 7, 13, 11 };
        public static readonly int[] TraitWave = { 1, 6, 14, 3, 10, 16, 12, 8, 18 };

        /// <summary>
        /// The same seed and wave always give the same list, so the preview cannot lie. At most five kinds:
        /// swarmers, up to three others and a boss every fifth wave. Anything new arrives in bulk, once.
        /// </summary>
        public static List<Spawnling> Wave(int seed, int wave)
        {
            var random = new System.Random(seed * 7919 + wave);
            float budget = 8f + 2.6f * (wave - 1) + 0.36f * (wave - 1) * (wave - 1);

            var open = new List<EnemyKind>();
            var picked = new List<EnemyKind>();
            foreach (EnemyKind kind in System.Enum.GetValues(typeof(EnemyKind)))
            {
                if (kind == EnemyKind.Swarmer || kind == EnemyKind.Hijacker || BodyWave[(int)kind] > wave) continue;
                if (BodyWave[(int)kind] == wave) picked.Add(kind); else open.Add(kind);
            }
            bool debut = picked.Count > 0;
            while (picked.Count < 3 && open.Count > 0)
            {
                int i = random.Next(open.Count);
                picked.Add(open[i]);
                open.RemoveAt(i);
            }

            var unlocked = new List<Trait>();
            Trait newTrait = Trait.Standard;
            for (int t = 1; t < Traits; t++)
            {
                if (TraitWave[t] == wave) newTrait = (Trait)t;
                if (TraitWave[t] <= wave) unlocked.Add((Trait)t);
            }
            Trait Roll() => unlocked.Count > 0 && random.NextDouble() < 0.4 ? unlocked[random.Next(unlocked.Count)] : Trait.Standard;

            var list = new List<Spawnling>();
            void Add(EnemyKind kind, float share, Trait trait)
            {
                int count = Mathf.Max(1, Mathf.RoundToInt(share / BodyCost[(int)kind]));
                for (int i = 0; i < count; i++) list.Add(new Spawnling(kind, trait));
            }
            float spent = 0f;
            for (int i = 0; i < picked.Count; i++)
            {
                float share = budget * (debut && i == 0 ? 0.45f : 0.6f / Mathf.Max(1, picked.Count));
                Add(picked[i], share, Roll());
                spent += share;
            }
            Add(EnemyKind.Swarmer, budget - spent, newTrait != Trait.Standard ? newTrait : Roll());
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
            if (wave % 5 == 0)
            {
                var trait = Roll();
                for (int i = 0; i < Mathf.Max(1, wave / 5 - 1); i++) list.Add(new Spawnling(EnemyKind.Hijacker, trait));
            }
            return list;
        }
    }
}
