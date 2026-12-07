using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Deeds by data (request 551): fork_deed.2da names what a class asks a player to have done, and the prerequisite type DEED
/// (ReqParam1 = the Deed label) checks it. A deed done is the character's int <c>ZH_DEED_&lt;LABEL&gt;</c> = 1, on its skin too, as
/// <see cref="ForkDeeds"/> keeps its own. Only player characters do them. Columns:
/// <list type="bullet">
/// <item><c>Deed</c> the label; <c>Text</c> (optional) what the class screen says is needed.</item>
/// <item><c>Event</c>: <c>Script</c> (a script calls OW_DeedDone), <c>KillType</c> (a creature of the kind is killed), <c>KillCR</c> (the same,
/// with a challenge rating; the kind may be left out), <c>FightType</c> (a creature of the kind hurts the player or is hurt by it),
/// <c>SaveFail</c> (the player fails a save against the Param: a saving throw type name such as fear, or its number), <c>HoardValue</c>
/// (the gold and goods carried come to Param gp; what is done with them is the script's).</item>
/// <item><c>Param</c>: for the creature events a list of terms joined with <c>;</c>, all of which must hold: <c>type:outsider</c>, <c>evil</c> or
/// <c>align:evil</c> (good, evil, lawful, chaotic, neutral), <c>outsider:evil</c> (both), <c>race:7,8</c>, <c>appearance:413,414</c>, <c>tag:prefix</c>,
/// and a bare number or <c>cr:10</c> (challenge rating at least that, a player's level counting).</item>
/// <item><c>Count</c> how many times (default 1); <c>Party</c> the most a party and its companions may come to for the others in it
/// present to count too (0: only the one who did it); <c>Area</c> (default 1) those others must be in the same area.</item>
/// </list>
/// </summary>
public static class ForkDeedTable
{
    public const string Table = "fork_deed", Prefix = "ZH_DEED_", CountSuffix = "_N";

    public sealed record Row(string Deed, string Event, string Param, int Count, int Party, bool Area, string Text);

    static readonly ConditionalWeakTable<TwoDA, Dictionary<string, Row>> Cache = new();

    static Dictionary<string, Row> Rows(World w)
    {
        var t = w.Resources.TwoDA(Table);
        return Cache.GetValue(t, static t =>
        {
            var map = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
            for (int r = 0; r < t.RowCount; r++)
            {
                string Cell(string column) => t.Get(r, column) is var s && s != "****" ? s.Trim() : "";
                string deed = Cell("Deed");
                if (deed.Length == 0 || map.ContainsKey(deed)) continue;
                map[deed] = new Row(deed, Cell("Event"), Cell("Param"), Math.Max(1, t.GetInt(r, "Count", 1)), t.GetInt(r, "Party", 0), t.GetInt(r, "Area", 1) != 0, Cell("Text"));
            }
            return map;
        });
    }

    public static string Local(string deed) => Prefix + deed.Trim().ToUpperInvariant();

    public static Row? Find(World w, string deed) => Rows(w).GetValueOrDefault(deed.Trim());

    /// <summary>What the class screen says of the deed: the table's Text, else its label.</summary>
    public static string Needs(World w, string deed) =>
        deed.Contains('|') ? string.Join(" / ", deed.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(d => Needs(w, d)))
        : deed.TrimStart().StartsWith('!') ? NotNeeds(w, deed.TrimStart()[1..].Trim())
        : Find(w, deed) is { Text.Length: > 0 } row ? row.Text : $"Requires a deed: {deed}.";

    static string NotNeeds(World w, string deed) =>
        deed.Equals(RaisedDeed, StringComparison.OrdinalIgnoreCase) ? "Must never have been raised from the dead."
        : Find(w, deed) is { Text.Length: > 0 } row ? "Must not have done: " + row.Text : $"Must not have done: {deed}.";

    /// <summary>Whether the character has done the deed (a hoard is counted as it is carried now).</summary>
    public static bool Has(World w, Creature c, string deed)
    {
        // Request 553: "a|b" is met by either deed (a class asks for one of two).
        if (deed.Contains('|')) return deed.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(d => Has(w, c, d));
        // Request 623: "!a" is met when the deed was never done ("a" alone and "!a" can be asked together as separate rows).
        if (deed.TrimStart().StartsWith('!')) return !Has(w, c, deed.TrimStart()[1..].Trim());
        if (ForkDeeds.Has(c, Local(deed))) return true;
        return Find(w, deed) is { Event: var e } row && e.Equals("HoardValue", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(row.Param, out int need) && Hoard(w, c) >= need;
    }

    /// <summary>Gold and the value of everything carried.</summary>
    public static long Hoard(World w, Creature c) =>
        (long)c.Gold + w.Inventory.AllItems(c).Where(i => !i.IsDestroyed).Sum(i => (long)w.Inventory.Rules.GoldValue(i));

    /// <summary>Notes the deed as done (a script's call, or a row's count reached). False when it isn't a player or the deed is not in the table.</summary>
    public static bool Mark(World w, Creature c, string deed)
    {
        if (!c.IsPC || Find(w, deed) == null) return false;
        ForkDeeds.Done(c, Local(deed));
        return true;
    }

    /// <summary>Request 623: the deed the engine notes itself when a player is brought back from the dead (any raising).</summary>
    public const string RaisedDeed = "Raised";

    /// <summary>A player was raised: notes <see cref="RaisedDeed"/> (no table row needed).</summary>
    public static void Raised(Creature c)
    {
        if (c.IsPC) ForkDeeds.Done(c, Local(RaisedDeed));
    }

    /// <summary>A player died: the <c>Died</c> rows, whose Param (terms as for the creature events, read of the player: <c>align:good</c>) must hold of the one who died.</summary>
    public static void PlayerDied(World w, Creature pc)
    {
        if (!pc.IsPC) return;
        foreach (var row in Of(w, "Died").Where(r => Matches(w, pc, r.Param))) Count(w, pc, row);
    }

    /// <summary>
    /// Request 627: a player finished making something: the <c>Craft</c> rows. Param terms joined by <c>;</c>, all of which must hold:
    /// <c>any</c>, <c>magic</c> (a magic item, a one-use one too), <c>mundane</c>, <c>special:tag1,tag2</c> (the item made carries the string local
    /// <c>OW_SPECIAL</c> = one of the tags, which the special-item recipe gives; a tag ending in <c>*</c> matches by its start),
    /// <c>seal:azure</c> (a Cerulean Sign: <c>cerulean*</c>), <c>icecore:minor</c> | <c>greater</c> | <c>any</c> (the lesser or greater ice core, <c>lesserice</c> and <c>greaterice</c>).
    /// <paramref name="specials"/> are the OW_SPECIAL tags of what was made.
    /// </summary>
    public static void Crafted(World w, Creature maker, bool magic, IReadOnlyCollection<string> specials)
    {
        if (!maker.IsPC) return;
        foreach (var row in Of(w, "Craft").Where(r => CraftMatches(r.Param, magic, specials))) Count(w, maker, row);
    }

    static bool CraftMatches(string spec, bool magic, IReadOnlyCollection<string> specials)
    {
        bool Tag(IEnumerable<string> tags) => tags.Any(t => t.EndsWith('*')
            ? specials.Any(s => s.StartsWith(t[..^1], StringComparison.OrdinalIgnoreCase)) : specials.Any(s => s.Equals(t, StringComparison.OrdinalIgnoreCase)));
        foreach (var raw in spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = raw.IndexOf(':');
            string key = (colon < 0 ? raw : raw[..colon]).Trim().ToLowerInvariant(), value = colon < 0 ? "" : raw[(colon + 1)..].Trim().ToLowerInvariant();
            bool ok = key switch
            {
                "any" => true,
                "magic" => magic,
                "mundane" => !magic,
                "special" => Tag(value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
                "seal" => value is "azure" or "cerulean" && Tag(["cerulean*"]),
                "icecore" => value switch { "minor" or "lesser" => Tag(["lesserice"]), "greater" => Tag(["greaterice"]), _ => Tag(["lesserice", "greaterice"]) },
                _ => false,
            };
            if (!ok) return false;
        }
        return true;
    }

    static void Count(World w, Creature c, Row row)
    {
        if (!c.IsPC || ForkDeeds.Has(c, Local(row.Deed))) return;
        string key = Local(row.Deed) + CountSuffix;
        int n = c.Locals.Ints.GetValueOrDefault(key) + 1;
        if (n >= row.Count) { c.Locals.Ints.Remove(key); ForkDeeds.Done(c, Local(row.Deed)); }
        else c.Locals.Ints[key] = n;
    }

    // ------------------------------------------------------------------ kinds of creature

    /// <summary>Whether the creature is of the kind the Param names (empty: any).</summary>
    public static bool Matches(World w, Creature c, string spec)
    {
        foreach (var raw in spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (!Term(w, c, raw)) return false;
        return true;
    }

    static bool Term(World w, Creature c, string term)
    {
        if (int.TryParse(term, out int cr)) return Rating(c) >= cr;
        int colon = term.IndexOf(':');
        string key = colon < 0 ? term : term[..colon].Trim(), value = colon < 0 ? "" : term[(colon + 1)..].Trim();
        switch (key.ToLowerInvariant())
        {
            case "cr": return int.TryParse(value, out int need) && Rating(c) >= need;
            case "race": return Numbers(value).Contains(c.Race);
            case "appearance": return Numbers(value).Contains(c.AppearanceType);
            case "tag": return c.Tag.StartsWith(value, StringComparison.OrdinalIgnoreCase);
            case "type": return CreatureRules.CreatureType(w, c).Equals(value, StringComparison.OrdinalIgnoreCase);
            case "align": return Alignment(c, value);
        }
        if (colon < 0 && Alignment(c, key, strict: true)) return true;
        if (!CreatureRules.CreatureType(w, c).Equals(key, StringComparison.OrdinalIgnoreCase)) return false;
        return value.Length == 0 || Alignment(c, value);
    }

    static double Rating(Creature c) => c.IsPC ? c.TotalLevel : c.ChallengeRating;

    static IEnumerable<int> Numbers(string list) =>
        list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => int.TryParse(s, out int n) ? n : -1);

    static bool Alignment(Creature c, string name, bool strict = false) => name.ToLowerInvariant() switch
    {
        "good" => CreatureRules.GoodEvil(c.GoodEvil) == NwRules.AlignGood,
        "evil" => CreatureRules.GoodEvil(c.GoodEvil) == NwRules.AlignEvil,
        "lawful" => CreatureRules.LawChaos(c.LawfulChaotic) == NwRules.AlignLawful,
        "chaotic" => CreatureRules.LawChaos(c.LawfulChaotic) == NwRules.AlignChaotic,
        "neutral" => CreatureRules.GoodEvil(c.GoodEvil) == NwRules.AlignNeutral || CreatureRules.LawChaos(c.LawfulChaotic) == NwRules.AlignNeutral,
        _ => !strict && false,
    };

    static IEnumerable<Row> Of(World w, params string[] events) =>
        Rows(w).Values.Where(r => events.Any(e => r.Event.Equals(e, StringComparison.OrdinalIgnoreCase)));

    // ------------------------------------------------------------------ the events

    /// <summary>A creature was killed by (or for) a player: the KillType and KillCR rows.</summary>
    public static void Killed(World w, Creature victim, Creature pc)
    {
        if (victim.IsPC) return;
        var rows = Of(w, "KillType", "KillCR").Where(r => Matches(w, victim, r.Param)).ToList();
        if (rows.Count == 0) return;
        foreach (var row in rows)
        {
            Count(w, pc, row);
            if (row.Party <= 0) continue;
            var party = PartyService.Of(w).PartyOf(pc);
            if (party.Sum(m => 1 + AssociateService.AllAssociates(w, m).Count(x => !x.IsDead)) > row.Party) continue;
            foreach (var m in party)
                if (m != pc && !m.IsDead && (!row.Area || m.Area == pc.Area)) Count(w, m, row);
        }
    }

    /// <summary>A creature was hurt by another: the FightType rows (a player on either side).</summary>
    public static void Fought(World w, Creature victim, GameObject? damager)
    {
        if (damager is not Creature hurter || hurter == victim) return;
        var rows = Of(w, "FightType").ToList();
        if (rows.Count == 0) return;
        if (victim.IsPC)
            foreach (var row in rows.Where(r => Matches(w, hurter, r.Param))) Count(w, victim, row);
        else if (AssociateService.PlayerMaster(w, hurter) is { } pc)
            foreach (var row in rows.Where(r => Matches(w, victim, r.Param))) Count(w, pc, row);
    }

    /// <summary>A player failed a saving throw of that type: the SaveFail rows.</summary>
    public static void SaveFailed(World w, GameObject target, int saveType)
    {
        if (target is not Creature { IsPC: true } pc) return;
        foreach (var row in Of(w, "SaveFail"))
            if (SaveTypeIs(row.Param, saveType)) Count(w, pc, row);
    }

    static bool SaveTypeIs(string param, int saveType)
    {
        if (int.TryParse(param, out int n)) return n == saveType;
        string want = param.Replace(" ", "").Replace("_", "").ToLowerInvariant();
        string have = CreatureRules.SaveTypeLabel(saveType).Replace(" ", "").ToLowerInvariant();
        return want.Length > 0 && (have == want || have.StartsWith(want));
    }
}
