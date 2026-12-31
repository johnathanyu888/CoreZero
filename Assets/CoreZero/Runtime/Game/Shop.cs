using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CoreZero
{
    public enum ItemKind { Weapon, Core, Shield, Charge, Part, Upgrade, Scattergun, Ammo, Stored, FrameDial, TierDial }

    public class ShopItem
    {
        public ItemKind Kind;
        public int Index;       // frame, core or upgrade id
        public Part Part;       // for stored parts
        public Transform Node;
        public GameObject Model;
        public TextMeshPro Label;
    }

    /// <summary>
    /// The two benches: everything for sale stands on one as a thing you take, and everything you own but have
    /// not fitted stands on the other. Names and prices are printed beside each thing.
    /// </summary>
    public class Shop
    {
        public TurretKind Frame = TurretKind.Repeater;
        public Core Core = Core.Kinetic;
        public int Tier = 1;

        readonly Defense defense;
        readonly List<ShopItem> items = new List<ShopItem>();
        readonly ShopItem[] slots = new ShopItem[9];
        readonly List<ShopItem> stored = new List<ShopItem>();
        TextMeshPro title, purse, coming;
        (int, int, int, int, int, int, int, int) shown;

        public Shop(Defense owner) { defense = owner; }

        public void Build(DefenseView view)
        {
            var bench = defense.shopBench;
            for (int i = 0; i < Content.Frames; i++) // top shelf: the twelve frames
                Add(ItemKind.Weapon, i, bench, new Vector3((i - 5.5f) * 0.145f, 0.69f, -0.18f), view.turretModels[i], 0.085f, 0.015f);
            for (int i = 0; i < Content.Cores; i++) // middle shelf: cores, then wall, charge and guns
            {
                var gem = Add(ItemKind.Core, i, bench, new Vector3(-0.85f + i * 0.105f, 0.42f, -0.18f), view.partModels[5], 0.6f, 0.012f);
                view.Tint(gem.Model, Content.CoreColours[i]);
            }
            Add(ItemKind.Shield, 0, bench, new Vector3(0.18f, 0.45f, -0.18f), view.shieldModel, 0.035f, 0.015f);
            Add(ItemKind.Charge, 0, bench, new Vector3(0.38f, 0.42f, -0.18f), view.chargeModel, 0.55f, 0.015f);
            Add(ItemKind.Scattergun, 0, bench, new Vector3(0.6f, 0.42f, -0.18f), view.scattergunModel, 0.33f, 0.015f);
            Add(ItemKind.Ammo, 0, bench, new Vector3(0.82f, 0.42f, -0.18f), view.partModels[(int)Slot.Feed], 0.6f, 0.015f);
            for (int i = 0; i < slots.Length; i++) // bench top: the chosen frame's six parts and the chosen core's three
            {
                slots[i] = Add(ItemKind.Part, 0, bench, new Vector3((i - 4) * 0.2f, 0.06f, 0.02f), view.partModels[i < 6 ? i : 5], 0.62f, 0.014f);
                if (i == (int)Boost.Economy) slots[i].Model.SetActive(false); // a blueprint: the label is the thing
            }
            Add(ItemKind.FrameDial, 0, bench, new Vector3(-0.8f, 0.2f, 0.16f), view.knobModel, 1f, 0f).Node.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Add(ItemKind.TierDial, 0, bench, new Vector3(0.8f, 0.2f, 0.16f), view.knobModel, 1f, 0f).Node.localRotation = Quaternion.Euler(90f, 0f, 0f);
            title = Label(bench, new Vector3(0f, 0.22f, -0.18f), 0.022f, 1.4f);
            purse = Label(bench, new Vector3(0f, 0.9f, -0.18f), 0.035f, 1.6f);

            var rack = defense.inventoryBench;
            for (int i = 0; i < 12; i++) // bench top: station upgrades
                Add(ItemKind.Upgrade, Content.FirstStationUpgrade + i, rack, new Vector3((i - 5.5f) * 0.15f, 0.05f, 0.02f),
                    view.partModels[(int)Slot.Module], 0.45f, 0.011f);
            for (int i = 0; i < 24; i++) // shelves: the inventory
            {
                var item = Add(ItemKind.Stored, i, rack, new Vector3((i % 12 - 5.5f) * 0.145f, i < 12 ? 0.42f : 0.72f, -0.18f), null, 1f, 0.011f);
                stored.Add(item);
            }
            coming = Label(rack, new Vector3(0f, 0.95f, -0.18f), 0.026f, 1.8f);
            Label(rack, new Vector3(0f, 0.22f, -0.18f), 0.02f, 1.4f).text = "SPARE PARTS ABOVE   STATION UPGRADES BELOW";
        }

        ShopItem Add(ItemKind kind, int index, Transform bench, Vector3 at, GameObject template, float scale, float text)
        {
            var item = new ShopItem { Kind = kind, Index = index, Node = Ui.Node(kind.ToString(), bench, at) };
            if (template != null)
            {
                item.Model = Object.Instantiate(template, item.Node);
                item.Model.SetActive(true);
                item.Model.transform.localPosition = Vector3.zero;
                item.Model.transform.localScale = Vector3.one * scale;
            }
            // Shelf labels hang just in front of and below their shelf (see shop_bench in build_models.py); bench labels sit by the item.
            var label = at.y > 0.6f ? new Vector3(0f, 0.625f - at.y, -0.066f - at.z) :
                at.y > 0.3f ? new Vector3(0f, 0.325f - at.y, -0.066f - at.z) : new Vector3(0f, -0.035f, 0.075f);
            if (text > 0f) item.Label = Label(item.Node, label, text, 0.14f);
            items.Add(item);
            return item;
        }

        static TextMeshPro Label(Transform parent, Vector3 at, float height, float width)
        {
            var label = Draw.Label(parent, height, Ui.White, width: width);
            label.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(0f, 180f, 0f)); // read from the bench's front
            return label;
        }

        /// <summary>The thing under this hand, if any.</summary>
        public ShopItem Near(Vector3 hand)
        {
            ShopItem best = null;
            float reach = 0.075f;
            foreach (var item in items)
            {
                if (item.Kind == ItemKind.Stored && item.Part == null) continue;
                float d = Vector3.Distance(hand, item.Node.position);
                if (d < reach) { reach = d; best = item; }
            }
            return best;
        }

        public void Refresh(DefenseView view)
        {
            var sim = defense.Sim;
            Tier = Mathf.Clamp(Tier, 1, sim.TierOnSale);
            var carried = (defense.Hands[0].Part, defense.Hands[1].Part);
            var now = (sim.Flux, sim.Wave, (int)Frame, (int)Core, Tier, sim.Inventory.Count, sim.Purchases,
                       (carried.Item1 != null ? 1 : 0) + (carried.Item2 != null ? 2 : 0));
            if (now.Equals(shown)) return;
            shown = now;

            purse.text = $"FLUX {sim.Flux}";
            title.text = $"< {Content.FrameNames[(int)Frame]} PARTS   TIER {Tier}/{sim.TierOnSale} >\n{Content.CoreNames[(int)Core]} CORE: {Content.CoreText[(int)Core]}";
            for (int i = 0; i < slots.Length; i++)
            {
                var item = slots[i];
                item.Index = i < 6 ? Content.Id((Boost)i, Frame) : Content.Id(Boost.Potency + (i - 6), Core);
                var upgrade = Content.Upgrades[item.Index];
                bool part = Sim.IsPart(item.Index);
                item.Kind = part ? ItemKind.Part : ItemKind.Upgrade;
                int price = sim.Price(item.Index, Tier);
                Write(item.Label, upgrade.Name, part ? price : sim.Count(item.Index) < upgrade.Cap ? price : -1);
                if (item.Model.activeSelf && i >= 6) view.Tint(item.Model, Content.CoreColours[(int)Core]);
            }
            foreach (var item in items)
                switch (item.Kind)
                {
                    case ItemKind.Weapon: Write(item.Label, Content.FrameNames[item.Index], sim.Cost((TurretKind)item.Index, Core)); break;
                    case ItemKind.Core:
                        Write(item.Label, Content.CoreNames[item.Index], Content.CoreCost[item.Index], "+");
                        item.Node.localScale = Vector3.one * (item.Index == (int)Core ? 1.35f : 1f);
                        break;
                    case ItemKind.Shield: Write(item.Label, "NANOSHIELD", Balance.ShieldCost); break;
                    case ItemKind.Charge: Write(item.Label, "C4 CHARGE", sim.ChargeCost); break;
                    case ItemKind.Scattergun: Write(item.Label, "SCATTERGUN", sim.Owned[1] ? -1 : Balance.GunCost[1]); break;
                    case ItemKind.Ammo: Write(item.Label, $"GUN MK{sim.GunTier}", sim.GunTier < 4 ? sim.GunUpgradeCost : -1); break;
                    case ItemKind.Upgrade when item.Index >= Content.FirstStationUpgrade:
                        var upgrade = Content.Upgrades[item.Index];
                        Write(item.Label, $"{upgrade.Name}\n{upgrade.Text}", sim.Count(item.Index) < upgrade.Cap ? sim.Price(item.Index) : -1);
                        break;
                }

            int shelf = 0;
            foreach (var part in sim.Inventory)
            {
                if (shelf == stored.Count) break; // shortcut: 24 on show, add pages if anyone hoards more
                if (part == carried.Item1 || part == carried.Item2) continue;
                Store(view, stored[shelf++], part);
            }
            for (; shelf < stored.Count; shelf++) Store(view, stored[shelf], null);

            var text = $"ROUND {sim.Wave} OF {Balance.Waves}:";
            var counts = new Dictionary<string, int>();
            foreach (var s in sim.Composition(sim.Wave))
            {
                string name = Content.Name(s.Kind, s.Trait);
                counts.TryGetValue(name, out int n);
                counts[name] = n + 1;
            }
            int across = 0;
            foreach (var pair in counts) text += (across++ % 3 == 0 ? "\n" : "    ") + $"{pair.Value} {pair.Key}";
            coming.text = text;
        }

        static void Write(TextMeshPro label, string name, int price, string sign = "")
        {
            label.text = price < 0 ? $"{name}\nOWNED" : $"{name}\n{sign}{price}";
        }

        void Store(DefenseView view, ShopItem item, Part part)
        {
            if (item.Part == part && (part == null) == (item.Model == null)) return;
            item.Part = part;
            if (item.Model != null) Ui.Discard(item.Model);
            item.Model = null;
            item.Label.text = "";
            if (part == null) return;
            item.Model = view.PartModel(part, item.Node);
            item.Model.transform.localScale = Vector3.one * 0.6f;
            var upgrade = Content.Upgrades[part.Upgrade];
            item.Label.text = $"{upgrade.Name} {new string('I', part.Tier)}\n{(upgrade.Core >= 0 ? Content.CoreNames[upgrade.Core] : Content.FrameNames[upgrade.Frame])}";
        }
    }
}
