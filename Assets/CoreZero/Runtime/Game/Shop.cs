using System.Collections.Generic;
using UnityEngine;

namespace CoreZero
{
    public enum ItemKind { Weapon, Core, Shield, Charge, Part, Upgrade, Gun, Ammo, Emp, Stored, FrameDial, TierDial }

    public class ShopItem
    {
        public ItemKind Kind;
        public int Index;       // frame, core or upgrade id
        public Part Part;       // for stored parts
        public Transform Node;
        public GameObject Model;
        public HoloScreen Screen; // the one on this item's bench
        public Color Colour;    // clear = the model's own
        public float Scale, Glow;
    }

    /// <summary>
    /// The two benches: everything for sale stands on one as a thing you take, and everything you own but have
    /// not fitted stands on the other. Point at, reach for or grab a thing and its bench's screen describes it.
    /// </summary>
    public class Shop
    {
        public TurretKind Frame = TurretKind.Repeater;
        public Core Core = Core.Kinetic;
        public int Tier = 1;
        public HoloScreen Armoury { get; private set; }
        public HoloScreen Store { get; private set; }

        readonly Defense defense;
        readonly List<ShopItem> items = new List<ShopItem>();
        readonly ShopItem[] slots = new ShopItem[9];
        readonly List<ShopItem> stored = new List<ShopItem>();
        readonly ShopItem[] hovered = new ShopItem[2];
        readonly HoloScreen[] pressing = new HoloScreen[2];
        readonly Vector3?[] beam = new Vector3?[2];
        readonly LineRenderer[] beams = new LineRenderer[2], marks = new LineRenderer[2];
        readonly GameObject[] plinths = new GameObject[2];
        readonly float[] lit = new float[2];
        DefenseView view;
        (int, int, int, int, int, int, int, int) known;
        (ShopItem, ShopItem) described;
        readonly List<Part> sorted = new List<Part>();

        public Shop(Defense owner) { defense = owner; }

        // Columns run left to right as you face the bench, which is its local -x.
        const float Side = 1.31f, Step = 0.22f; // four things to a shelf, a hand's width apart

        // One shelf per family, told apart by shape and colour: rods that hit harder, shards of heat, cold and acid, orbs of force.
        public static readonly Core[] CoreShelves = { Core.Kinetic, Core.Photon, Core.Salvage, Core.Cryo, Core.Incendiary, Core.Corrosive, Core.Shock, Core.Plasma, Core.Void };
        static readonly string[] Families = { "CHARGE", "ELEMENTAL", "FIELD" };

        public void Build(DefenseView owner)
        {
            view = owner;
            var bench = defense.shopBench;
            Armoury = new HoloScreen(bench);
            for (int i = 0; i < Content.Frames; i++) // left wing: the frames, five to a shelf
                Add(ItemKind.Weapon, i, bench, Wing(i, 5, 0.175f, Side), view.turretModels[i], 0.108f);
            for (int i = 0; i < Content.Cores; i++) // right wing: three cores to a shelf
                Add(ItemKind.Core, (int)CoreShelves[i], bench, Wing(i, 3, 0.19f, -0.62f), view.coreModels[i], 1.1f, Content.CoreColours[(int)CoreShelves[i]]);
            for (int i = 1; i < WeaponRegistry.All.Length; i++) // and a long gun at the end of each, side on
                Add(ItemKind.Gun, i, bench, Wing(i - 1, 1, 0f, -1.27f) + Vector3.up * 0.065f, view.toolModels[i + 1], 0.36f).Node.localRotation = Quaternion.Euler(0f, 90f, 0f);
            for (int i = 0; i < slots.Length; i++) // bench top, left to middle: the chosen frame's six parts and the chosen core's three
                slots[i] = Add(ItemKind.Part, 0, bench, new Vector3(1.29f - i * 0.2f - (i < 6 ? 0f : 0.06f), 0.06f, 0f),
                               i == (int)Boost.Economy ? view.plugModel : i < 6 ? view.partModels[i] : view.coreMods[i - 6], 0.7f);
            // bench top, right: gear
            Add(ItemKind.Shield, 0, bench, new Vector3(-0.64f, 0.085f, 0f), view.shieldModel, 0.036f);
            Add(ItemKind.Charge, 0, bench, new Vector3(-0.86f, 0.03f, 0f), view.chargeModel, 0.5f);
            Add(ItemKind.Emp, 0, bench, new Vector3(-1.08f, 0.05f, 0f), view.empModel, 0.6f);
            Add(ItemKind.Ammo, 0, bench, new Vector3(-1.29f, 0.05f, 0f), view.partModels[(int)Slot.Feed], 0.7f);
            // The dials are set in the posts either side of the screen they change, off the counter and out of the goods' way.
            foreach (var (dial, x) in new[] { (ItemKind.FrameDial, 0.5f), (ItemKind.TierDial, -0.5f) })
                Add(dial, 0, bench, new Vector3(x, 0.34f, -0.035f), view.knobModel, 0.85f).Node.localRotation = Quaternion.Euler(90f, 0f, 0f);

            var rack = defense.inventoryBench;
            Store = new HoloScreen(rack);
            var emblems = new[] // bench top: the twelve station upgrades, each as the thing it improves, in Content.Station order
            {
                (view.plugModel, 1f), (view.partModels[(int)Slot.Feed], 0.6f), (view.partModels[(int)Slot.Barrel], 0.5f), (view.partModels[(int)Slot.Plating], 0.7f),
                (view.knobModel, 1f), (view.fluxModel, 0.75f), (view.partModels[(int)Slot.Module], 0.7f), (view.partModels[(int)Slot.Chamber], 0.8f),
                (view.toolModels[(int)Tool.Sidearm], 0.45f), (view.cellModel, 0.4f), (view.droneModel, 0.2f), (view.chargeModel, 0.5f),
            };
            for (int i = 0; i < emblems.Length; i++)
                Add(ItemKind.Upgrade, Content.FirstStationUpgrade + i, rack, new Vector3((5.5f - i) * 0.225f, 0.05f, 0.03f), emblems[i].Item1, emblems[i].Item2);
            for (int i = 0; i < 24; i++) // both wings: the inventory, each place marked by its own socket
            {
                Vector3 place = Wing(i % 12, 4, Step, i < 12 ? Side : -0.62f);
                stored.Add(Add(ItemKind.Stored, i, rack, place + Vector3.up * 0.04f, null, 0.75f));
                var pad = Object.Instantiate(view.padModel, rack);
                pad.transform.localPosition = place;
                pad.transform.localScale = Vector3.one * 0.85f;
                pad.SetActive(true);
            }

            for (int i = 0; i < 2; i++)
            {
                plinths[i] = Object.Instantiate(view.bandModel, view.transform); // the ring weapons stand in, shelf size
                Collar(plinths[i].transform, view.glow);
                view.Tint(plinths[i], new Color(0.06f, 1f, 1f));
                beams[i] = Draw.Line(view.transform, view.glow, 0.0025f);
                beams[i].startColor = new Color(0.05f, 0.75f, 0.9f, 0.5f); // fades out
                beams[i].endColor = new Color(0.05f, 0.75f, 0.9f, 0f);
                marks[i] = Draw.Circle(view.transform, view.glow, 0.011f, 0.0022f, new Color(0.05f, 0.75f, 0.9f, 0.8f), Quaternion.identity, 32);
            }
        }

        /// <summary>A place on one wing's three shelves (heights as in shop_bench), filled row by row from the top.</summary>
        static Vector3 Wing(int i, int across, float step, float left) =>
            new Vector3(left - i % across * step, 0.711f - i / across * 0.24f, -0.17f);

        ShopItem Add(ItemKind kind, int index, Transform bench, Vector3 at, GameObject template, float scale, Color colour = default)
        {
            var item = new ShopItem
            {
                Kind = kind, Index = index, Node = Ui.Node(kind.ToString(), bench, at), Scale = scale, Colour = colour,
                Screen = bench == defense.shopBench ? Armoury : Store,
            };
            if (template != null)
            {
                item.Model = Object.Instantiate(template, item.Node);
                item.Model.SetActive(true);
                item.Model.transform.localPosition = Vector3.zero;
            }
            items.Add(item);
            if (at.y < 0.1f && kind != ItemKind.FrameDial && kind != ItemKind.TierDial) // goods on the bench top stand in a charging socket
            {
                var pad = Object.Instantiate(view.padModel, bench);
                pad.transform.localPosition = new Vector3(at.x, 0f, at.z);
                pad.SetActive(true);
            }
            return item;
        }

        /// <summary>The thing under this hand, if any.</summary>
        public ShopItem Near(Vector3 hand, float reach = 0.075f)
        {
            ShopItem best = null;
            foreach (var item in items)
            {
                if (item.Kind == ItemKind.Stored && item.Part == null) continue;
                float d = Vector3.Distance(hand, item.Node.position);
                if (d < reach) { reach = d; best = item; }
            }
            return best;
        }

        /// <summary>Follow one empty hand: what it reaches for or points at is described; true while it points at a button.</summary>
        public bool Point(int i, Vector3 at, Vector3 direction, bool busy)
        {
            var before = hovered[i];
            hovered[i] = null;
            pressing[i] = null;
            beam[i] = null;
            if (busy) return false;
            foreach (var screen in new[] { Armoury, Store })
                if (screen.Over(at, direction, out var hit)) { pressing[i] = screen; beam[i] = hit; screen.Idle = 0f; return true; }

            var best = Near(at, 0.1f);
            if (best == null)
            {
                float miss = float.MaxValue;
                foreach (var item in items)
                {
                    if (item.Kind == ItemKind.Stored && item.Part == null) continue;
                    Vector3 to = item.Node.position + item.Node.up * 0.03f - at;
                    float along = Vector3.Dot(to, direction);
                    if (along < 0.05f || along > 2.2f) continue;
                    float off = (to - direction * along).magnitude;
                    if (off > 0.03f + 0.02f * along || off > miss) continue;
                    miss = off;
                    best = item;
                }
                if (best != null) beam[i] = best.Node.position + best.Node.up * 0.03f;
            }
            if (best == null) return false;
            hovered[i] = best;
            best.Screen.Selected = best;
            best.Screen.Idle = 0f;
            if (best != before) defense.Sim.Events.Add(new Fx(FxKind.Click, at));
            return false;
        }

        /// <summary>The item the hand is about to buy from a screen, with the button pushed in.</summary>
        public ShopItem Press(int i)
        {
            if (pressing[i] == null) return null;
            pressing[i].Press();
            defense.Sim.Events.Add(new Fx(FxKind.Click, pressing[i].ButtonPosition));
            return pressing[i].Selected;
        }

        public void Refresh(DefenseView view, float dt)
        {
            Stock(view);
            foreach (var screen in new[] { Armoury, Store })
            {
                bool holding = defense.Hands[0].Holding || defense.Hands[1].Holding;
                screen.Idle = holding ? 0f : screen.Idle + dt;
                if (screen.Idle > 4f) screen.Selected = null; // time enough to reach the button, then back to the prompt
                if (screen.Selected != null && screen.Selected.Kind == ItemKind.Stored && screen.Selected.Part == null) screen.Selected = null;
            }
            if (!described.Equals((Armoury.Selected, Store.Selected)))
            {
                described = (Armoury.Selected, Store.Selected);
                Armoury.Show(Armoury.Selected == null ? Overview() : Describe(Armoury.Selected));
                Store.Show(Store.Selected == null ? NextRound() : Describe(Store.Selected));
                foreach (Transform cell in Store.Foes) view.Tint(cell.gameObject, Color.clear, 0f, 0.5f); // lit at the edge, as a picture of them
            }
            foreach (var screen in new[] { Armoury, Store })
                screen.Step(dt, defense.Sim.Flux, pressing[0] == screen || pressing[1] == screen);

            foreach (var item in items)
            {
                if (item.Model == null) continue;
                item.Glow = Mathf.MoveTowards(item.Glow, hovered[0] == item || hovered[1] == item ? 1f : item.Screen.Selected == item ? 0.75f : 0f, dt * 7f);
                item.Model.transform.localScale = Vector3.one * (item.Scale * (1f + 0.15f * item.Glow));
                // What you point at lifts off its stand and turns a little, to show itself.
                if (item.Kind != ItemKind.FrameDial && item.Kind != ItemKind.TierDial)
                {
                    item.Model.transform.localPosition = Vector3.up * (0.018f * item.Glow * (1f + 0.25f * Mathf.Sin(Time.time * 2.4f)));
                    item.Model.transform.localRotation = Quaternion.AngleAxis(item.Glow * 24f * Mathf.Sin(Time.time * 1.1f), Vector3.up);
                }
                view.Tint(item.Model, item.Colour, 0f, item.Glow);
            }
            for (int i = 0; i < 2; i++) // a lit ring on the shelf under whatever its screen describes
            {
                var chosen = (i == 0 ? Armoury : Store).Selected;
                bool on = chosen != null && chosen.Kind != ItemKind.FrameDial && chosen.Kind != ItemKind.TierDial;
                lit[i] = on ? Mathf.MoveTowards(lit[i], 1f, dt * 6f) : 0f;
                plinths[i].SetActive(on);
                if (!on) continue;
                view.Glare(plinths[i].transform.position, new Color(0.02f, 0.5f, 0.7f), 0.17f);
                Vector3 local = chosen.Node.localPosition;
                var foot = chosen.Node.parent.TransformPoint(new Vector3(local.x, local.y < 0.1f ? 0.014f : local.y - (chosen.Kind == ItemKind.Stored ? 0.036f : -0.004f), local.z));
                plinths[i].transform.SetPositionAndRotation(foot + (local.y < 0.1f ? Vector3.zero : Vector3.up * 0.024f), chosen.Node.parent.rotation * Quaternion.Euler(local.y < 0.1f ? 0f : 17f, 0f, 0f)); // tipped to you on a shelf
                plinths[i].transform.localScale = Vector3.one * (0.135f * Mathf.Lerp(0.6f, 1f, lit[i]) * (1f + 0.02f * Mathf.Sin(Time.time * 5f)));
            }
            for (int i = 0; i < 2; i++)
            {
                beams[i].enabled = marks[i].enabled = beam[i].HasValue;
                if (!beam[i].HasValue) continue;
                beams[i].SetPosition(0, defense.Hands[i].At + defense.Hands[i].Facing * Vector3.forward * 0.08f);
                // A short pointer at the hand and a ring on the target; nothing is drawn across the screen between them.
                Vector3 to = beam[i].Value - defense.Hands[i].At;
                beams[i].SetPosition(1, defense.Hands[i].At + to.normalized * Mathf.Min(0.24f, to.magnitude));
                marks[i].transform.SetPositionAndRotation(beam[i].Value, Quaternion.FromToRotation(Vector3.up, -to));
            }
        }

        /// <summary>Lay out what the choice of frame, core and tier puts on sale, and what is in store.</summary>
        void Stock(DefenseView view)
        {
            var sim = defense.Sim;
            Tier = Mathf.Clamp(Tier, 1, sim.TierOnSale);
            var carried = (defense.Hands[0].Part, defense.Hands[1].Part);
            var now = (sim.Flux, sim.Wave * 8 + (int)sim.Phase, (int)Frame, (int)Core, Tier, sim.Inventory.Count, sim.Purchases,
                       (carried.Item1 != null ? 1 : 0) + (carried.Item2 != null ? 2 : 0));
            if (now.Equals(known)) return;
            known = now;
            described = (new ShopItem(), null); // prices or stock moved: describe again

            for (int i = 0; i < slots.Length; i++)
            {
                slots[i].Index = i < 6 ? Content.Id((Boost)i, Frame) : Content.Id(Boost.Potency + (i - 6), Core);
                slots[i].Kind = Sim.IsPart(slots[i].Index) ? ItemKind.Part : ItemKind.Upgrade;
                if (i >= 6) slots[i].Colour = Content.CoreColours[(int)Core];
            }
            foreach (var item in items)
                if (item.Kind == ItemKind.Core) item.Node.localScale = Vector3.one * (item.Index == (int)Core ? 1.35f : 1f);

            int shelf = 0;
            sorted.Clear();
            sorted.AddRange(sim.Inventory);
            sorted.Sort(Order);
            foreach (var part in sorted)
            {
                if (shelf == stored.Count) break; // shortcut: 24 on show, add pages if anyone hoards more
                if (part == carried.Item1 || part == carried.Item2) continue;
                Shelve(view, stored[shelf++], part);
            }
            for (; shelf < stored.Count; shelf++) Shelve(view, stored[shelf], null);
        }

        /// <summary>Kept in order: by the weapon or core a part fits, then by slot, best first.</summary>
        static int Order(Part a, Part b)
        {
            Upgrade x = Content.Upgrades[a.Upgrade], y = Content.Upgrades[b.Upgrade];
            int first = (x.Frame < 0 ? 100 + x.Core : x.Frame).CompareTo(y.Frame < 0 ? 100 + y.Core : y.Frame);
            return first != 0 ? first : x.Boost != y.Boost ? x.Boost.CompareTo(y.Boost) : b.Tier.CompareTo(a.Tier);
        }

        static void Shelve(DefenseView view, ShopItem item, Part part)
        {
            if (item.Part == part && (part == null) == (item.Model == null)) return;
            item.Part = part;
            if (item.Model != null) Ui.Discard(item.Model);
            item.Model = null;
            if (part == null) return;
            item.Model = view.PartModel(part, item.Node);
            int core = Content.Upgrades[part.Upgrade].Core;
            item.Colour = core >= 0 ? Content.CoreColours[core] : Color.clear;
        }

        // ---------------------------------------------------------------- what the screens say

        /// <summary>A low wall of light round the ring, fading upwards: the shelves are near eye level, where a flat ring is only a line.</summary>
        static void Collar(Transform ring, Material glow)
        {
            const int sides = 40;
            var points = new Vector3[(sides + 1) * 3];
            var colours = new Color[points.Length];
            var faces = new List<int>();
            for (int i = 0; i <= sides; i++)
                for (int k = 0; k < 3; k++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    points[i * 3 + k] = new Vector3(Mathf.Cos(a) * 0.56f, k == 0 ? 0f : k == 1 ? 0.03f : 0.1f, Mathf.Sin(a) * 0.56f);
                    colours[i * 3 + k] = new Color(1f, 1f, 1f, k == 0 ? 1f : k == 1 ? 0.45f : 0f);
                    if (i < sides && k < 2) { int q = i * 3 + k; faces.AddRange(new[] { q, q + 1, q + 4, q, q + 4, q + 3 }); }
                }
            var wall = new GameObject("Collar", typeof(MeshFilter), typeof(MeshRenderer));
            wall.transform.SetParent(ring, false);
            wall.GetComponent<MeshFilter>().sharedMesh = new Mesh { vertices = points, colors = colours, uv = new Vector2[points.Length], triangles = faces.ToArray() };
            wall.GetComponent<MeshRenderer>().sharedMaterial = glow;
        }

        static string Fits(Upgrade upgrade) => upgrade.Frame >= 0 ? TurretRegistry.All[upgrade.Frame].Name.ToUpperInvariant() : Content.CoreNames[upgrade.Core].ToUpperInvariant() + " CORE";

        static string Family(Core core) => Families[System.Array.IndexOf(CoreShelves, core) / 3];

        Readout Overview() => new Readout { Kind = "ARMOURY", Price = -1, Prompt = "SELECT OR GRAB AN ITEM\nTO INSPECT" };

        Readout NextRound()
        {
            var sim = defense.Sim;
            var counts = new Dictionary<EnemyKind, int>();
            int marked = 0;
            foreach (var s in sim.Composition(sim.Wave))
            {
                counts.TryGetValue(s.Kind, out int n);
                counts[s.Kind] = n + 1;
                if (s.Trait != Trait.Standard) marked++;
            }
            var foes = new List<(GameObject, string, int)>();
            bool boss = sim.Wave % 5 == 0;
            if (boss) foes.Add((view.bossModels[BossRegistry.For(sim.Wave).Hull], BossRegistry.For(sim.Wave).Name, 1));
            foreach (var pair in counts) foes.Add((view.enemyModels[(int)pair.Key], EnemyRegistry.Of(pair.Key).Name, pair.Value));
            foes.Sort((a, b) => b.Item3.CompareTo(a.Item3));
            if (boss) foes.Sort((a, b) => (b.Item2 == BossRegistry.For(sim.Wave).Name).CompareTo(a.Item2 == BossRegistry.For(sim.Wave).Name));
            string foot = "";
            foreach (Augment a in System.Enum.GetValues(typeof(Augment)))
                if (sim.Has(a)) foot += (foot == "" ? "" : ",  ") + AugmentRegistry.All[(int)a].Name;
            foot = (marked > 0 ? $"<color=#FFB347>{marked} WITH TRAITS</color>     " : "") + (foot == "" ? "NO AUGMENTS YET" : "AUGMENTS  " + foot);
            return new Readout { Kind = "WAVE BRIEFING", Name = sim.Run.Mode == Mode.Sector ? $"WAVE {sim.Wave} OF {Balance.Waves}" : $"WAVE {sim.Wave}", Foes = foes.ToArray(), Foot = foot, Ready = sim.Phase == Phase.Build, Price = -1 };
        }

        /// <summary>A frame's three figures, with what an upgrade would add to them.</summary>
        (string, string, float, float)[] Bars(TurretKind frame, Boost? boost = null, int tier = 1)
        {
            (string, string, float, float) Row(string name, float now, float share, float full, string unit)
            {
                float more = now * share * tier;
                return (name, $"{now:0}{unit}" + (more > 0f ? $" <size=80%><color=#59E0FF>+{more:0.#}</color></size>" : ""), now / full, more / full);
            }
            var stats = TurretRegistry.Of(frame);
            // A volley is three missiles, a wing two drones (SimCombat). Rate parts mend the dome and the tether instead.
            int volley = frame == TurretKind.Missile ? 3 : frame == TurretKind.Drone || frame == TurretKind.Repair ? 2 : 1;
            bool mends = frame == TurretKind.Aegis || frame == TurretKind.Siphon || frame == TurretKind.Stasis;
            float perSecond = stats.Damage / stats.Interval * volley * (Core == Core.Kinetic ? 1.25f : 1f) * (1f + 0.12f * defense.Sim.Count(Boost.Calibration));
            var damage = Row("DAMAGE", perSecond, boost == Boost.Damage ? 0.35f : boost == Boost.Rate && !mends ? 0.2f : boost == Boost.CoreDamage ? 0.25f : 0f, 45f, "/s");
            if (frame == TurretKind.Repair) damage.Item1 = "REPAIR";
            if (frame == TurretKind.Laser && boost == null) damage.Item2 = $"{perSecond:0} to {perSecond * 4f:0}/s"; // it heats up
            return new[]
            {
                damage,
                Row("RANGE", stats.Range, boost == Boost.Range ? 0.15f : 0f, 64f, "m"),
                Row("TOUGHNESS", stats.Health, boost == Boost.Armour ? 0.3f : 0f, 220f, ""),
            };
        }

        Readout Describe(ShopItem item)
        {
            var sim = defense.Sim;
            bool between = sim.Phase == Phase.Build;
            Readout For(string kind, string name, string text, int price, string action, bool open = true, (string, string, float, float)[] stats = null)
            {
                bool can = open && price <= sim.Flux;
                return new Readout { Kind = kind, Name = name.ToUpperInvariant(), Text = text, Price = price, Stats = stats, Can = can,
                    Action = can ? action : open ? "NOT ENOUGH FLUX" : "BETWEEN ROUNDS" };
            }
            Readout Owned(string kind, string name, string text, (string, string, float, float)[] stats = null) =>
                new Readout { Kind = kind, Name = name.ToUpperInvariant(), Text = text, Price = -1, Stats = stats, Action = "OWNED" };

            var upgrade = item.Index < Content.Upgrades.Length ? Content.Upgrades[item.Index] : null;
            switch (item.Kind)
            {
                case ItemKind.Weapon:
                    var frame = (TurretKind)item.Index;
                    return For(TurretRegistry.Of(frame).Class, TurretRegistry.Of(frame).Name, $"{TurretRegistry.Of(frame).Role}\n<size=85%>{Content.CoreNames[(int)Core]} CORE FITTED: {char.ToLowerInvariant(Content.CoreText[(int)Core][0])}{Content.CoreText[(int)Core].Substring(1)}.</size>", sim.Cost(frame, Core), "BUY", true, Bars(frame));
                case ItemKind.Core:
                    if (item.Index == (int)Core) return new Readout { Kind = Family((Core)item.Index) + " CORE", Name = Content.CoreNames[item.Index], Text = Content.CoreText[item.Index], Price = -1, Action = "EQUIPPED" };
                    var core = For($"{Family((Core)item.Index)} CORE   ADDED TO EACH WEAPON", Content.CoreNames[item.Index], Content.CoreText[item.Index], 0, "EQUIP");
                    core.Price = Content.CoreCost[item.Index];
                    core.Text += "\n<size=85%>Or lift it off the shelf and press it into a weapon that stands.</size>";
                    return core;
                case ItemKind.Shield:
                    return For("BARRICADE", "Nanoshield", "Lock it anywhere. Enemies must path round it.", Balance.ShieldCost, "BUY", true, new[] { ("TOUGHNESS", $"{Balance.ShieldHealth:0}", 0.8f, 0f), ("SIZE", "4 x 4m", 0.9f, 0f) });
                case ItemKind.Charge: return For("DEMOLITION", "C4 charge", "Stick it on a weapon or shield, then press the detonator. No refund.", sim.ChargeCost, "BUY");
                case ItemKind.Emp: return For("THROWN TRAP", "EMP mine", "Floats where you leave it. Strips shields and plates, and stuns machines.", Balance.EmpCost, "BUY", true, new[] { ("RADIUS", $"{Sim.EmpRadius:0}m", 0.6f, 0f), ("STUN", "2s", 0.5f, 0f) });
                case ItemKind.Gun:
                    var gun = (Gun)item.Index;
                    var def = WeaponRegistry.Of(gun);
                    float rate = 1f / (def.Delay + (def.Action == Trigger.Charge ? def.ChargeTime : def.Action == Trigger.Pump ? 0.5f : 0f));
                    var figures = new[] { ("DAMAGE", (def.Pellets > 1 ? def.Pellets + " x " : "") + $"{sim.ShotDamage(gun):0.#}", def.Damage * def.Pellets / 60f, 0f), ("FIRE RATE", $"{rate:0.0}/s", rate / 10f, 0f) };
                    if (sim.Equipped == gun) return Owned(def.Class + "   ON YOUR BACK", def.Name, def.Role, figures);
                    if (!sim.Owned[item.Index]) return For(def.Class, def.Name, def.Role, def.Cost, "BUY", between, figures);
                    return new Readout { Kind = def.Class, Name = def.Name.ToUpperInvariant(), Text = def.Role, Price = -1, Stats = figures, Can = true, Action = "EQUIP" };
                case ItemKind.Ammo:
                    var loads = new[] { ("POWER", $"{sim.GunTier} of 4", sim.GunTier / 4f, sim.GunTier < 4 ? 0.25f : 0f) };
                    return sim.GunTier < 4 ? For("YOUR GUNS", $"Gun loads mark {sim.GunTier + 1}", "Every gun and the saber hit harder.", sim.GunUpgradeCost, "INSTALL", between, loads)
                        : Owned("YOUR GUNS", "Gun loads mark 4", "As good as they get.", loads);
                case ItemKind.Part:
                    var bars = upgrade.Frame >= 0 ? Bars((TurretKind)upgrade.Frame, upgrade.Boost, Tier) : Bars(Frame, Boost.CoreDamage, Tier);
                    return For($"{Fits(upgrade)} PART   TIER {Tier} OF {sim.TierOnSale}", upgrade.Name, upgrade.Text, sim.Price(item.Index, Tier), "BUY", between, bars);
                case ItemKind.Upgrade:
                    var count = new[] { ("INSTALLED", $"{sim.Count(item.Index)} of {Mathf.Min(upgrade.Cap, 5)}", (float)sim.Count(item.Index) / Mathf.Min(upgrade.Cap, 5), 0f) };
                    return sim.Count(item.Index) < upgrade.Cap ? For("STATION UPGRADE", upgrade.Name, upgrade.Text, sim.Price(item.Index), "INSTALL", between, count)
                        : Owned("STATION UPGRADE", upgrade.Name, upgrade.Text, count);
                case ItemKind.Stored:
                    var kept = Content.Upgrades[item.Part.Upgrade];
                    var use = kept.Frame >= 0 ? Bars((TurretKind)kept.Frame, kept.Boost, item.Part.Tier) : Bars(Frame, Boost.CoreDamage, item.Part.Tier);
                    return new Readout { Kind = $"SPARE {Fits(kept)} PART   TIER {item.Part.Tier}", Name = kept.Name.ToUpperInvariant(), Text = kept.Text, Price = -1, Stats = use, Can = true, Action = "TAKE" };
                case ItemKind.FrameDial: return new Readout { Kind = "SELECTOR", Name = "PARTS FOR", Text = $"{TurretRegistry.Of(Frame).Label}\nGrip and twist to change the weapon.", Price = -1 };
                default: return new Readout { Kind = "SELECTOR", Name = $"TIER {Tier} OF {sim.TierOnSale}", Text = "Grip and twist. Better tiers arrive at rounds 5 and 10.", Price = -1 };
            }
        }
    }
}
