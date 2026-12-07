using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Requests 612 and 617: the small text language fork_form (Req), fork_spelllike (Req, Uses, CL) and later tables share for "what the
/// creature is made of". A requirement is ";"-separated terms that must all hold: <c>Druid:8</c> (a class level; the class by its
/// classes.2da Label or row number), (request 719) <c>race:2|3</c>, <c>type:Undead</c>, <c>align:E</c> (G, E, L, C), <c>living</c>, <c>arcane:2</c>,
/// <c>divine:2</c> (casts spells of that level), <c>STR:17</c> (a base score at least that; "!" before a value turns a term round), <c>Druid+Ranger:8</c> (class levels added) and <c>HD:5</c> (the Hit Dice). An amount is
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
        return id < 0 ? 0 : CreatureRules.EffectiveClassLevel(c, id);
    }

    /// <summary>Whether the creature took the fork_variant label, in any class.</summary>
    public static bool Took(Creature c, string label) =>
        c.Classes.Any(cc => Progression.ForkVariants.Taken(c, cc.Class).Contains(label.Trim(), StringComparer.OrdinalIgnoreCase));

    /// <summary>Every term of the requirement holds (an empty one does); a term that does not parse is ignored.</summary>
    public static bool Meets(World w, Creature c, string req)
    {
        foreach (var term in req.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Trait(w, c, term) is { } holds) { if (!holds) return false; continue; }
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

    /// <summary>Request 719, 15: the terms about what the creature is (see the class remarks); null: not one of them.</summary>
    static bool? Trait(World w, Creature c, string term)
    {
        if (term.Equals("living", StringComparison.OrdinalIgnoreCase)) return c.Race is not (NwRules.RacialTypeUndead or Combat.CombatK.RaceConstruct);
        // Request 767: a dire animal, as its appearance.2da label says.
        if (term.Equals("dire", StringComparison.OrdinalIgnoreCase))
            return w.Resources.TwoDA("appearance").Get(c.AppearanceType, "LABEL").Contains("dire", StringComparison.OrdinalIgnoreCase);
        int colon = term.IndexOf(':');
        if (colon < 0) return null;
        string head = term[..colon].Trim().ToLowerInvariant(), value = term[(colon + 1)..].Trim();
        bool not = value.StartsWith('!');
        if (not) value = value[1..];
        var any = value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        switch (head)
        {
            // Request 779: taint points, "corruption:1", "depravity:1".
            case "corruption" or "depravity":
                return int.TryParse(value, out int points) ? c.Locals.Ints.GetValueOrDefault(head == "corruption" ? "OW_CORRUPTION" : "OW_DEPRAVITY") >= points != not : null;
            // Request 780: "subtype:Evil" ("subtype:!Evil": none of them), and a true dragon's age category or older, "dragonage:6".
            case "subtype": return any.Any(s => ForkRaceGaps.HasSubtype(w, c, s)) != not;
            case "dragonage": return int.TryParse(value, out int age) ? ForkDragons.Age(w, c) >= age != not : null;
            case "size": return any.Any(s => int.TryParse(s, out int size) && CreatureRules.CreatureSize(w, c) == size) != not;
            case "race": return any.Any(s => int.TryParse(s, out int race) && c.IsRace(race)) != not;
            case "type": return any.Contains(CreatureRules.CreatureType(w, c), StringComparer.OrdinalIgnoreCase) != not;
            case "align":
                return any.Any(s => s.ToUpperInvariant() switch
                {
                    "G" => c.GoodEvil >= 70, "E" => c.GoodEvil <= 30, "L" => c.LawfulChaotic >= 70, "C" => c.LawfulChaotic <= 30, _ => false,
                }) != not;
            case "arcane" or "divine":
                return int.TryParse(value, out int level) ? Progression.ProgressionRules.HighestSpellLevel(w, c, head == "arcane", head == "divine") >= level != not : null;
            default:
                // "wis|cha:3": any one of the abilities named is enough (request 767).
                var scores = head.Split('|').Select(h => Array.FindIndex(Abilities, a => a.Equals(h.Trim(), StringComparison.OrdinalIgnoreCase))).ToList();
                return scores.All(a => a >= 0) && int.TryParse(value, out int score) ? scores.Any(a => CreatureRules.AbilityScore(w, c, a, baseOnly: true) >= score) != not : null;
        }
    }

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
