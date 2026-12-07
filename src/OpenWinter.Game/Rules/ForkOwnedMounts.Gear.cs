using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 705, what a bought mount wears and carries (PHB): a saddle, saddlebags, bit and bridle (rows of fork_saddle.2da) and
/// barding (a row of armor.2da at four times the price for a Large mount, twice for a Medium one, a Large one's twice as heavy).
/// None of it is an item. It carries luggage with bags or a pack saddle; past its light load it is slowed, past its heavy load
/// it doesn't move.
/// </summary>
public sealed partial class ForkOwnedMounts
{
    public const string SaddleTable = "fork_saddle";
    public const string GearTag = "OW_MOUNT_GEAR", LoadTag = "OW_MOUNT_LOAD";
    const int LargeSize = 4;

    /// <summary>Armour kinds by armor.2da row (the armour's AC bonus), 1 to 8.</summary>
    static readonly string[] BardingNames = ["", "棉甲马铠", "皮甲马铠", "镶嵌皮甲马铠", "鳞甲马铠", "链甲马铠", "板条甲马铠", "半身甲马铠", "全身甲马铠"];

    public static string GearName(World w, string kind, int row)
    {
        if (row < 0) return "";
        if (kind == "barding") return row < BardingNames.Length ? BardingNames[row] : "";
        var t = w.Resources.TwoDA(SaddleTable);
        return Cell(t, row, "Name") is { Length: > 0 } n ? n : Cell(t, row, "Label");
    }

    /// <summary>A mount that needs an exotic saddle: fork_mountshop Exotic, else any with a HD cell (the beasts).</summary>
    static bool NeedsExotic(World w, int row) =>
        Cell(Shop(w), row, "Exotic") is { Length: > 0 } e ? e == "1" : Cell(Shop(w), row, "HD").Length > 0;

    static bool Large(World w, int row) => Cell(Shop(w), row, "Size").Equals("L", StringComparison.OrdinalIgnoreCase);

    static string SlotOf(TwoDA t, int row) => Cell(t, row, "Slot").ToUpperInvariant() is { Length: > 0 } s ? s.ToLowerInvariant() : "saddle";

    /// <summary>The price in gold of a piece of gear for a mount of that shop row; null when it isn't sold for it.</summary>
    public static int? GearPrice(World w, int mountRow, string kind, int row)
    {
        if (kind == "barding")
        {
            var armour = w.Resources.TwoDA("armor");
            if (row < 1 || row >= BardingNames.Length || row >= armour.RowCount || !int.TryParse(Cell(armour, row, "COST"), out int cost)) return null;
            return cost * (Large(w, mountRow) ? 4 : 2);
        }
        var t = w.Resources.TwoDA(SaddleTable);
        if (row < 0 || row >= t.RowCount || SlotOf(t, row) != kind) return null;
        if (Number(t, row, "Exotic") == 1 != NeedsExotic(w, mountRow) && kind == "saddle") return null;
        if (int.TryParse(Cell(t, row, "Price"), out int gp)) return gp;
        return int.TryParse(Cell(t, row, "PriceCp"), out int cp) ? cp / 100 : null;
    }

    /// <summary>Buys and puts on a piece of gear; what it replaces is thrown away.</summary>
    public static int BuyGear(World w, Creature owner, int id, string kind, int row)
    {
        if (!On(w)) return Classic;
        var mounts = Of(owner);
        if (mounts.FirstOrDefault(m => m.Id == id) is not { } record) return NoSuchMount;
        if (IsYoung(w, record.Row) || record.Legacy) return NotSuited;
        if (GearPrice(w, record.Row, kind, row) is not { } price) return NoSuchRow;
        if (owner.Gold < price) return NoMoney;
        switch (kind)
        {
            case "saddle": record.Saddle = row; break;
            case "bags": record.Bags = row; break;
            case "bridle": record.Bridle = row; break;
            case "barding": record.Barding = row; break;
            default: return NoSuchRow;
        }
        if (price > 0) w.Inventory.AddGold(owner, -price);
        Save(w, owner, mounts);
        if (Live(w, owner, id) is { } body) Fit(w, body, record);
        return Done;
    }

    public static bool CarriesLuggage(World w, Mount m)
    {
        var t = w.Resources.TwoDA(SaddleTable);
        return m.Bags >= 0 && Number(t, m.Bags, "Bags") == 1 || m.Saddle >= 0 && Number(t, m.Saddle, "Bags") == 1;
    }

    /// <summary>Opens the luggage of the following mount: Done, or why not.</summary>
    public static int OpenLuggage(World w, Creature owner, int id)
    {
        if (!On(w)) return Classic;
        if (Of(owner).FirstOrDefault(m => m.Id == id) is not { } record) return NoSuchMount;
        if (Live(w, owner, id) is not { IsDead: false } body || body.Area != owner.Area) return NotNow;
        if (!CarriesLuggage(w, record)) return NotSuited;
        w.System<Requests.ContainerService>().ShowCreature(owner, body);
        return Done;
    }

    /// <summary>The most a creature of this Strength carries (PHB table 9-1, its heavy load), in pounds.</summary>
    static int HeavyForStrength(int str)
    {
        int[] table = [0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 115, 130, 150, 175, 200, 230, 260, 300, 350, 400, 460, 520, 600, 700, 800, 920, 1040, 1200, 1400];
        if (str < table.Length) return table[Math.Max(0, str)];
        int times = 1;
        while (str >= table.Length) { str -= 10; times *= 4; }
        return table[str] * times;
    }

    /// <summary>Light and heavy load in pounds: the shop row's, else by the creature's Strength as a quadruped.</summary>
    public static (int Light, int Heavy) Loads(World w, Creature body, int row)
    {
        int light = Number(Shop(w), row, "LightLoad"), heavy = Number(Shop(w), row, "HeavyLoad");
        if (light > 0 && heavy > 0) return (light, heavy);
        double by = body.Size >= 5 ? 6 : body.Size == 4 ? 3 : body.Size == 3 ? 1.5 : 1;
        heavy = (int)(HeavyForStrength(CreatureRules.AbilityScore(w, body, NwRules.AbilityStr)) * by);
        return (heavy / 3, heavy);
    }

    /// <summary>Tenths of pounds the mount bears: its luggage, saddle gear and barding.</summary>
    static int Borne(World w, Creature body, Mount m)
    {
        int tenths = CreatureRules.CarriedWeight(w, body);
        var gear = w.Resources.TwoDA(SaddleTable);
        foreach (int row in new[] { m.Saddle, m.Bags, m.Bridle })
            if (row >= 0) tenths += Number(gear, row, "Weight") * 10;
        if (m.Barding > 0) tenths += Number(w.Resources.TwoDA("armor"), m.Barding, "WEIGHT") * (Large(w, m.Row) ? 2 : 1);
        return tenths;
    }

    /// <summary>Lays on the creature what its barding and load do to it.</summary>
    static void Fit(World w, Creature body, Mount m)
    {
        var k = EffectConstants.Of(w);
        var wanted = new List<Effect>();
        Effect New(string tag, string type, params int[] ints)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = body.Id, SpellId = -1, Tag = tag };
            for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
            return e;
        }
        if (m.Barding > 0)
        {
            var armour = w.Resources.TwoDA("armor");
            int ac = Number(armour, m.Barding, "ACBONUS", m.Barding), maxDex = Number(armour, m.Barding, "DEXBONUS", 100), check = Math.Abs(Number(armour, m.Barding, "ACCHECK"));
            ac -= Math.Max(0, CreatureRules.AbilityModifier(w, body, NwRules.AbilityDex) - maxDex);
            if (ac != 0) wanted.Add(New(GearTag, ac > 0 ? "AC_INCREASE" : "AC_DECREASE", Math.Abs(ac), NwRules.AcArmour));
            if (check > 0)
                foreach (int skill in new[] { Skills.SkillIds.Hide, Skills.SkillIds.MoveSilently, Skills.SkillIds.Tumble })
                    wanted.Add(New(GearTag, "SKILL_DECREASE", skill, check));
        }
        var (light, heavy) = Loads(w, body, m.Row);
        int borne = Borne(w, body, m);
        int slow = borne > heavy * 10 ? 99 : borne > light * 10 || m.Barding >= 4 ? 30 : 0;   // PHB: medium or heavy armour and loads slow by about a third
        if (slow > 0) wanted.Add(New(LoadTag, "MOVEMENT_SPEED_DECREASE", slow));

        var sys = w.System<EffectSystem>();
        var have = body.Effects.Where(e => e.Tag is GearTag or LoadTag).ToList();
        foreach (var e in wanted)
        {
            var same = have.FirstOrDefault(h => h.Tag == e.Tag && h.Type == e.Type && h.Ints.Take(2).SequenceEqual(e.Ints.Take(2)));
            if (same != null) { have.Remove(same); continue; }
            sys.Apply(e, k.Permanent, body, 0);
        }
        foreach (var stale in have) sys.RemoveOnly(body, stale);
    }
}
