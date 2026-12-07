using System.Globalization;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What the pacts give while they last: the vestiges' standing powers (fork_vestige_ab rows of Kind PASSIVE, and TOGGLE rows
/// turned on), the pact augmentation picks and the vestige's protection. Typed bonuses go through <see cref="ForkBonuses"/>
/// (source <see cref="SourcePrefix"/>…, best of a type counts); what ForkBonuses has no item for is a real effect tagged
/// <see cref="EffectTag"/>: ER:&lt;energy&gt; (energy resistance; 999 or more = immunity), DR (value/—, or DR:&lt;n&gt;/&lt;bypass&gt;),
/// Feat:&lt;feat.2da LABEL&gt;, SeeInvisible, TrueSeeing, Darkvision, Conceal (miss %), NaturalAC, FastHeal (regeneration n a round).
/// Each pact also puts on the creature a supernatural marker effect with the vestige's spells.2da row (fork_vestige Spell),
/// so what looks for PRC8's vestige effect (turning, keeping form) still finds it.
/// </summary>
public static partial class ForkBinding
{
    /// <summary>One power of a vestige (fork_vestige_ab).</summary>
    /// <summary>One power of a vestige (fork_vestige_ab). FeatRank: its place in ToM table 1-9 for a Bind Vestige feat binder (1 the first, 2 Practiced Binder's; 0 not given then).</summary>
    public sealed record Ability(int Row, string Vestige, string Label, string Name, string Kind, string Items, int MinLevel, bool NeedsSign, int FeatRank);

    public static IEnumerable<Ability> AbilitiesOf(World w, string vestigeLabel)
    {
        var t = w.Resources.TwoDA(AbilityTable);
        for (int r = 0; r < t.RowCount; r++)
            if (string.Equals(Cell(t, r, "Vestige"), vestigeLabel, StringComparison.OrdinalIgnoreCase) && AbilityAt(w, r) is { } a) yield return a;
    }

    public static Ability? AbilityAt(World w, int row)
    {
        var t = w.Resources.TwoDA(AbilityTable);
        if (row < 0 || row >= t.RowCount || Cell(t, row, "Label").Length == 0) return null;
        return new Ability(row, Cell(t, row, "Vestige"), Cell(t, row, "Label"), Cell(t, row, "Name") is { Length: > 0 } n ? n : Cell(t, row, "Label"),
            Cell(t, row, "Kind").ToUpperInvariant(), Cell(t, row, "Items"), t.GetInt(row, "MinLevel", 0), Cell(t, row, "Sign") == "1", t.GetInt(row, "FeatRank", 0));
    }

    /// <summary>The creature local (int) that turns a TOGGLE power on.</summary>
    public const string LocalToggle = "OW_BND_TG_";
    /// <summary>
    /// The creature local (int) that is 1 while a TOGGLE power is both held and turned on (request 675): fork_auraeffect's Local column
    /// names it (the prefix and the power's Label), so a vestige's aura goes with the pact and the switch.
    /// </summary>
    public const string LocalOn = "OW_BND_ON_";

    /// <summary>The powers the creature has now: of every pact, those its binder level reaches (and that want the sign shown, only while it shows).</summary>
    public static IEnumerable<(Pact Pact, Vestige Vestige, Ability Ability)> Powers(World w, Creature c)
    {
        if (!On(w)) yield break;
        int feat = FeatPowers(w, c);
        foreach (var p in Pacts(c))
        {
            if (VestigeOf(w, p.Vestige) is not { } v) continue;
            int ebl = PowerLevel(w, c, v.Label);
            foreach (var a in AbilitiesOf(w, v.Label))
                if (ebl >= a.MinLevel && (!a.NeedsSign || SignShows(w, c, p)) && (feat == 0 || a.FeatRank is > 0 && a.FeatRank <= feat)) yield return (p, v, a);
        }
    }

    readonly record struct Given(string Source, string Item, string Type, int Value);

    static readonly string[] EffectItems = ["ER:", "DR", "Feat:", "SeeInvisible", "TrueSeeing", "Darkvision", "Conceal", "NaturalAC", "FastHeal"];

    static bool IsEffectItem(string item) => EffectItems.Any(x => x.EndsWith(':') ? item.StartsWith(x, StringComparison.OrdinalIgnoreCase) : item.Split(':')[0].Equals(x, StringComparison.OrdinalIgnoreCase));

    /// <summary>Parses "item=type=amount;…" (amount a <see cref="Formula"/>, 1 when left out).</summary>
    static IEnumerable<(string Item, string Type, int Value)> ParseItems(World w, Creature c, string items)
    {
        foreach (var part in items.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var bits = part.Split('=');
            string item = bits[0].Trim();
            if (item.Length == 0 || item == "****") continue;
            string type = bits.Length > 1 && bits[1].Trim().Length > 0 ? bits[1].Trim() : "untyped";
            int value = bits.Length > 2 ? Formula(bits[2], w, c, 1) : 1;
            yield return (item, type, value);
        }
    }

    /// <summary>Everything the pacts give now, split into typed bonuses and effects.</summary>
    static (List<Given> Bonuses, List<Given> Effects) Wanted(World w, Creature c)
    {
        var bonuses = new List<Given>();
        var effects = new List<Given>();
        void Add(string source, string item, string type, int value)
        {
            if (value == 0 && !IsEffectItem(item)) return;
            (IsEffectItem(item) ? effects : bonuses).Add(new Given(source, item, type, value));
        }
        if (!On(w) || Pacts(c).Count == 0) return (bonuses, effects);
        foreach (var (p, v, a) in Powers(w, c))
        {
            if (a.Kind is not ("PASSIVE" or "TOGGLE")) continue;
            if (a.Kind == "TOGGLE" && c.Locals.Ints.GetValueOrDefault(LocalToggle + a.Label) == 0) continue;
            int i = 0;
            foreach (var (item, type, value) in ParseItems(w, c, a.Items))
                Add($"{SourcePrefix}{v.Label}/{a.Label}/{i++}", item, type, value);
        }
        // Pact augmentation: the picks stack (ToM p.10), each a source of its own.
        var augs = AllAugments(w).ToDictionary(a => a.Label, StringComparer.OrdinalIgnoreCase);
        int n = 0;
        foreach (string pick in ChosenAugments(c).Take(Augmentations(BinderClassLevel(w, c))))
            if (augs.TryGetValue(pick, out var aug))
                Add($"{SourcePrefix}AUG/{n++}", aug.Item, aug.Type.Length > 0 ? aug.Type : "untyped", Formula(aug.Amount, w, c, 1));
        // The vestige's protection.
        var prot = ProtectionAt(BinderClassLevel(w, c));
        if ((prot & Protection.Fear) != 0) Add(SourcePrefix + "PROT/Fear", "Immune:Fear", "untyped", 1);
        if ((prot & Protection.SlipperyMind) != 0) Add(SourcePrefix + "PROT/Slippery", "SlipperyMind", "untyped", 1);   // request 675
        if ((prot & Protection.LevelDrain) != 0) Add(SourcePrefix + "PROT/Drain", "Immune:NegativeLevel", "untyped", 1);
        if ((prot & Protection.Mind) != 0) Add(SourcePrefix + "PROT/Mind", "Immune:Mind", "untyped", 1);
        return (Merge(bonuses), effects);
    }

    // Augmentation picks repeat on purpose (+5 hp twice = +10); typed bonuses of one source and item would replace each other, so the
    // same item from repeated augmentation sources is summed into one untyped amount here (insight bonuses of one pick stack, ToM p.10).
    static List<Given> Merge(List<Given> list)
    {
        var aug = list.Where(g => g.Source.StartsWith(SourcePrefix + "AUG/", StringComparison.Ordinal)).GroupBy(g => (g.Item, g.Type))
            .Select(gr => new Given($"{SourcePrefix}AUG/{gr.Key.Item}", gr.Key.Item, gr.Key.Type == "insight" ? "untyped" : gr.Key.Type, gr.Sum(g => g.Value)));
        return list.Where(g => !g.Source.StartsWith(SourcePrefix + "AUG/", StringComparison.Ordinal)).Concat(aug).ToList();
    }

    /// <summary>Makes the creature's bonuses and effects match its pacts now (only what changed is redone).</summary>
    public static void Apply(World w, Creature c)
    {
        var (bonuses, effects) = Wanted(w, c);
        SyncOn(w, c);
        // "HP" (pact augmentation's +5 hit points) is ForkBonuses' maximum hit point item (request 675).
        ForkBonuses.Replace(w, c, SourcePrefix, bonuses.Select(g => (g.Source, g.Item, g.Type, g.Value)).ToList());
        var fx = effects.ToList();
        // the marker effects: one per pact
        foreach (var p in On(w) ? Pacts(c) : [])
            if (VestigeOf(w, p.Vestige) is { Spell: >= 0 } v) fx.Add(new Given(SourcePrefix + "MARK/" + v.Label, "Mark", "untyped", v.Spell));
        ApplyEffects(w, c, fx);
    }

    static bool IsOurs(Effect e) => e.Tag == EffectTag;

    static void ApplyEffects(World w, Creature c, List<Given> fx)
    {
        string sign = string.Join(';', fx.Select(g => $"{g.Item}={g.Type}={g.Value}").OrderBy(s => s, StringComparer.Ordinal));
        if (sign == (c.Locals.Strings.GetValueOrDefault(LocalEffects) ?? "") && c.Effects.Count(IsOurs) >= fx.Count(g => Make(w, c, g) != null)) return;
        var system = w.System<EffectSystem>();
        system.RemoveWhere(c, IsOurs, includeHidden: true);
        var k = EffectConstants.Of(w);
        foreach (var g in fx)
            if (Make(w, c, g) is { } e) system.Apply(e, k.Permanent, c, 0);
        if (sign.Length == 0) c.Locals.Strings.Remove(LocalEffects); else c.Locals.Strings[LocalEffects] = sign;
    }

    static int DamageOf(string name) => name.Trim().ToLowerInvariant() switch
    {
        "acid" => CombatK.DamageAcid, "cold" => CombatK.DamageCold, "electrical" or "electricity" => CombatK.DamageElectrical,
        "fire" => CombatK.DamageFire, "sonic" => CombatK.DamageSonic, _ => 0,
    };

    static Effect? Make(World w, Creature c, Given g)
    {
        var k = EffectConstants.Of(w);
        Effect e;
        string item = g.Item;
        if (item == "Mark")
        {
            // AC +0: does nothing itself; the spell row is what others look for
            e = new Effect { Type = NwRules.EffectAcIncrease, SubType = k.Supernatural, SpellId = g.Value };
            e.Ints[1] = NwRules.AcDodge; e.Ints[2] = NwRules.AcVsDamageTypeAll;
        }
        else if (item.StartsWith("ER:", StringComparison.OrdinalIgnoreCase))
        {
            int dmg = DamageOf(item[3..]);
            if (dmg == 0 || g.Value <= 0) return null;
            if (g.Value >= 999)
            {
                e = new Effect { Type = k.DamageImmunityIncrease, SubType = k.Supernatural };
                e.Ints[0] = dmg; e.Ints[1] = 100;
            }
            else
            {
                e = new Effect { Type = k.DamageResistance, SubType = k.Supernatural };
                e.Ints[0] = dmg; e.Ints[1] = g.Value;
            }
        }
        else if (item.Split(':')[0].Equals("DR", StringComparison.OrdinalIgnoreCase))
        {
            // "DR" with the value (n/—), or "DR:n/bypass" (the bypass as ForkReduction reads it: - silver cold_iron adamantine magic good evil lawful chaotic …)
            int amount = g.Value;
            string bypass = "-";
            if (item.Contains(':'))
            {
                var spec = item[(item.IndexOf(':') + 1)..].Split('/');
                if (int.TryParse(spec[0], out int n)) amount = n;
                if (spec.Length > 1 && spec[1].Trim() is { Length: > 0 } b and not "—") bypass = b.ToLowerInvariant();
            }
            if (amount <= 0) return null;
            e = new Effect { Type = k.DamageReduction, SubType = k.Supernatural };
            e.Ints[0] = amount;
            e.Strings[ForkReduction.BypassString] = bypass;
        }
        else if (item.StartsWith("Feat:", StringComparison.OrdinalIgnoreCase))
        {
            if (w.Resources.TwoDA("feat").Find("LABEL", item[5..].Trim()) is not (>= 0 and var feat)) return null;
            e = new Effect { Type = NwRules.EffectBonusFeat, SubType = k.Supernatural };
            e.Ints[0] = feat;
        }
        else if (item.Equals("SeeInvisible", StringComparison.OrdinalIgnoreCase) || item.Equals("TrueSeeing", StringComparison.OrdinalIgnoreCase))
            e = new Effect { Type = k[item.Equals("TrueSeeing", StringComparison.OrdinalIgnoreCase) ? "EFFECT_TYPE_TRUESEEING" : "EFFECT_TYPE_SEEINVISIBLE"], SubType = k.Supernatural };
        else if (item.Equals("Darkvision", StringComparison.OrdinalIgnoreCase))
            e = new Effect { Type = CombatK.EffectUltravision, SubType = k.Supernatural };
        else if (item.Equals("Conceal", StringComparison.OrdinalIgnoreCase))
        {
            e = new Effect { Type = CombatK.EffectConcealment, SubType = k.Supernatural };
            e.Ints[0] = Math.Clamp(g.Value, 1, 100); e.Ints[1] = CombatK.MissNormal;
        }
        else if (item.Equals("NaturalAC", StringComparison.OrdinalIgnoreCase))
        {
            if (g.Value <= 0) return null;
            e = new Effect { Type = NwRules.EffectAcIncrease, SubType = k.Supernatural };
            e.Ints[0] = g.Value; e.Ints[1] = NwRules.AcNatural; e.Ints[2] = NwRules.AcVsDamageTypeAll;
        }
        else if (item.Equals("FastHeal", StringComparison.OrdinalIgnoreCase))
        {
            if (g.Value <= 0) return null;
            e = new Effect { Type = k.Regenerate, SubType = k.Supernatural };
            e.Ints[0] = g.Value; e.Ints[1] = 6000;
        }
        else return null;
        e.Creator = c.Id;
        e.Tag = EffectTag;
        return e;
    }

    /// <summary>Sets <see cref="LocalOn"/> for each TOGGLE power held and on, and clears it for the rest.</summary>
    static void SyncOn(World w, Creature c)
    {
        var on = On(w) ? Powers(w, c).Where(x => x.Ability.Kind == "TOGGLE" && c.Locals.Ints.GetValueOrDefault(LocalToggle + x.Ability.Label) != 0)
            .Select(x => LocalOn + x.Ability.Label).ToHashSet(StringComparer.Ordinal) : [];
        foreach (var key in c.Locals.Ints.Keys.Where(k => k.StartsWith(LocalOn, StringComparison.Ordinal) && !on.Contains(k)).ToList()) c.Locals.Ints.Remove(key);
        foreach (var key in on) c.Locals.Ints[key] = 1;
    }

    /// <summary>Turns a TOGGLE power on or off (only while it is the creature's).</summary>
    public static bool SetToggle(World w, Creature c, string label, bool on)
    {
        if (!Powers(w, c).Any(x => x.Ability.Kind == "TOGGLE" && string.Equals(x.Ability.Label, label, StringComparison.OrdinalIgnoreCase))) return false;
        if (on) c.Locals.Ints[LocalToggle + label] = 1; else c.Locals.Ints.Remove(LocalToggle + label);
        Apply(w, c);
        w.MarkChanged(c);
        return true;
    }
}
