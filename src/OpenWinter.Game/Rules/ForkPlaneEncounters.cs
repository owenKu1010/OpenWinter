using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Natives who come upon travellers on the Outer Planes (DMG 3.5 p.161–167, the four EL 15 tables: abyssal, infernal,
/// celestial and Blessed Fields; tabletop rule PlaneTraits). Each game hour, for each area of such a plane with a player
/// in it, a chance (the module's local int OW_PLANE_ENC_CHANCE in percent, 10 when unset, below 0 never) that a group
/// rolled on one of the plane's tables turns up about 20 m from a player, hostile, with the local int OW_PLANE_ENC. No new
/// group while one is still alive there.
///
/// Which tables, as each plane's page says: Limbo abyssal or Blessed Fields; Pandemonium, the Abyss and Carceri abyssal;
/// Hades abyssal or infernal; Gehenna, Baator and Acheron infernal; Mechanus infernal or celestial; Celestia celestial;
/// Elysium celestial or Blessed Fields; Ysgard Blessed Fields; the Outlands any of the four. The area's local string
/// OW_PLANE_ENCOUNTERS (the tables' names with ";" between, or "none") overrides that.
///
/// Only the kinds the game's and the PRC's blueprints have come; a row whose creatures none exist rolls again (up to
/// three times). Not there: abyssal greater basilisk, nalfeshnee, bearded devil, hellwasp swarm, night hag, planetar,
/// ghaele, leonal, avoral, celestial charger.
/// </summary>
public sealed class ForkPlaneEncounters(World world)
{
    public const string ChanceLocal = "OW_PLANE_ENC_CHANCE", TablesLocal = "OW_PLANE_ENCOUNTERS", SpawnedLocal = "OW_PLANE_ENC";
    const int DefaultChance = 10, Hostile = 1, Tries = 3;
    const float Distance = 20f;

    /// <summary>A creature of a row: a blueprint and how many (dice of sides, plus).</summary>
    public readonly record struct Member(string ResRef, int Dice, int Sides, int Plus);
    /// <summary>A row of a table: up to which d% roll, and who.</summary>
    public readonly record struct Row(int Upto, Member[] Members);

    static Member One(string r) => new(r, 0, 0, 1);
    static Member D3(string r) => new(r, 1, 3, 0);
    static Member D4Plus2(string r) => new(r, 1, 4, 2);
    static Member Two(string r) => new(r, 0, 0, 2);

    public static readonly Dictionary<string, Row[]> Tables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["abyssal"] =
        [
            new(10, [One("tog_marilith")]),
            new(25, []),                                                        // abyssal greater basilisk
            new(50, [One("hezrou"), D3("nw_dmvrock")]),                         // + nalfeshnee
            new(70, [One("prc_sum_glabrezu"), One("nw_dmsucubus"), D3("nw_dmvrock")]),
            new(90, [D3("hezrou")]),
            new(95, [One("nw_slaaddeth")]),
            new(100, [Two("nw_slaadgray")]),
        ],
        ["infernal"] =
        [
            new(20, [One("prc_sum_cornugon")]),
            new(45, [One("prc_sum_gelugon"), D3("prc_sum_osyluth")]),           // + 2d4+3 bearded devils
            new(70, [D3("prc_sum_gelugon")]),
            new(80, []),                                                        // hellwasp swarms
            new(85, [D4Plus2("x0_form_myrmarch")]),
            new(95, [D4Plus2("prc_sum_osyluth")]),
            new(100, [One("x3_nightmare001")]),                                 // + night hag
        ],
        ["celestial"] =
        [
            new(25, [D3("true_deva")]),
            new(45, []),                                                        // planetar
            new(65, [One("nw_chound01")]),                                      // hound archon hero, and its variant
            new(85, [One("nw_ctrumpet")]),
            new(90, [D4Plus2("x0_form_myrmarch")]),
            new(100, []),                                                       // leonals, avorals
        ],
        ["blessed"] =
        [
            new(15, [D3("true_deva")]),
            new(80, []),                                                        // planetar, ghaeles, leonals, celestial charger
            new(90, []),                                                        // avorals
            new(95, [One("nw_slaaddeth")]),
            new(100, [Two("nw_slaadgray")]),
        ],
    };

    static readonly Dictionary<string, string> PlaneTables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["limbo"] = "abyssal;blessed", ["pandemonium"] = "abyssal", ["abyss"] = "abyssal", ["carceri"] = "abyssal",
        ["hades"] = "abyssal;infernal", ["gehenna"] = "infernal", ["baator"] = "infernal", ["acheron"] = "infernal",
        ["mechanus"] = "infernal;celestial", ["celestia"] = "celestial", ["elysium"] = "celestial;blessed", ["ysgard"] = "blessed",
        ["outlands"] = "abyssal;infernal;celestial;blessed",
    };

    long _hour = long.MinValue;

    /// <summary>A die (1..sides). Tests set it.</summary>
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    /// <summary>The tables an area draws on (empty: none).</summary>
    public string[] TablesOf(Area area)
    {
        string list = area.Locals.Strings.GetValueOrDefault(TablesLocal) is { Length: > 0 } own ? own
            : PlaneTables.GetValueOrDefault(ForkPlanes.Of(world, area), "");
        return list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(Tables.ContainsKey).ToArray();
    }

    public void Step()
    {
        if (!world.Pnp(PnpRule.PlaneEncounters)) return;
        long hour = world.Clock.TotalHours;
        if (_hour == long.MinValue) _hour = hour;
        if (hour == _hour) return;
        _hour = hour;
        int chance = world.Module.Locals.Ints.TryGetValue(ChanceLocal, out int set) ? set : DefaultChance;
        if (chance <= 0) return;
        foreach (var group in world.AllObjects.OfType<Creature>().Where(c => c.IsPC && !c.IsDead && c.Area != null).GroupBy(c => c.Area!).ToList())
            if (Dice(100) <= chance) Come(group.Key, group.ElementAt(Dice(group.Count()) - 1));
    }

    /// <summary>A group turns up near the player, if the area draws on tables and none is about; returns who came.</summary>
    public IReadOnlyList<Creature> Come(Area area, Creature near)
    {
        var tables = TablesOf(area);
        if (tables.Length == 0 || area.Objects.OfType<Creature>().Any(c => !c.IsDead && c.Locals.Ints.GetValueOrDefault(SpawnedLocal) != 0)) return [];
        for (int tryNo = 0; tryNo < Tries; tryNo++)
        {
            var rows = Tables[tables[Dice(tables.Length) - 1]];
            int roll = Dice(100);
            var row = rows.First(r => roll <= r.Upto);
            var came = Spawn(area, near, row);
            if (came.Count > 0) return came;
        }
        return [];
    }

    List<Creature> Spawn(Area area, Creature near, Row row)
    {
        var came = new List<Creature>();
        float angle = (float)(Dice(360) * Math.PI / 180);
        var spot = near.Position + new Vector3(MathF.Cos(angle) * Distance, MathF.Sin(angle) * Distance, 0);
        spot = area.Walkmesh.NearestWalkable(spot, Distance) ?? near.Position;
        float facing = (float)(Math.Atan2(near.Position.Y - spot.Y, near.Position.X - spot.X) * 180 / Math.PI);
        foreach (var m in row.Members)
        {
            int count = m.Plus;
            for (int i = 0; i < m.Dice; i++) count += Dice(m.Sides);
            for (int i = 0; i < count; i++)
            {
                var at = spot + new Vector3(i % 3 * 1.5f, came.Count / 3 * 1.5f, 0);
                if (Scripting.Functions.ObjectFunctions.Spawn(world, 1, m.ResRef, area, at, facing) is not Creature c) break;
                c.Faction = Hostile;
                c.Locals.Ints[SpawnedLocal] = 1;
                c.Locals.Touch(SpawnedLocal);
                came.Add(c);
            }
        }
        if (came.Count > 0 && near.IsPC) world.Output?.SendMessage(near, "Natives of this plane come upon you.");
        return came;
    }
}
