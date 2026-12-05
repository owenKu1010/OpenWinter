using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// The spell a domain grants at a level under the tabletop rules, where that differs from domains.2da (a fork addition;
/// the module local OW_RULES_CLASSIC turns it off and the 2DA stands as it is). <c>fork_dom_pnp.2da</c> lists only the
/// differences: <c>Domain</c> (a domains.2da row number or Label), <c>Level</c> (1-9), <c>SpellID</c> (<c>****</c> = the
/// domain has no spell at that level). A row naming a spell that spells.2da does not have counts as not written, so data
/// may run ahead of the spells. Under OW_RULES_30 a row of <c>fork_dom_30.2da</c> (same columns) comes before the 3.5 one.
/// </summary>
public static class ForkDomainSpells
{
    public const string PnpTable = "fork_dom_pnp", Table30 = "fork_dom_30";

    // Keyed by the table object: resources added later give a new one and it is read again.
    static readonly ConditionalWeakTable<TwoDA, Dictionary<(int Domain, int Level), int>> Cache = [];

    static Dictionary<(int Domain, int Level), int>? Read(World w, string name)
    {
        var t = w.Resources.TwoDA(name);
        if (t.RowCount == 0) return null;
        return Cache.GetValue(t, table =>
        {
            var map = new Dictionary<(int, int), int>();
            var domains = w.Resources.TwoDA("domains");
            for (int row = 0; row < table.RowCount; row++)
            {
                var cell = table.Get(row, "Domain");
                int level = table.GetInt(row, "Level", -1);
                if (cell.Length == 0 || level is < 1 or > 9) continue;
                int spell = -1;
                if (table.Get(row, "SpellID") is { Length: > 0 } written)
                {
                    if (!int.TryParse(written, out spell) || spell < 0 || !SpellTable.Exists(w, spell)) continue;
                }
                if (int.TryParse(cell, out int id)) { if (id >= 0) map[(id, level)] = spell; continue; }
                for (int d = 0; d < domains.RowCount; d++)
                    if (string.Equals(domains.Get(d, "Label"), cell, StringComparison.OrdinalIgnoreCase)) map[(d, level)] = spell;
            }
            return map;
        });
    }

    /// <summary>The domain's spell at a level under the rules in force, or -1 when it has none.</summary>
    public static int Spell(World w, int domain, int level)
    {
        if (domain < 0 || level is < 1 or > 9) return -1;
        if (ForkClassRules.Pnp(w))
        {
            if (ForkEdition.Is30(w) && Read(w, Table30) is { } old && old.TryGetValue((domain, level), out int a)) return a;
            if (Read(w, PnpTable) is { } pnp && pnp.TryGetValue((domain, level), out int b)) return b;
        }
        return w.Resources.TwoDA("domains").GetInt(domain, $"Level_{level}", -1);
    }

    static readonly ConditionalWeakTable<TwoDA, Dictionary<int, List<int>>> Families = new();

    /// <summary>
    /// Request 466: the spells a domain's spell brings with it. A spell with a Master in spells.2da (Protection from Evil 138, Master 321)
    /// brings the master's other sub-spells (136, 139, 140); a master brings its sub-spells. The spell itself first; just the spell when it
    /// has neither.
    /// </summary>
    public static List<int> Family(World w, int spell)
    {
        var list = new List<int> { spell };
        if (spell < 0) return list;
        var table = SpellTable.Table(w);
        var children = Families.GetValue(table, t =>
        {
            var map = new Dictionary<int, List<int>>();
            for (int r = 0; r < t.RowCount; r++)
                if (t.GetInt(r, "Master", -1) is >= 0 and var m && t.Get(r, "Label").Length > 0)
                {
                    if (!map.TryGetValue(m, out var l)) map[m] = l = new List<int>();
                    l.Add(r);
                }
            return map;
        });
        int root = table.GetInt(spell, "Master", -1) is >= 0 and var master ? master : spell;
        if (children.TryGetValue(root, out var subs)) foreach (int sub in subs) if (!list.Contains(sub)) list.Add(sub);
        return list;
    }

    /// <summary>One of the two domains grants the spell at exactly this level.</summary>
    public static bool Grants(World w, int domain1, int domain2, int level, int spell)
        => spell >= 0 && (Family(w, Spell(w, domain1, level)).Contains(spell) || Family(w, Spell(w, domain2, level)).Contains(spell));

    /// <summary>Request 416 (9): <see cref="Grants(World, int, int, int, int)"/> for a creature's class, counting the extra domains its variants give it (fork_variant DomainGive).</summary>
    public static bool Grants(World w, Creature c, CreatureClass cc, int level, int spell)
        => Grants(w, cc.Domain1, cc.Domain2, level, spell) || spell >= 0 && Progression.ForkVariantEffects.ExtraDomains(w, c, cc.Class).Any(d => Family(w, Spell(w, d, level)).Contains(spell));
}
