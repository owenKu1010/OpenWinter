using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What shaped soulmelds do to their shaper, the part that is a typed bonus to a skill, a saving throw, an ability or a
/// check (kept with <see cref="ForkBonuses"/>, so the book's stacking rule holds: of one type the best counts).
/// fork_meld_bonus.2da, a row each: Meld (the Label of fork_meld), When (ALWAYS, or LINK:&lt;chakra&gt; for what a link to
/// that chakra adds; TOTEM is the totem chakra), Items (separated by '|': a label of skills.2da, an ability, Fortitude,
/// Reflex, Will, AllSaves, Check:Str..., or AC: the armour class, as a real effect of the type given: armor, natural,
/// shield, deflection or dodge), Type (the bonus type), Flat and Per (the bonus is Flat plus Per for each
/// essentia in the soulmeld). A skill the game does not have is passed over. In a dead magic zone nothing counts.
/// </summary>
public static partial class ForkIncarnum
{
    public const string BonusTable = "fork_meld_bonus";
    /// <summary>Source prefix of the bonuses given here, and the creature local string that records what was given.</summary>
    public const string BonusSource = "OW_INCARNUM_FX/", LocalBonuses = "OW_INC_FX";

    readonly record struct Given(string Source, string Item, string Type, int Value);

    static string? SkillItem(World w, string name)
    {
        if (name.Equals("AC", StringComparison.OrdinalIgnoreCase)) return "AC";
        if (!name.Equals("Check", StringComparison.OrdinalIgnoreCase) && !name.Contains(':') && w.Resources.TwoDA("skills").Find("Label", name) is >= 0 and var row)
            return "Skill:" + row;
        return name.Contains(':') || NwRulesNames.Contains(name, StringComparer.OrdinalIgnoreCase) ? name : null;
    }

    static readonly string[] NwRulesNames = ["Str", "Dex", "Con", "Int", "Wis", "Cha", "AllSaves", "Fortitude", "Reflex", "Will", "AllSkills"];

    static List<Given> Bonuses(World w, Creature c)
    {
        var list = new List<Given>();
        if (!Enabled(w) || InDeadMagic(w, c)) return list;
        var t = w.Resources.TwoDA(BonusTable);
        if (t.RowCount == 0) return list;
        var shaped = ShapedMelds(c);
        for (int row = 0; row < t.RowCount; row++)
        {
            string label = t.Get(row, "Meld");
            int at = shaped.FindIndex(s => MeldOf(w, s.Meld) is { } m && string.Equals(m.Label, label, StringComparison.OrdinalIgnoreCase));
            if (at < 0) continue;
            var s = shaped[at];
            string when = t.Get(row, "When");
            if (when.StartsWith("LINK:", StringComparison.OrdinalIgnoreCase))
            {
                if (!Enum.TryParse<Chakra>(when[5..], true, out var k) || (s.Links & k) == 0) continue;
            }
            else if (!when.Equals("ALWAYS", StringComparison.OrdinalIgnoreCase)) continue;
            int value = t.GetInt(row, "Flat") + t.GetInt(row, "Per") * s.Essentia;
            if (value == 0) continue;
            int n = 0;
            foreach (var name in t.Get(row, "Items").Split('|', StringSplitOptions.RemoveEmptyEntries))
                if (SkillItem(w, name) is { } item) list.Add(new Given($"{BonusSource}{at}/{row}/{n++}", item, t.Get(row, "Type"), value));
        }
        return list;
    }

    /// <summary>Tag of the armour class effects given here.</summary>
    public const string AcTag = "OW_INCARNUM_AC";

    static int AcKind(string type) => type.ToLowerInvariant() switch
    {
        "natural" => NwRules.AcNatural, "shield" => NwRules.AcShield, "deflection" => NwRules.AcDeflection,
        "dodge" => NwRules.AcDodge, _ => NwRules.AcArmour,
    };

    /// <summary>Makes the creature's bonuses match its soulmelds, its essentia and its links (only changes what changed).</summary>
    public static void ApplyBonuses(World w, Creature c)
    {
        var want = Bonuses(w, c);
        var ac = want.Where(g => g.Item == "AC").ToList();
        var typed = want.Where(g => g.Item != "AC").ToList();
        string sign = string.Join(';', typed.Select(g => $"{g.Source}={g.Item}={g.Type}={g.Value}"));
        if (sign != c.Locals.Strings.GetValueOrDefault(LocalBonuses, ""))
        {
            ForkBonuses.Revoke(w, c, BonusSource);
            foreach (var g in typed) ForkBonuses.Grant(w, c, g.Source, g.Item, g.Type, g.Value, "Session");
            if (sign.Length == 0) c.Locals.Strings.Remove(LocalBonuses); else c.Locals.Strings[LocalBonuses] = sign;
        }
        ApplyAc(w, c, ac);
    }

    // Armour class is a real effect (the engine works out which of a type counts); redone only if it is not as wanted.
    static void ApplyAc(World w, Creature c, List<Given> ac)
    {
        var have = c.Effects.Where(e => e.Tag == AcTag).ToList();
        var wanted = ac.Select(g => (Kind: AcKind(g.Type), g.Value)).OrderBy(x => x).ToList();
        var now = have.Select(e => (Kind: e.Ints[1], Value: e.Ints[0])).OrderBy(x => x).ToList();
        if (wanted.SequenceEqual(now)) return;
        var fx = w.System<EffectSystem>();
        fx.RemoveWhere(c, e => e.Tag == AcTag, includeHidden: true);
        var k = EffectConstants.Of(w);
        foreach (var (kind, value) in wanted)
        {
            var e = new Effect { Type = NwRules.EffectAcIncrease, SubType = k.Extraordinary, Creator = c.Id, Tag = AcTag };
            e.Ints[0] = value;
            e.Ints[1] = kind;
            e.Ints[2] = NwRules.AcVsDamageTypeAll;
            fx.Apply(e, k.Permanent, c, 0);
        }
    }
}
