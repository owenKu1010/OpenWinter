using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 440 (MM3 Shadestell Golem, "spells with a light or a shadow descriptor"): the descriptors of a spell by name. The ones prc_spells.2da has
/// bits for (Acid, Air, ..., Light, MindAffecting, Sonic, Water; <see cref="ForkBonuses.DescriptorBit"/>) are read from it, as the caster casts the spell
/// (<see cref="ForkDescriptorResistance.Descriptors"/>); any other (Shadow, Negative, ...) comes from the table <c>fork_spelldesc.2da</c>
/// (Spell, Descriptor: names, "," between) which the module fills for the spells it knows. A spell no table names has no descriptor.
/// </summary>
public static class ForkSpellDescriptors
{
    public const string Table = "fork_spelldesc", ImmuneLocal = "OW_SPELL_IMMUNE_DESC";

    /// <summary>Whether the spell has the descriptor (a name, or several with "," between: any of them).</summary>
    public static bool Has(World w, GameObject? caster, int spell, string names)
    {
        if (spell < 0 || names.Length == 0) return false;
        int bits = ForkDescriptorResistance.Descriptors(w, caster, spell);
        var t = w.Resources.TwoDA(Table);
        List<string>? listed = null;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -1) == spell)
                (listed ??= new()).AddRange(t.Get(r, "Descriptor").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        foreach (var name in names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int bit = ForkBonuses.DescriptorBit(name);
            if (bit != 0 && (bits & bit) != 0) return true;
            if (listed != null && listed.Any(x => x.Equals(name, StringComparison.OrdinalIgnoreCase))) return true;
        }
        return false;
    }

    /// <summary>OW_SPELL_IMMUNE_DESC (string on a creature with OW_SPELL_IMMUNE): the descriptors whose spells it is not immune to, as OW_SPELL_IMMUNE_EXC lists spells.</summary>
    public static bool Excepts(World w, Creature c, GameObject? caster, int spell) =>
        c.Locals.Strings.GetValueOrDefault(ImmuneLocal) is { Length: > 0 } list && Has(w, caster, spell, list);
}
