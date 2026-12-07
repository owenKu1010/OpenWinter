using System.Globalization;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 643 item 2 (Furious Inhalation, Races of the Dragon p.102, and the like), tabletop rules only: <see cref="Table"/>.
/// While a creature's integer local (column Local) is not 0, a hit with its natural weapon of a kind (Kind: the fork_natural
/// Kind word such as bite, or natural for any) deals Dice (NdM) more of an energy: Type (Acid, Cold, Electrical, Fire, Sonic,
/// Divine, Magical, Negative, Positive), or, when the column TypeLocal names an integer local of the creature's that is above
/// 0, the DAMAGE_TYPE_* it holds. While (optional, ';' between) names what must be on the creature: rage (the barbarian rage)
/// or spells.2da rows whose effect it has, any one; once none is, the Local is removed. The dice are not multiplied on a
/// critical hit (DMG p.224).
/// </summary>
public static class ForkNaturalEnergy
{
    public const string Table = "fork_natural_energy";

    sealed record Row(string Local, string Kind, int Count, int Faces, int Type, string TypeLocal, string[] While, int Flat, bool SaveHalf, string NotKind);

    static IEnumerable<Row> Rows(World w)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            string Cell(string column) => t.ColumnIndex(column) < 0 || t.IsEmpty(r, column) ? "" : t.Get(r, column).Trim();
            var dice = Cell("Dice").ToLowerInvariant().Split('d');
            if (Cell("Local") is not { Length: > 0 } local || dice.Length != 2
                || !int.TryParse(dice[0], NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count < 1
                || !int.TryParse(dice[1], NumberStyles.None, CultureInfo.InvariantCulture, out int faces) || faces < 2) continue;
            int type = ForkBonuses.DamageTypes.FirstOrDefault(d => d.Name.Equals(Cell("Type"), StringComparison.OrdinalIgnoreCase)).Type;
            if (type == 0) type = CombatK.DamageFire;
            yield return new(local, Cell("Kind"), Math.Min(count, 50), faces, type, Cell("TypeLocal"),
                Cell("While").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                int.TryParse(Cell("Flat"), NumberStyles.None, CultureInfo.InvariantCulture, out int flat) ? flat : 0,
                Cell("SaveHalf").Equals("Will", StringComparison.OrdinalIgnoreCase), Cell("NotKind"));
        }
    }

    static bool Holds(Creature c, string[] needs) => needs.Length == 0 || needs.Any(x =>
        x.Equals("rage", StringComparison.OrdinalIgnoreCase) ? ForkRage.Raging(c)
        : int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out int spell) && c.Effects.Any(e => e.SpellId == spell));

    static void End(Creature c, string local)
    {
        if (c.Locals.Ints.Remove(local)) c.Locals.Touch(local);
    }

    /// <summary>About once a second: what has run out (the rage is over) is switched off.</summary>
    public static void Sync(World w, Creature c)
    {
        if (c.Locals.Ints.Count == 0) return;
        foreach (var row in Rows(w))
            if (c.Locals.Ints.GetValueOrDefault(row.Local) != 0 && !Holds(c, row.While)) End(c, row.Local);
    }

    /// <summary>The extra energy this hit deals, by damage type.</summary>
    public static List<(int Type, int Amount)> Hit(World w, Creature c, Item? weapon, bool creatureWeapon, IDice dice, Creature? target = null)
    {
        var extra = new List<(int, int)>();
        if (c.Locals.Ints.Count == 0 || !creatureWeapon && !NaturalWeapons.CountsAs(weapon) || !ForkClassRules.Pnp(w)) return extra;
        foreach (var row in Rows(w))
        {
            if (c.Locals.Ints.GetValueOrDefault(row.Local) == 0) continue;
            if (!Holds(c, row.While)) { End(c, row.Local); continue; }
            if (!ForkTemplates.SpreadHitMatches(row.Kind, weapon, creatureWeapon: true, c)) continue;
            if (row.NotKind.Length > 0 && ForkTemplates.SpreadHitMatches(row.NotKind, weapon, creatureWeapon: true, c)) continue;
            int type = row.TypeLocal.Length > 0 && c.Locals.Ints.GetValueOrDefault(row.TypeLocal) is > 0 and var own ? own : row.Type;
            int amount = dice.Roll(row.Count, row.Faces) + row.Flat;
            // request 780: a Will save (10 + half Hit Dice + Charisma) halves it, as for a lich's touch
            if (row.SaveHalf && target != null && w.System<CombatSystem>().SavingThrow(target, NwRules.SaveWill, 10 + c.TotalLevel / 2 + CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha), NwRules.SaveTypeNegative, c) != 0)
                amount = Math.Max(1, amount / 2);
            extra.Add((type, amount));
        }
        return extra;
    }
}
