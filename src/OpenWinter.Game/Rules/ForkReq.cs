using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Requests 612 and 617: the small text language fork_form (Req), fork_spelllike (Req, Uses, CL) and later tables share for "what the
/// creature is made of". A requirement is ";"-separated terms that must all hold: <c>Druid:8</c> (a class level; the class by its
/// classes.2da Label or row number), <c>Druid+Ranger:8</c> (class levels added) and <c>HD:5</c> (the Hit Dice). An amount is
/// "+"-separated terms added: a whole number, <c>AGE</c> (the dragon's age category), an ability (<c>STR</c>...<c>CHA</c>: its modifier, at
/// least 0), <c>HD/3</c> or <c>Paladin/3</c> (the Hit Dice, or the class's levels, divided by 3, rounded down), a bare class label (its levels).
/// </summary>
public static class ForkReq
{
    /// <summary>The levels the creature has of the class named by label or number, 0 for an unknown class.</summary>
    public static int ClassLevel(World w, Creature c, string cls)
    {
        cls = cls.Trim();
        if (!int.TryParse(cls, out int id))
        {
            id = -1;
            var t = w.Resources.TwoDA("classes");
            for (int r = 0; r < t.RowCount; r++)
                if (t.Get(r, "Label").Trim().Equals(cls, StringComparison.OrdinalIgnoreCase)) { id = r; break; }
        }
        return id < 0 ? 0 : c.Classes.Where(k => k.Class == id).Sum(k => k.Level);
    }

    /// <summary>Whether the creature took the fork_variant label, in any class.</summary>
    public static bool Took(Creature c, string label) =>
        c.Classes.Any(cc => Progression.ForkVariants.Taken(c, cc.Class).Contains(label.Trim(), StringComparer.OrdinalIgnoreCase));

    /// <summary>Every term of the requirement holds (an empty one does); a term that does not parse is ignored.</summary>
    public static bool Meets(World w, Creature c, string req)
    {
        foreach (var term in req.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = term.LastIndexOf(':');
            if (colon < 0 || !int.TryParse(term[(colon + 1)..], out int need)) continue;
            int have = 0;
            foreach (var part in term[..colon].Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                have += part.Equals("HD", StringComparison.OrdinalIgnoreCase) ? c.TotalLevel : ClassLevel(w, c, part);
            if (have < need) return false;
        }
        return true;
    }

    static readonly string[] Abilities = ["STR", "DEX", "CON", "INT", "WIS", "CHA"];

    /// <summary>The amount the text says for the creature (see the class remarks), or null when a term does not parse.</summary>
    public static int? Amount(World w, Creature c, string text)
    {
        int sum = 0;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(raw, out int n)) { sum += n; continue; }
            int slash = raw.IndexOf('/');
            string head = slash < 0 ? raw : raw[..slash].Trim();
            int divisor = 1;
            if (slash >= 0 && (!int.TryParse(raw[(slash + 1)..], out divisor) || divisor < 1)) return null;
            int ability = Array.FindIndex(Abilities, a => a.Equals(head, StringComparison.OrdinalIgnoreCase));
            int value;
            if (head.Equals("AGE", StringComparison.OrdinalIgnoreCase)) value = ForkDragons.Age(w, c);
            else if (head.Equals("HD", StringComparison.OrdinalIgnoreCase)) value = c.TotalLevel;
            else if (ability >= 0) value = Math.Max(0, CreatureRules.AbilityModifier(w, c, ability));
            else value = ClassLevel(w, c, head);
            sum += value / divisor;
        }
        return sum;
    }
}
