using System.Runtime.CompilerServices;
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

    readonly record struct Given(string Source, string Item, string Type, int Value, string Cond = "");

    static string? SkillItem(World w, string name)
    {
        if (IsEffect(name) || IsGrant(name) || IsHitPoints(name) || IsLocal(name)) return name;
        if (!name.Equals("Check", StringComparison.OrdinalIgnoreCase) && !name.Contains(':') && w.Resources.TwoDA("skills").Find("Label", name) is >= 0 and var row)
            return "Skill:" + row;
        return name.Contains(':') || NwRulesNames.Contains(name.Split('|')[0], StringComparer.OrdinalIgnoreCase) ? name : null;
    }

    static readonly string[] BlowWords = ["Melee", "Ranged", "Natural", "Unarmed", "Weapon", "Charge", "Incorporeal", "VsHurt", "VsAttackerOfAlly", "Focus", "Favored", "Within30"];

    /// <summary>
    /// The items of an Items cell, split at '|'; a part that is only conditions on a blow ("Melee", "Ranged,Weapon", "Race:24",
    /// "Align:Evil", "As:Fire") stays with the "Attack" or "Damage" before it, so "Damage|Melee|Spot" is two items.
    /// </summary>
    static IEnumerable<string> Items(string cell)
    {
        string? held = null;
        foreach (var part in cell.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            bool condition = held != null && part.Split(',').All(p => BlowWords.Contains(p, StringComparer.OrdinalIgnoreCase)
                || p.StartsWith("Race:", StringComparison.OrdinalIgnoreCase) || p.StartsWith("Subtype:", StringComparison.OrdinalIgnoreCase)
                || p.StartsWith("Align:", StringComparison.OrdinalIgnoreCase) || p.StartsWith("As:", StringComparison.OrdinalIgnoreCase)
                || p.StartsWith("Type:", StringComparison.OrdinalIgnoreCase) || p.StartsWith("Dice:", StringComparison.OrdinalIgnoreCase));
            if (condition) { held += "|" + part; continue; }
            if (held != null) yield return held;
            held = part;
        }
        if (held != null) yield return held;
    }

    static readonly string[] NwRulesNames = ["Str", "Dex", "Con", "Int", "Wis", "Cha", "AllSaves", "Fortitude", "Reflex", "Will", "AllSkills",
        "Attack", "Damage", "Speed", "SwimSpeed", "Grapple", "Trip", "Bullrush", "Disarm", "CritThreat", "AbilityDamage", "FallReduce", "Penetration",
        "CritConfirm", "CritDamage", .. ForkBonuses.FeatHookItems];

    static List<Given> Bonuses(World w, Creature c)
    {
        var list = new List<Given>();
        if (!Enabled(w) || InDeadMagic(w, c)) return list;
        list.AddRange(FeatBonuses(w, c));
        list.AddRange(AbilityBonuses(w, c));
        list.AddRange(ActivatedBonuses(w, c));
        list.AddRange(MeldBonuses(w, c));
        list.AddRange(SharedFrom(w, c));
        if (SoulDefensePoints(c) is > 0 and var guard)   // request 780
        {
            list.Add(new Given(BonusSource + SoulDefense, "AC", "insight", guard));
            list.Add(new Given(BonusSource + SoulDefense, "AllSaves", "insight", guard));
        }
        return list;
    }

    /// <summary>Creature local int: 1 while the master keeps its soulmelds to itself (Share Soulmeld is "at your option").</summary>
    public const string ShareOffLocal = "OW_INC_SHARE_OFF";

    /// <summary>
    /// Share Soulmeld (fork_inc_feat Kind SHARE; A12): the master's soulmelds affect its familiar or animal companion too while it is within
    /// 5 feet (<see cref="ForkCompanion.Touch"/>): what they give as bonuses, effects and creature integers; not their natural attacks,
    /// granted feats, hit points or acts. Worked out again whenever the master's links are looked at (every couple of seconds).
    /// </summary>
    static IEnumerable<Given> SharedFrom(World w, Creature c)
    {
        if (c.AssociateType is not (NwRules.AssociateFamiliar or NwRules.AssociateCompanion) || w.Get(c.Master) is not Creature m || m == c) return [];
        if (!SharesWith(w, m, c) || InDeadMagic(w, m)) return [];
        return MeldBonuses(w, m).Where(g => !IsGrant(g.Item) && !IsHitPoints(g.Item))
            .Select(g => g with { Source = BonusSource + "share/" + g.Source[BonusSource.Length..] }).ToList();
    }

    /// <summary>Whether the master's soulmelds reach that familiar or companion now: the feat, not turned off, the two within 5 feet.</summary>
    public static bool SharesWith(World w, Creature master, Creature other) =>
        Enabled(w) && Owned(w, master, "SHARE") > 0 && master.Locals.Ints.GetValueOrDefault(ShareOffLocal) == 0
        && master.Area != null && master.Area == other.Area && !other.IsDead && !other.IsDestroyed
        && System.Numerics.Vector3.Distance(master.Position, other.Position) <= ForkCompanion.Touch;

    public static bool CanShareMelds(World w, Creature c) => Enabled(w) && Owned(w, c, "SHARE") > 0;

    /// <summary>Turns Share Soulmeld on or off for the creature's familiar and companion (it takes effect at once).</summary>
    public static void SetShareMelds(World w, Creature c, bool on)
    {
        if (on) c.Locals.Ints.Remove(ShareOffLocal); else c.Locals.Ints[ShareOffLocal] = 1;
        foreach (var partner in SharePartners(w, c)) ApplyBonuses(w, partner);
        w.MarkChanged(c);
    }

    /// <summary>The familiar and animal companion of the master that Share Soulmeld could reach (in range or not), and any still holding what it shared.</summary>
    public static IEnumerable<Creature> SharePartners(World w, Creature master)
    {
        bool feat = Owned(w, master, "SHARE") > 0;
        return w.AllObjects.OfType<Creature>().Where(x => x.Master == master.Id && x != master && !x.IsDestroyed
            && x.AssociateType is NwRules.AssociateFamiliar or NwRules.AssociateCompanion
            && (feat || x.Locals.Strings.ContainsKey(LocalBonuses) || x.Locals.Strings.ContainsKey(LocalEffects) || x.Locals.Strings.ContainsKey(LocalLocals))).ToList();
    }

    /// <summary>What the creature's shaped soulmelds give (fork_meld_bonus).</summary>
    static List<Given> MeldBonuses(World w, Creature c)
    {
        var list = new List<Given>();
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
            int value = t.GetInt(row, "Flat") + t.GetInt(row, "Per") * Counted(w, c, s);
            if (value == 0) continue;   // a natural attack has Flat 1: there with no essentia
            int n = 0;
            foreach (var name in Items(t.Get(row, "Items")))
                if (SkillItem(w, name) is { } item) list.Add(new Given($"{BonusSource}{at}/{row}/{n++}", item, t.Get(row, "Type"), value));
        }
        return list;
    }

    /// <summary>Tag of the effects given here (armour class, spell resistance, initiative, immunities, resistances).</summary>
    public const string EffectTag = "OW_INCARNUM_EFFECT", LocalEffects = "OW_INC_EFFECTS";

    /// <summary>
    /// "CountsAs:&lt;Good|Evil|Lawful|Chaotic|Magic|…&gt;": every blow of the creature counts as that against damage reduction (ForkReduction's
    /// OW_WEAPON_COUNTS_AS effect tag, marked as this system's by <see cref="CountsAsMark"/>). "SaveVsRace:&lt;racialtypes row&gt;": the value on
    /// every saving throw against a creature of that race (Totem's Protection: magical beasts).
    /// </summary>
    const string CountsAsPrefix = "CountsAs:", SaveVsRacePrefix = "SaveVsRace:", CountsAsMark = ";IncarnumFx";

    static bool IsOurs(Effect e) => e.Tag == EffectTag || e.Tag.StartsWith(ForkReduction.CountsAsTag, StringComparison.Ordinal) && e.Tag.EndsWith(CountsAsMark, StringComparison.Ordinal);

    static bool IsEffect(string item) =>
        item.StartsWith(CountsAsPrefix, StringComparison.OrdinalIgnoreCase) || item.StartsWith(SaveVsRacePrefix, StringComparison.OrdinalIgnoreCase) ||
        item.Equals("AC", StringComparison.OrdinalIgnoreCase) || item.Equals("SR", StringComparison.OrdinalIgnoreCase) || item.Equals("DR", StringComparison.OrdinalIgnoreCase) ||
        item.Equals("Initiative", StringComparison.OrdinalIgnoreCase) || // "Immune:Exhaustion" (request 633) is no effect of the game: it stays a bonus
        item.StartsWith("Immune:", StringComparison.OrdinalIgnoreCase) && !item.Equals("Immune:Exhaustion", StringComparison.OrdinalIgnoreCase) ||
        item.StartsWith("Feat:", StringComparison.OrdinalIgnoreCase) || item.Equals("Conceal", StringComparison.OrdinalIgnoreCase) ||
        item.Equals("SeeInvisible", StringComparison.OrdinalIgnoreCase) || item.Equals("TrueSeeing", StringComparison.OrdinalIgnoreCase) ||
        (item.StartsWith("Resist:", StringComparison.OrdinalIgnoreCase) && DamageOf(item[7..]) != 0);

    /// <summary>
    /// "Local:&lt;name&gt;": the creature integer of that name is at least the value while the soulmeld is there (OW_FLY_SPEED, OW_FLY_MAN,
    /// OW_FLYBY ...). What it had of its own is kept: the value is written only if higher, and taken away only if still the one written
    /// (the marker &lt;name&gt;_INCGIVEN, as ForkFeatGifts does for feats).
    /// </summary>
    static bool IsLocal(string item) => item.StartsWith("Local:", StringComparison.OrdinalIgnoreCase) && item.Length > 6;

    public const string LocalLocals = "OW_INC_LOCALS", GivenMark = "_INCGIVEN";

    static void ApplyLocals(World world, Creature c, List<Given> locals)
    {
        bool recheck = false;
        var want = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var g in locals)
        {
            string name = g.Item[6..];
            want[name] = Math.Max(want.GetValueOrDefault(name), g.Value);
        }
        var ints = c.Locals.Ints;
        var names = c.Locals.Strings.GetValueOrDefault(LocalLocals, "").Split(';', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        names.UnionWith(want.Keys);
        foreach (var name in names)
        {
            int w = want.GetValueOrDefault(name), marker = ints.GetValueOrDefault(name + GivenMark), now = ints.GetValueOrDefault(name);
            if (w == marker && (w == 0 || now >= w)) continue;
            if (w > now || marker > 0 && now == marker)
            {
                if (w > 0) ints[name] = w; else ints.Remove(name);
                c.Locals.Touch(name);
            }
            if (w > 0 && ints.GetValueOrDefault(name) == w) ints[name + GivenMark] = w; else ints.Remove(name + GivenMark);
            c.Locals.Touch(name + GivenMark);
            // Rageclaws (626): the death threshold rose again, a creature already below it dies now.
            if (name == HitPoints.DeathLowerLocal && ints.GetValueOrDefault(name) < now) recheck = true;
        }
        if (recheck) HitPoints.Recheck(world, c);
        string sign = string.Join(';', want.Keys.OrderBy(k => k, StringComparer.Ordinal));
        if (sign.Length == 0) c.Locals.Strings.Remove(LocalLocals); else c.Locals.Strings[LocalLocals] = sign;
    }

    /// <summary>
    /// Items that are neither a typed bonus nor an effect of their own (request 335): "Natural:&lt;fork_natural row&gt;", a natural attack
    /// with (value − 1) more damage dice, so Flat 1 and Per 1 is a die more per essentia; "Retaliate:&lt;faces&gt;:&lt;Acid, Cold, Electrical,
    /// Fire, Sonic&gt;", value dice of that damage to whoever hits in melee; "Sense:&lt;Darkvision, LowLight, Blindsense, Blindsight&gt;", the
    /// sense of value feet (LowLight: any value).
    /// </summary>
    /// <summary>
    /// "HitPoints": that many hit points more (not temporary, gone with the soulmeld); "HitPoints:Level": the value for each meldshaper
    /// level of the soulmeld's class. Counted by <see cref="CreatureRules"/> through <see cref="MeldHitPoints"/>, not given as a bonus.
    /// </summary>
    static bool IsHitPoints(string item) => item.StartsWith("HitPoints", StringComparison.OrdinalIgnoreCase);

    public static int MeldHitPoints(World w, Creature c)
    {
        if (!Enabled(w) || InDeadMagic(w, c)) return 0;
        var t = w.Resources.TwoDA(BonusTable);
        if (t.RowCount == 0) return 0;
        var shaped = ShapedMelds(c);
        if (shaped.Count == 0) return 0;
        int hp = 0;
        for (int row = 0; row < t.RowCount; row++)
        {
            string items = t.Get(row, "Items");
            if (!items.StartsWith("HitPoints", StringComparison.OrdinalIgnoreCase)) continue;
            string label = t.Get(row, "Meld");
            int at = shaped.FindIndex(x => MeldOf(w, x.Meld) is { } m && string.Equals(m.Label, label, StringComparison.OrdinalIgnoreCase));
            if (at < 0) continue;
            var s = shaped[at];
            string when = t.Get(row, "When");
            if (when.StartsWith("LINK:", StringComparison.OrdinalIgnoreCase) && (!Enum.TryParse<Chakra>(when[5..], true, out var k) || (s.Links & k) == 0)) continue;
            int value = t.GetInt(row, "Flat") + t.GetInt(row, "Per") * Counted(w, c, s);
            hp += items.EndsWith(":Level", StringComparison.OrdinalIgnoreCase) ? value * MeldshaperLevel(w, c, s.Class) : value;
        }
        return hp;
    }

    static bool IsGrant(string item) => item.StartsWith("Natural:", StringComparison.OrdinalIgnoreCase) || item.StartsWith("Spec:", StringComparison.OrdinalIgnoreCase) ||
        item.StartsWith("Retaliate:", StringComparison.OrdinalIgnoreCase) || item.StartsWith("Sense:", StringComparison.OrdinalIgnoreCase);

    public const string GrantSource = "OW_INCARNUM_CG/", LocalSenses = "OW_INC_SENSES";
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Creature, StrongBox<string>> Granted = new();

    static string? SenseName(string sense) => sense.ToLowerInvariant() switch
    {
        "darkvision" => "OW_DARKVISION", "lowlight" => ForkSenses.LowLightName, "blindsense" => ForkSenses.BlindsenseName,
        "blindsight" => ForkSenses.BlindsightName, _ => null,
    };

    // Natural attacks and retaliation are held by ForkCombatGrants (not saved: redone when the bonuses are); senses are tagged effects.
    static void ApplyGrants(World w, Creature c, List<Given> grants)
    {
        var combat = grants.Where(g => !g.Item.StartsWith("Sense:", StringComparison.OrdinalIgnoreCase)).ToList();
        string held = string.Join(';', combat.Select(g => $"{g.Source}={g.Item}={g.Value}"));
        // Not saved: after a load the grants are gone though the record is the same, so the counts are checked too.
        bool same = held == (Granted.TryGetValue(c, out var h) ? h.Value : "")
            && Combat.ForkCombatGrants.NaturalsOf(c).Count + Combat.ForkCombatGrants.RetaliationsOf(c).Count >= combat.Count;
        if (!same) { Combat.ForkCombatGrants.Revoke(c, GrantSource); Granted.AddOrUpdate(c, new StrongBox<string>(held)); }
        var senses = new List<string>();
        foreach (var g in grants)
        {
            if (same && !g.Item.StartsWith("Sense:", StringComparison.OrdinalIgnoreCase)) continue;
            var p = g.Item.Split(':');
            if (p[0].Equals("Spec", StringComparison.OrdinalIgnoreCase) && NaturalSpecOf(p, g.Value - 1) is { } spec)
                Combat.ForkCombatGrants.GrantNaturalSpec(w, c, GrantSource + g.Source, spec);
            else if (p[0].Equals("Natural", StringComparison.OrdinalIgnoreCase) && int.TryParse(p[1], out int row))
                Combat.ForkCombatGrants.GrantNatural(w, c, GrantSource + g.Source, row, Math.Max(0, g.Value - 1));
            else if (p[0].Equals("Retaliate", StringComparison.OrdinalIgnoreCase) && p.Length == 3 && int.TryParse(p[1], out int faces) && DamageOf(p[2]) is > 0 and var type)
                Combat.ForkCombatGrants.GrantRetaliation(c, GrantSource + g.Source, g.Value, faces, type);
            else if (p[0].Equals("Sense", StringComparison.OrdinalIgnoreCase) && SenseName(p[1]) is { } name)
                senses.Add(name == ForkSenses.LowLightName ? name : name + "_" + g.Value);
        }
        senses.Sort(StringComparer.Ordinal);
        string sign = string.Join(';', senses);
        var had = c.Locals.Strings.GetValueOrDefault(LocalSenses, "").Split(';', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        if (sign == c.Locals.Strings.GetValueOrDefault(LocalSenses, "") && senses.All(s => c.Effects.Any(e => e.Creator == c.Id && e.Tag == s))) return;
        var system = w.System<EffectSystem>();
        system.RemoveWhere(c, e => e.Creator == c.Id && had.Contains(e.Tag), includeHidden: true);
        var k = EffectConstants.Of(w);
        foreach (var s in senses)
        {
            // A carrier that does nothing itself: armour class +0, the tag is what the senses read.
            var e = new Effect { Type = NwRules.EffectAcIncrease, SubType = k.Extraordinary, Creator = c.Id, Tag = s };
            e.Ints[1] = NwRules.AcDodge; e.Ints[2] = NwRules.AcVsDamageTypeAll;
            system.Apply(e, k.Permanent, c, 0);
        }
        if (sign.Length == 0) c.Locals.Strings.Remove(LocalSenses); else c.Locals.Strings[LocalSenses] = sign;
    }

    /// <summary>
    /// A626 "Spec:&lt;Claw|Bite|Gore|Sting|Slam|Tentacle|Tail&gt;:&lt;count&gt;:&lt;N&gt;d&lt;D&gt;[:options joined by +]", a natural attack with no fork_natural row
    /// (ForkCombatGrants.GrantNaturalSpec). The value less 1 (Flat 1 Per 1: the essentia) is an enhancement bonus on attack and damage, or with the
    /// option Atk on attack only, Dmg on damage only, or E&lt;Acid|Cold|Electrical|Fire|Sonic&gt;&lt;faces&gt; that many dice of that energy instead;
    /// Sec makes it a secondary attack.
    /// </summary>
    static Combat.ForkCombatGrants.NaturalSpec? NaturalSpecOf(string[] p, int bonus)
    {
        if (p.Length < 4 || !int.TryParse(p[2], out int count)) return null;
        int baseItem = p[1].ToLowerInvariant() switch { "claw" => 69, "gore" or "sting" or "horn" => 70, "slam" or "tentacle" or "tail" => 71, "bite" => 72, _ => -1 };
        int d = p[3].IndexOf('d');
        if (baseItem < 0 || d <= 0 || !int.TryParse(p[3][..d], out int n) || !int.TryParse(p[3][(d + 1)..], out int die)) return null;
        bonus = Math.Max(0, bonus);
        bool sec = false, atkOnly = false, dmgOnly = false;
        int eDice = 0, eDie = 0, eType = -1;
        foreach (var o in (p.Length > 4 ? p[4] : "").Split('+', StringSplitOptions.RemoveEmptyEntries))
        {
            if (o.Equals("Sec", StringComparison.OrdinalIgnoreCase)) sec = true;
            else if (o.Equals("Atk", StringComparison.OrdinalIgnoreCase)) atkOnly = true;
            else if (o.Equals("Dmg", StringComparison.OrdinalIgnoreCase)) dmgOnly = true;
            else if (o.Length > 1 && (o[0] == 'E' || o[0] == 'e'))
            {
                string rest = o[1..], name = new(rest.TakeWhile(char.IsLetter).ToArray());
                eType = name.ToLowerInvariant() switch { "acid" => 6, "cold" => 7, "electrical" => 9, "fire" => 10, "sonic" => 13, _ => -1 };
                if (eType < 0 || !int.TryParse(rest[name.Length..], out eDie)) return null;
                eDice = bonus;
            }
        }
        if (eType >= 0) return eDice > 0 ? new(baseItem, count, n, die, sec, 0, 0, eDice, eDie, eType) : new(baseItem, count, n, die, sec);
        return new(baseItem, count, n, die, sec, dmgOnly ? 0 : Math.Min(bonus, 20), atkOnly ? 0 : Math.Min(bonus, 10));
    }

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

    // IMMUNITY_TYPE_* by name (as ForkBonuses' "Immune:" names; Death and DeathMagic are the same).
    static readonly string[] ImmunityNames =
    [
        "", "Mind", "Poison", "Disease", "Fear", "Trap", "Paralysis", "Blindness", "Deafness", "Slow", "Entangle", "Silence", "Stun", "Sleep", "Charm",
        "Dominate", "Confusion", "Cursed", "Dazed", "AbilityDecrease", "AttackDecrease", "DamageDecrease", "DamageImmunityDecrease", "AcDecrease",
        "MovementSpeedDecrease", "SavingThrowDecrease", "SpellResistanceDecrease", "SkillDecrease", "Knockdown", "NegativeLevel", "SneakAttack",
        "CriticalHit", "DeathMagic",
    ];

    static int ImmunityOf(string name) =>
        name.Equals("Death", StringComparison.OrdinalIgnoreCase) ? NwRules.ImmunityDeath
            : Math.Max(NwRules.ImmunityNone, Array.FindIndex(ImmunityNames, n => n.Length > 0 && n.Equals(name, StringComparison.OrdinalIgnoreCase)));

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
        var grants = want.Where(g => IsGrant(g.Item)).ToList();
        var locals = want.Where(g => IsLocal(g.Item)).ToList();
        var typed = want.Where(g => !IsEffect(g.Item) && !IsGrant(g.Item) && !IsHitPoints(g.Item) && !IsLocal(g.Item)).ToList();
        string sign = string.Join(';', typed.Select(g => $"{g.Source}={g.Item}={g.Type}={g.Value}={g.Cond}"));
        if (sign != c.Locals.Strings.GetValueOrDefault(LocalBonuses, ""))
        {
            ForkBonuses.Revoke(w, c, BonusSource);
            foreach (var g in typed) ForkBonuses.Grant(w, c, g.Source, g.Item, g.Type, g.Value, g.Cond.Length == 0 ? "Session" : "Session;" + g.Cond);
            if (sign.Length == 0) c.Locals.Strings.Remove(LocalBonuses); else c.Locals.Strings[LocalBonuses] = sign;
        }
        ApplyEffects(w, c, fx);
        ApplyGrants(w, c, grants);
        ApplyLocals(w, c, locals);
    }

    // The effects are real ones (the engine works out what counts); redone only if they are not as wanted.
    static void ApplyEffects(World w, Creature c, List<Given> fx)
    {
        string sign = string.Join(';', fx.Select(g => $"{g.Item}={g.Type}={g.Value}").OrderBy(s => s, StringComparer.Ordinal));
        int have = c.Effects.Count(IsOurs);
        if (sign == c.Locals.Strings.GetValueOrDefault(LocalEffects, "") && have >= fx.Count(g => Make(w, c, g) != null)) return;
        var system = w.System<EffectSystem>();
        system.RemoveWhere(c, IsOurs, includeHidden: true);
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
        if (item.StartsWith(CountsAsPrefix, StringComparison.OrdinalIgnoreCase))
        {
            // A carrier that does nothing itself (armour class +0): the tag is what damage reduction reads.
            string what = item[CountsAsPrefix.Length..];
            if (what.Length == 0 || !what.All(char.IsAsciiLetter)) return null;
            e = new Effect { Type = NwRules.EffectAcIncrease, SubType = k.Supernatural, Creator = c.Id, Tag = ForkReduction.CountsAsTag + what + CountsAsMark };
            e.Ints[1] = NwRules.AcDodge; e.Ints[2] = NwRules.AcVsDamageTypeAll;
            return e;
        }
        if (item.StartsWith(SaveVsRacePrefix, StringComparison.OrdinalIgnoreCase))
        {
            if (!int.TryParse(item[SaveVsRacePrefix.Length..], out int race) || race < 0) return null;
            e = new Effect { Type = NwRules.EffectSavingThrowIncrease, SubType = k.Extraordinary, VersusRace = race };
            e.Ints[0] = NwRules.SaveAll; e.Ints[1] = g.Value; e.Ints[2] = NwRules.SaveTypeAll;
        }
        else if (item.Equals("AC", StringComparison.OrdinalIgnoreCase))
        {
            e = new Effect { Type = NwRules.EffectAcIncrease, SubType = k.Extraordinary };
            e.Ints[0] = g.Value; e.Ints[1] = AcKind(g.Type); e.Ints[2] = NwRules.AcVsDamageTypeAll;
        }
        else if (item.Equals("DR", StringComparison.OrdinalIgnoreCase))
        {
            // Damage reduction value/— (616: the dusklord barbarian's incarnum defense).
            e = new Effect { Type = k.DamageReduction, SubType = k.Extraordinary };
            e.Ints[0] = g.Value;
            e.Strings[ForkReduction.BypassString] = "-";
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
        else if (item.StartsWith("Feat:", StringComparison.OrdinalIgnoreCase))
        {
            // by the LABEL of feat.2da (a feat the module does not have is passed over)
            if (w.Resources.TwoDA("feat").Find("LABEL", item[5..]) is not (>= 0 and var feat)) return null;
            e = new Effect { Type = NwRules.EffectBonusFeat, SubType = k.Extraordinary };
            e.Ints[0] = feat;
        }
        else if (item.Equals("SeeInvisible", StringComparison.OrdinalIgnoreCase) || item.Equals("TrueSeeing", StringComparison.OrdinalIgnoreCase))
        {
            e = new Effect { Type = k[item.Equals("TrueSeeing", StringComparison.OrdinalIgnoreCase) ? "EFFECT_TYPE_TRUESEEING" : "EFFECT_TYPE_SEEINVISIBLE"], SubType = k.Extraordinary };
        }
        else if (item.Equals("Conceal", StringComparison.OrdinalIgnoreCase))
        {
            // the value is the miss chance in percent (the book's top is 50)
            e = new Effect { Type = Combat.CombatK.EffectConcealment, SubType = k.Extraordinary };
            e.Ints[0] = Math.Clamp(g.Value, 1, 100); e.Ints[1] = Combat.CombatK.MissNormal;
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
