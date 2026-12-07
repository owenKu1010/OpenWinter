using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 584 (a): a dragoncrafter harvests the body parts of a dead dragon (Draconomicon, dragoncraft). fork_dragonpart.2da rows: Label, ResRef (the
/// part's item blueprint), Min and Max (how many pieces), MinAge (the least age category, <see cref="ForkDragons.Age"/>, the dragon must have; blank 0),
/// Dragon (optional: the creature's local string OW_DRAGON_KIND must be this; blank any). The dead true dragon (<see cref="ForkDragons.IsTrueDragon"/>), or a
/// monster that carries OW_DRAGON_KIND (request 645: its age is its local int OW_DRAGON_AGE, else worked out from its Hit Dice), is
/// harvested once (its local int <see cref="DoneLocal"/>); each part is made on the harvester and carries the corpse's local string OW_DRAGON_ENERGY (the
/// energy of its breath, "fire") and OW_DRAGON_KIND on as the part's own, so what is made of it (dragonhide armour,
/// <see cref="ForkMaterial.DragonImmune"/>) knows it. Tabletop rules only.
/// </summary>
public static class ForkDragonParts
{
    public const string Table = "fork_dragonpart", DoneLocal = "OW_HARVESTED", EnergyLocal = "OW_DRAGON_ENERGY", KindLocal = "OW_DRAGON_KIND";
    /// <summary>What <see cref="Harvest"/> answers when it can't: not a dead dragon, harvested already, classic rules or no table.</summary>
    public const int NotADragon = -1, AlreadyHarvested = -2, Unavailable = -3;

    public const string AgeLocal = "OW_DRAGON_AGE";

    /// <summary>The wyrmling's Hit Dice of each true dragon of the Monster Manual; every age category after it has 3 more.</summary>
    static readonly (string Kind, int HitDice)[] Wyrmling =
        [("black", 4), ("blue", 6), ("green", 5), ("red", 7), ("white", 3), ("brass", 4), ("bronze", 6), ("copper", 5), ("gold", 8), ("silver", 7)];

    /// <summary>A monster dragon's age category, 0 (wyrmling) to 11 (great wyrm): its OW_DRAGON_AGE, else by its Hit Dice and kind, else 0.</summary>
    public static int MonsterAge(World w, Creature c)
    {
        if (c.Locals.Ints.TryGetValue(AgeLocal, out int said)) return Math.Clamp(said, 0, 11);
        string kind = c.Locals.Strings.GetValueOrDefault(KindLocal, "");
        int hd = Math.Max(ForkMonsterClass.HitDice(w, c), c.TotalLevel);
        foreach (var (name, first) in Wyrmling)
            if (kind.Contains(name, StringComparison.OrdinalIgnoreCase)) return Math.Clamp((hd - first) / 3, 0, 11);
        return 0;
    }

    /// <summary>The number of items made, or a negative answer.</summary>
    public static int Harvest(World w, Creature corpse, Creature harvester)
    {
        var t = w.Resources.TwoDA(Table);
        if (w.ClassicRules || t.RowCount == 0 || !Combat.ForkClassRules.Pnp(w)) return Unavailable;
        bool kin = ForkDragons.IsTrueDragon(w, corpse);
        if (!corpse.IsDead || corpse.IsDestroyed || !kin && corpse.Locals.Strings.GetValueOrDefault(KindLocal, "").Length == 0) return NotADragon;
        if (corpse.Locals.Ints.GetValueOrDefault(DoneLocal) != 0) return AlreadyHarvested;
        int age = kin ? Math.Max(0, ForkDragons.Age(w, corpse)) : MonsterAge(w, corpse);
        string kind = corpse.Locals.Strings.GetValueOrDefault(KindLocal, ""), energy = corpse.Locals.Strings.GetValueOrDefault(EnergyLocal, "");
        int made = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            string resref = t.Get(r, "ResRef").Trim();
            if (resref.Length == 0 || resref == "****" || age < t.GetInt(r, "MinAge", 0)) continue;
            string only = t.Get(r, "Dragon").Trim();
            if (only.Length > 0 && only != "****" && !only.Equals(kind, StringComparison.OrdinalIgnoreCase)) continue;
            int min = Math.Max(0, t.GetInt(r, "Min", 1)), max = Math.Max(min, t.GetInt(r, "Max", min));
            int count = min == max ? min : Random.Shared.Next(min, max + 1);
            for (int i = 0; i < count; i++)
            {
                if (w.Inventory.CreateOn(resref, harvester, 1, "") is not { } part) continue;
                if (energy.Length > 0) part.Locals.Strings[EnergyLocal] = energy;
                if (kind.Length > 0) part.Locals.Strings[KindLocal] = kind;
                made++;
            }
        }
        corpse.Locals.Ints[DoneLocal] = 1;
        return made;
    }
}
