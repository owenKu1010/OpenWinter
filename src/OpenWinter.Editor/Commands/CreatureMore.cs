using System.Globalization;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// A creature's spells and special abilities, an item property changed where it stands, and
/// whether an item fits a slot and the creature that wears it.
/// </summary>
public static class SpellEdit
{
    public const string Abilities = "SpecAbilityList";

    /// <summary>One spell a creature knows or has ready: its class entry, spell level, list, place in that list and the spell (a row of spells.2da).</summary>
    public readonly record struct Known(int Class, int Level, bool Memorized, int Index, int Spell);

    static string ListName(int level, bool memorized) => (memorized ? "MemorizedList" : "KnownList") + level.ToString(CultureInfo.InvariantCulture);

    /// <summary>Every spell of every class of the creature, class by class, level by level, known before ready.</summary>
    public static List<Known> Spells(GffStruct creature)
    {
        var all = new List<Known>();
        var classes = CreatureEdit.ClassesOf(creature);
        for (int c = 0; c < classes.Count; c++)
            for (int level = 0; level <= 9; level++)
                foreach (bool memorized in new[] { false, true })
                {
                    var list = classes[c].GetList(ListName(level, memorized));
                    for (int i = 0; i < list.Count; i++) all.Add(new(c, level, memorized, i, (int)list[i].GetUInt("Spell")));
                }
        return all;
    }

    /// <summary>A number for a sheet row that says which spell it is; <see cref="FromCode"/> reads it back.</summary>
    public static int Code(Known k) => k.Class * 100000 + (k.Memorized ? 10000 : 0) + k.Level * 1000 + k.Index;
    public static (int Class, int Level, bool Memorized, int Index) FromCode(int code) => (code / 100000, code % 10000 / 1000, code % 100000 >= 10000, code % 1000);

    /// <summary>
    /// Gives the class entry a spell at a spell level, known or ready (memorized); null when
    /// there is no such class entry, the level is not 0 to 9, or the list has the spell already.
    /// </summary>
    public static IEditCommand? AddSpell(GffStruct creature, int cls, int level, int spell, bool memorized, int metamagic, string label)
    {
        var classes = CreatureEdit.ClassesOf(creature);
        if (cls < 0 || cls >= classes.Count || level is < 0 or > 9 || spell is < 0 or > ushort.MaxValue || metamagic is < 0 or > 255) return null;
        var entry = classes[cls];
        string name = ListName(level, memorized);
        var list = entry.GetList(name);
        if (!memorized && list.Any(s => s.GetUInt("Spell") == (uint)spell)) return null;
        var spellEntry = new GffStruct { Id = 3 };
        spellEntry.Set("Spell", GffType.Word, (uint)spell);
        spellEntry.Set("SpellFlags", GffType.Byte, 1u);
        spellEntry.Set("SpellMetaMagic", GffType.Byte, (uint)metamagic);
        return new InsertStructCommand(entry, name, list.Count, spellEntry, label);
    }

    /// <summary>Takes a spell out of its list; null when there is no such spell.</summary>
    public static IEditCommand? RemoveSpell(GffStruct creature, int code, string label)
    {
        var (cls, level, memorized, index) = FromCode(code);
        var classes = CreatureEdit.ClassesOf(creature);
        if (cls >= classes.Count) return null;
        string name = ListName(level, memorized);
        var list = classes[cls].GetList(name);
        return index < 0 || index >= list.Count ? null : new RemoveStructCommand(classes[cls], name, list[index], label);
    }

    public static List<GffStruct> AbilitiesOf(GffStruct creature) => creature.GetList(Abilities);

    /// <summary>A special ability: a spell the creature casts as if it were of the given caster level; null when a number does not fit.</summary>
    public static IEditCommand? AddAbility(GffStruct creature, int spell, int casterLevel, string label)
    {
        if (spell is < 0 or > ushort.MaxValue || casterLevel is < 1 or > 255) return null;
        var entry = new GffStruct { Id = 4 };
        entry.Set("Spell", GffType.Word, (uint)spell);
        entry.Set("SpellCasterLevel", GffType.Byte, (uint)casterLevel);
        entry.Set("SpellFlags", GffType.Byte, 1u);
        return new InsertStructCommand(creature, Abilities, AbilitiesOf(creature).Count, entry, label);
    }

    public static IEditCommand? RemoveAbility(GffStruct creature, int index, string label)
    {
        var list = AbilitiesOf(creature);
        return index < 0 || index >= list.Count ? null : new RemoveStructCommand(creature, Abilities, list[index], label);
    }

    /// <summary>A property put in place of another, where it stands; null when there is no such entry, a number does not fit, or nothing changes.</summary>
    public static IEditCommand? ChangeProperty(GffStruct item, int index, ItemEdit.Property p, string label)
    {
        var list = ItemEdit.PropertiesOf(item);
        if (index < 0 || index >= list.Count || ItemEdit.Read(list[index]) == p) return null;
        if (p.Type is < 0 or > ushort.MaxValue || p.Subtype is < 0 or > ushort.MaxValue || p.CostTable is < 0 or > 255 || p.CostValue is < 0 or > ushort.MaxValue
            || p.Param is < 0 or > 255 || p.ParamValue is < 0 or > 255) return null;
        return new CompositeCommand(label, [new RemoveStructCommand(item, ItemEdit.Properties, list[index], label), new InsertStructCommand(item, ItemEdit.Properties, index, ItemEdit.Entry(p), label)]);
    }

    /// <summary>
    /// Whether an item of a base item fits a slot: baseitems.2da EquipableSlots is a mask of
    /// the slots, the same bits as the slot numbers of a creature's worn list. True when the
    /// table does not say.
    /// </summary>
    public static bool FitsSlot(int baseItem, uint slot, TableCell cell)
    {
        string mask = cell("baseitems", baseItem, "EquipableSlots");
        if (mask.Length == 0) return true;
        uint bits = mask.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? uint.TryParse(mask.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint h) ? h : uint.MaxValue
            : uint.TryParse(mask, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint d) ? d : uint.MaxValue;
        return (bits & slot) != 0;
    }

    /// <summary>
    /// The feats a creature lacks to use an item well: baseitems.2da ReqFeat0 to ReqFeat4 name
    /// feats of which one is enough (weapon and armour proficiencies). Empty when it has one,
    /// or the base item asks for none.
    /// </summary>
    public static List<int> LackingFeats(GffStruct creature, int baseItem, TableCell cell)
    {
        var wanted = new List<int>();
        for (int i = 0; i <= 4; i++)
            if (int.TryParse(cell("baseitems", baseItem, "ReqFeat" + i.ToString(CultureInfo.InvariantCulture)), NumberStyles.Integer, CultureInfo.InvariantCulture, out int feat) && feat >= 0)
                wanted.Add(feat);
        if (wanted.Count == 0) return wanted;
        var has = CreatureEdit.FeatsOf(creature).Select(CreatureEdit.FeatOf).ToHashSet();
        return wanted.Any(has.Contains) ? [] : wanted;
    }
}
