using OpenWinter.Aurora.Formats;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Race looks (fork additions, requests 20 and 21), purely what is drawn: no rule, size or number changes; both rule sets.
/// <para>Request 20, appearance.2da: <see cref="KeepBodyColumn"/> 1 keeps the part-based skeleton model's own meshes (a
/// lion's or a horse's body under a part-built upper body: half-lion, centaur, half-goat, wing-serpent folk), where a
/// part-based model is otherwise only bones. <see cref="HidePartsColumn"/> lists body parts not drawn
/// ("pelvis;legr;legl", or the groups legs, feet, arms, hands). Rows without them are drawn as before.</para>
/// <para>Request 21, fork_race_heads.2da (Race, Gender, Heads, Head, Skin, Wings, Tail, Scale; request 320 adds Hair,
/// Tattoo1, Tattoo2): the heads a race may choose at character creation and its starting head, colours, wings, tail and
/// scale. A row for the gender (0 male,
/// 1 female) wins over one with Gender ****. Heads "1;4;10-15": numbers whose model is missing (pack not installed) are
/// skipped, and when none is left every head stays choosable, as before. **** leaves a default alone.</para>
/// </summary>
public static class ForkRaceLooks
{
    public const string KeepBodyColumn = "ForkKeepBody", HidePartsColumn = "ForkHideParts", Table = "fork_race_heads";
    /// <summary>The model scale a character was made with (a float, 1 normal); written at creation from the table's Scale.</summary>
    public const string ScaleLocal = "OW_LOOK_SCALE";

    /// <summary>Part-based body part names, in Appearance.BodyParts order.</summary>
    public static readonly string[] PartNames =
    {
        "head", "neck", "chest", "pelvis", "belt", "shor", "shol", "bicepr", "bicepl", "forer", "forel",
        "handr", "handl", "legr", "legl", "shinr", "shinl", "footr", "footl",
    };

    static readonly Dictionary<string, string[]> Groups = new(StringComparer.OrdinalIgnoreCase)
    {
        ["legs"] = new[] { "legr", "legl", "shinr", "shinl" },
        ["feet"] = new[] { "footr", "footl" },
        ["arms"] = new[] { "shor", "shol", "bicepr", "bicepl", "forer", "forel" },
        ["hands"] = new[] { "handr", "handl" },
    };

    /// <summary>appearance.2da (request 275): "m" or "f" makes a part-based appearance wear that gender's models
    /// whatever the creature's gender (a pack that only has male parts). Only the look: the gender itself is unchanged.</summary>
    public const string PartGenderColumn = "ForkPartGender";

    /// <summary>The letter the part models of this row and gender are named with: p&lt;letter&gt;&lt;race&gt;&lt;phenotype&gt;.</summary>
    public static char PartGender(TwoDA appearance, int row, int gender) =>
        appearance.Get(row, PartGenderColumn).Trim().ToLowerInvariant() switch { "m" => 'm', "f" => 'f', _ => gender == 1 ? 'f' : 'm' };

    /// <summary>Request 283: a row with <see cref="PartGenderColumn"/> wears a pack that may have only some part numbers
    /// and robes. Its missing armour parts show the creature's own body parts, and a robe it lacks hides nothing.</summary>
    public static bool HasPartialParts(TwoDA appearance, int row) =>
        appearance.Get(row, PartGenderColumn).Trim().ToLowerInvariant() is "m" or "f";

    /// <summary>The part numbers to try, in order, until a model is found: the one wanted, then (partial rows,
    /// request 283) the creature's own body part number, then 1.</summary>
    public static int[] PartNumbers(bool partial, int number, int body) =>
        new[] { number, partial && body > 0 ? body : number, 1 }.Distinct().ToArray();

    /// <summary>appearance.2da (request 310): body parts that always show the creature's own body part, whatever the
    /// armour's part number (clawed feet, feathered legs). Written like <see cref="HidePartsColumn"/>. Robes still hide
    /// what parts_robe.2da says.</summary>
    public const string OwnPartsColumn = "ForkOwnParts";

    /// <summary>The body parts the appearance row never covers with armour parts (request 310).</summary>
    public static HashSet<string> OwnParts(TwoDA appearance, int row) => PartList(appearance.Get(row, OwnPartsColumn));

    /// <summary>The appearance row keeps its skeleton's own meshes (request 20).</summary>
    public static bool KeepsBody(TwoDA appearance, int row) => appearance.GetInt(row, KeepBodyColumn, 0) != 0;

    /// <summary>The body parts the appearance row doesn't draw (request 20); unknown names are ignored.</summary>
    public static HashSet<string> HiddenParts(TwoDA appearance, int row) => PartList(appearance.Get(row, HidePartsColumn));

    static HashSet<string> PartList(string text)
    {
        var parts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in text.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Groups.TryGetValue(name, out var group)) parts.UnionWith(group);
            else if (Array.IndexOf(PartNames, name.ToLowerInvariant()) >= 0) parts.Add(name.ToLowerInvariant());
        }
        return parts;
    }

    /// <summary>The table row for a race and gender: the gender's own, else the race's with Gender ****; -1 for none.</summary>
    public static int Row(TwoDA table, int race, int gender)
    {
        int any = -1;
        for (int r = 0; r < table.RowCount; r++)
        {
            if (table.GetInt(r, "Race", -1) != race) continue;
            int g = table.GetInt(r, "Gender", -1);
            if (g == gender) return r;
            if (g < 0 && any < 0) any = r;
        }
        return any;
    }

    /// <summary>The heads the race may choose among those with models (request 21): its list's, or all when it has none left.</summary>
    public static List<int> Heads(TwoDA table, int race, int gender, IReadOnlyList<int> existing)
    {
        int row = Row(table, race, gender);
        if (row < 0) return existing.ToList();
        var allowed = Numbers(table.Get(row, "Heads"));
        var kept = existing.Where(allowed.Contains).ToList();
        return kept.Count > 0 ? kept : existing.ToList();
    }

    /// <summary>The race's starting looks (request 21); a field is null where the table leaves it alone.</summary>
    public static (int? Head, int? Skin, int? Wings, int? Tail, float? Scale, int? Hair, int? Tattoo1, int? Tattoo2) Defaults(TwoDA table, int race, int gender)
    {
        int row = Row(table, race, gender);
        if (row < 0) return default;
        int? I(string column) => table.IsEmpty(row, column) ? null : table.GetInt(row, column, 0);
        float scale = table.GetFloat(row, "Scale", 0);
        return (I("Head"), I("Skin"), I("Wings"), I("Tail"), scale > 0 ? scale : null, I("Hair"), I("Tattoo1"), I("Tattoo2"));
    }

    /// <summary>
    /// Puts the race's starting looks on a character being made (request 21): head (or the first head it may choose when
    /// the old one isn't allowed), skin, hair and tattoo colours, wings and tail. <paramref name="heads"/> is what <see cref="Heads"/> gave.
    /// </summary>
    public static void ApplyDefaults(TwoDA table, int race, int gender, IReadOnlyList<int> heads, int[] bodyParts, int[] colors, ref int wings, ref int tail)
    {
        var d = Defaults(table, race, gender);
        if (bodyParts.Length > 0)
        {
            if (d.Head is { } head && heads.Contains(head)) bodyParts[0] = head;
            else if (heads.Count > 0 && !heads.Contains(bodyParts[0])) bodyParts[0] = heads[0];
        }
        // in the order of Appearance.Colors: skin, hair, tattoo 1, tattoo 2
        int?[] starting = { d.Skin, d.Hair, d.Tattoo1, d.Tattoo2 };
        for (int i = 0; i < starting.Length && i < colors.Length; i++)
            if (starting[i] is { } colour) colors[i] = colour;
        if (d.Wings is { } w) wings = w;
        if (d.Tail is { } t) tail = t;
    }

    /// <summary>"1;4;10-15" as numbers.</summary>
    public static HashSet<int> Numbers(string text)
    {
        var set = new HashSet<int>();
        foreach (var piece in text.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int dash = piece.IndexOf('-', 1);
            if (dash > 0 && int.TryParse(piece[..dash], out int from) && int.TryParse(piece[(dash + 1)..], out int to))
                for (int n = from; n <= to && n - from < 1000; n++) set.Add(n);
            else if (int.TryParse(piece, out int one)) set.Add(one);
        }
        return set;
    }
}
