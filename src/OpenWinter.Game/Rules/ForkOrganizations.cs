using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 614: which organisations a creature belongs to, for bonuses against a rival organisation. A creature's string local
/// <see cref="Local"/> lists them (";" between several); rows of fork_organization.2da (Tag, Org) give them to every creature with that tag.
/// </summary>
public static class ForkOrganizations
{
    public const string Local = "OW_ORG", Table = "fork_organization";

    public static bool Belongs(World w, Creature c, string org)
    {
        if (c.Locals.Strings.TryGetValue(Local, out var own)
            && own.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(o => o.Equals(org, StringComparison.OrdinalIgnoreCase))) return true;
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Org").Equals(org, StringComparison.OrdinalIgnoreCase) && t.Get(i, "Tag").Equals(c.Tag, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
