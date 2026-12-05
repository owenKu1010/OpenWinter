using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What shaped soulmelds do to their shaper, the part that is a typed bonus to a skill, a saving throw, an ability or a
/// check (kept with <see cref="ForkBonuses"/>, so the book's stacking rule holds: of one type the best counts).
/// fork_meld_bonus.2da, a row each: Meld (the Label of fork_meld), When (ALWAYS, or LINK:&lt;chakra&gt; for what a link to
/// that chakra adds; TOTEM is the totem chakra), Items (separated by '|': a label of skills.2da, an ability, Fortitude,
/// Reflex, Will, AllSaves, Check:Str..., or one of the real effects: AC, the armour class, of the type given (armor, natural, shield, deflection, dodge); SR, spell
/// resistance; Initiative, of the type given; Immune:<Disease, Fear, Poison, Mind...>; Resist:<Acid, Cold, Electrical, Fire, Sonic>), Type (the bonus type), Flat and Per (the bonus is Flat plus Per for each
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
        if (IsEffect(name)) return name;
        if (!name.Equals("Check", StringComparison.OrdinalIgnoreCase) && !name.Contains(':') && w.Resources.TwoDA("skills").Find("Label", name) is >= 0 and var row)
            return "Skill:" + row;
        return name.Contains(':') || NwRulesNames.Contains(name, StringComparer.OrdinalIgnoreCase) ? name : null;
    }

    static readonly string[] NwRulesNames = ["Str", "Dex", "Con", "Int", "Wis", "Cha", "AllSaves", "Fortitude", "Reflex", "Will", "AllSkills"];

    static List<Given> Bonuses(World w, Creature c)
    {
        var list = new List<Given>();
        if (!Enabled(w) || InDeadMagic(w, c)) return list;
        list.AddRange(FeatBonuses(w, c));
        list.AddRange(AbilityBonuses(w, c));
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

    /// <summary>Tag of the effects given here (armour class, spell resistance, initiative, immunities, resistances).</summary>
    public const string EffectTag = "OW_INCARNUM_EFFECT", LocalEffects = "OW_INC_EFFECTS";

    static bool IsEffect(string item) =>
        item.Equals("AC", StringComparison.OrdinalIgnoreCase) || item.Equals("SR", StringComparison.OrdinalIgnoreCase) ||
        item.Equals("Initiative", StringComparison.OrdinalIgnoreCase) || item.StartsWith("Immune:", StringComparison.OrdinalIgnoreCase) ||
        item.StartsWith("Resist:", StringComparison.OrdinalIgnoreCase);

    static int AcKind(string type) => type.ToLowerInvariant() switch
    {
        "natural" => NwRules.AcNatural, "shield" => NwRules.AcShield, "deflection" => NwRules.AcDeflection,
        "dodge" => NwRules.AcDodge, _ => NwRules.AcArmour,
    };

    // ForkInitiative's bonus types
    static int InitiativeType(string type) => type.ToLowerInvariant() switch
    {
        "morale" => 1, "insight" => 2, "luck" => 3, "competence" => 4, "enhancement" => 5, "sacred" => 7, "profane" => 8, _ => 0,
    };

    static int ImmunityOf(string name) => name.ToLowerInvariant() switch
    {
        "mind" => NwRules.ImmunityMind, "poison" => NwRules.ImmunityPoison, "disease" => NwRules.ImmunityDisease,
        "fear" => NwRules.ImmunityFear, "paralysis" => NwRules.ImmunityParalysis, "sleep" => NwRules.ImmunitySleep,
        "death" => NwRules.ImmunityDeath, "abilitydecrease" => NwRules.ImmunityAbilityDecrease, "criticalhit" => NwRules.ImmunityCriticalHit, "knockdown" => NwRules.ImmunityKnockdown,
        _ => NwRules.ImmunityNone,
    };

    static int DamageOf(string name) => name.ToLowerInvariant() switch
    {
        "acid" => CombatK.DamageAcid, "cold" => CombatK.DamageCold, "electrical" => CombatK.DamageElectrical,
        "fire" => CombatK.DamageFire, "sonic" => CombatK.DamageSonic, _ => 0,
    };

    /// <summary>Makes the creature's bonuses match its soulmelds, its essentia and its links (only changes what changed).</summary>
    public static void ApplyBonuses(World w, Creature c)
    {
        ForkSoulborn.Refresh(w, c);
        var want = Bonuses(w, c);
        var fx = want.Where(g => IsEffect(g.Item)).ToList();
        var typed = want.Where(g => !IsEffect(g.Item)).ToList();
        string sign = string.Join(';', typed.Select(g => $"{g.Source}={g.Item}={g.Type}={g.Value}"));
        if (sign != c.Locals.Strings.GetValueOrDefault(LocalBonuses, ""))
        {
            ForkBonuses.Revoke(w, c, BonusSource);
            foreach (var g in typed) ForkBonuses.Grant(w, c, g.Source, g.Item, g.Type, g.Value, "Session");
            if (sign.Length == 0) c.Locals.Strings.Remove(LocalBonuses); else c.Locals.Strings[LocalBonuses] = sign;
        }
        ApplyEffects(w, c, fx);
    }

    // The effects are real ones (the engine works out what counts); redone only if they are not as wanted.
    static void ApplyEffects(World w, Creature c, List<Given> fx)
    {
        string sign = string.Join(';', fx.Select(g => $"{g.Item}={g.Type}={g.Value}").OrderBy(s => s, StringComparer.Ordinal));
        int have = c.Effects.Count(e => e.Tag == EffectTag);
        if (sign == c.Locals.Strings.GetValueOrDefault(LocalEffects, "") && have >= fx.Count(g => Make(w, c, g) != null)) return;
        var system = w.System<EffectSystem>();
        system.RemoveWhere(c, e => e.Tag == EffectTag, includeHidden: true);
        var k = EffectConstants.Of(w);
        foreach (var g in fx)
            if (Make(w, c, g) is { } e) system.Apply(e, k.Permanent, c, 0);
        if (sign.Length == 0) c.Locals.Strings.Remove(LocalEffects); else c.Locals.Strings[LocalEffects] = sign;
    }

    static Effect? Make(World w, Creature c, Given g)
    {
        var k = EffectConstants.Of(w);
        Effect e;
        string item = g.Item;
        if (item.Equals("AC", StringComparison.OrdinalIgnoreCase))
        {
            e = new Effect { Type = NwRules.EffectAcIncrease, SubType = k.Extraordinary };
            e.Ints[0] = g.Value; e.Ints[1] = AcKind(g.Type); e.Ints[2] = NwRules.AcVsDamageTypeAll;
        }
        else if (item.Equals("SR", StringComparison.OrdinalIgnoreCase))
        {
            e = new Effect { Type = NwRules.EffectSpellResistanceIncrease, SubType = k.Extraordinary };
            e.Ints[0] = g.Value;
        }
        else if (item.Equals("Initiative", StringComparison.OrdinalIgnoreCase))
        {
            e = ForkInitiative.Make(w, g.Value, InitiativeType(g.Type));
            e.SubType = k.Extraordinary;
        }
        else if (item.StartsWith("Immune:", StringComparison.OrdinalIgnoreCase))
        {
            int kind = ImmunityOf(item[7..]);
            if (kind == NwRules.ImmunityNone) return null;
            e = new Effect { Type = NwRules.EffectImmunity, SubType = k.Extraordinary };
            e.Ints[0] = kind;
        }
        else
        {
            int dmg = DamageOf(item[(item.IndexOf(':') + 1)..]);
            if (dmg == 0) return null;
            e = new Effect { Type = k.DamageResistance, SubType = k.Extraordinary };
            e.Ints[0] = dmg; e.Ints[1] = g.Value;
        }
        e.Creator = c.Id;
        e.Tag = EffectTag;
        return e;
    }
}
