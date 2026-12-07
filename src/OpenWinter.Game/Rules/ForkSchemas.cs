using OpenWinter.Game.Objects;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 585: who may use a minor schema (Magic of Eberron p.122; request 534's neighbour). An item that carries the int <see cref="Local"/> (the spell level of the
/// schema, set by the script that makes it) can be used only by a creature that (1) has one of its cast-spell spells on the list of one of its classes (or has the
/// access to it a class's extra lists give), and (2) has read it: a Spellcraft check against DC 20 + the spell's level, once; a creature that has read a schema
/// uses it freely, one that failed may try again only when its Spellcraft has gone up since. The read is noted on the item (<see cref="ReadLocal"/>,
/// <see cref="FailLocal"/>) and made at the use (<see cref="Use"/>); <see cref="Barred"/> only judges and may be asked at any time. Tabletop rules only.
/// </summary>
public static class ForkSchemas
{
    public const string Local = "OW_SCHEMA", ReadLocal = "OW_SCHEMA_READ", FailLocal = "OW_SCHEMA_FAIL_";
    public const int BaseDc = 20;

    /// <summary>The spell level of a schema item, or -1 when it is not one.</summary>
    public static int Level(Item item) => item.Locals.Ints.TryGetValue(Local, out int level) ? level : -1;

    static bool Listed(World w, Creature c, Item item)
    {
        if (CreatureRules.AccessItemSpell(w, c, item)) return true;
        var iprp = w.Resources.TwoDA("iprp_spells");
        var cast = item.Properties.Where(p => p.Valid && p.Type == Inventory.ItemRules.PropCastSpell).ToList();
        return cast.Count > 0 && cast.All(p => iprp.GetInt(p.SubType, "SpellIndex", -1) is int s and >= 0
            && c.Classes.Any(x => x.Level > 0 && CreatureRules.SpellColumn(w, x.Class).Length > 0 && CreatureRules.SpellLevelForClass(w, x.Class, s) >= 0));
    }

    static bool HasRead(Item item, Creature c) => (item.Locals.Strings.GetValueOrDefault(ReadLocal) ?? "|").Contains("|" + c.Id + "|", StringComparison.Ordinal);

    /// <summary>
    /// Whether the creature may not use the schema now, judged without doing anything (a window may ask any time): the spell is not on its
    /// lists, or it failed to read it and its Spellcraft has not gone up since. A schema it has not tried yet is not barred; the reading is
    /// <see cref="Use"/>'s, at the use itself.
    /// </summary>
    public static bool Barred(World w, Creature c, Item item)
    {
        if (Level(item) < 0 || !w.System<SkillSystem>().PnpRules) return false;
        if (!Listed(w, c, item)) return true;
        if (HasRead(item, c)) return false;
        return item.Locals.Ints.TryGetValue(FailLocal + c.Id, out int before) && w.System<SkillSystem>().Bonus(c, SkillIds.Spellcraft) <= before;
    }

    /// <summary>The use of a schema itself: false when the creature may not use it, saying why; a schema it has not read yet is read now (the Spellcraft check, once, noted on the item).</summary>
    public static bool Use(World w, Creature c, Item item)
    {
        if (Level(item) < 0 || !w.System<SkillSystem>().PnpRules) return true;
        if (!Listed(w, c, item))
        {
            w.Output?.SendMessage(c, "这个法纹里的法术不在你任何职业的法术列表上，你用不了它。");
            return false;
        }
        if (HasRead(item, c)) return true;
        var skills = w.System<SkillSystem>();
        int bonus = skills.Bonus(c, SkillIds.Spellcraft);
        string fail = FailLocal + c.Id;
        if (item.Locals.Ints.TryGetValue(fail, out int before) && bonus <= before)
        {
            w.Output?.SendMessage(c, "你读不懂这个法纹；法术辨识更高了才能再试。");
            return false;
        }
        if (skills.Check(c, SkillIds.Spellcraft, BaseDc + Level(item)).Success)
        {
            item.Locals.Strings[ReadLocal] = (item.Locals.Strings.GetValueOrDefault(ReadLocal) ?? "|") + c.Id + "|";
            item.Locals.Touch(ReadLocal);
            item.Locals.Ints.Remove(fail);
            return true;
        }
        item.Locals.Ints[fail] = bonus;
        item.Locals.Touch(fail);
        w.Output?.SendMessage(c, "你读不懂这个法纹（法术辨识不够）。");
        return false;
    }
}
