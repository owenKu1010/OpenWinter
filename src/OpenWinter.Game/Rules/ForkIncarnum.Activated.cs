using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The class abilities a meldshaper turns on for a few rounds (Magic of Incarnum, chapter 2). fork_inc_ability.2da rows of these
/// kinds give the uses a day (Value) from a class level on, as the other kinds do:
/// RADIANCE (an incarnate's Incarnum Radiance, a free action, 3 + Con modifier rounds: by the one non-neutral part of the
/// alignment, good +1 to armour class, evil +2 melee damage, lawful +1 melee attack, chaotic +10 feet of speed, each again as much
/// for every five incarnate levels); SHARE_RADIANCE (Value 1: the radiance may be shared with the allies within 30 feet whose
/// alignment has that part; 2: sharing doesn't tire; at 1 the incarnate is fatigued for 10 minutes once the radiance ends, ForkFatigue.TireFor); PERFECT (Perfect Meldshaper: for 3 + Wis
/// modifier rounds every soulmeld of that class counts its full capacity of essentia); EMBODIMENT (Totem Embodiment: for 3 + Con
/// modifier rounds the essentia of the soulmeld linked to the totem chakra counts twice); SHARE_DEFENSE (Share Incarnum Defense:
/// an ally touched, a standard action, has the soulborn's immunities for 3 + Cha modifier rounds, if no part of its alignment is
/// opposed to the soulborn's); SMITE (a soulborn's Smite Opposition: the next attack on the creature aimed at within two rounds
/// adds the Charisma bonus to the attack roll and the soulborn level to the damage, if a part of its alignment is opposed to the
/// soulborn's; aimed at one that isn't, the use is spent for nothing, as the book has it).
/// </summary>
public static partial class ForkIncarnum
{
    public enum Activated { Radiance, Perfect, Embodiment, ShareDefense, Smite }

    static readonly string[] ActivatedKinds = ["RADIANCE", "PERFECT", "EMBODIMENT", "SHARE_DEFENSE", "SMITE"];
    /// <summary>How long a declared Smite Opposition waits for its attack (the book: made with the attack; here two rounds to land it).</summary>
    public const double SmiteSeconds = 12.0;
    /// <summary>Creature locals: uses spent today (int, by kind) and until when it lasts (string, game time in seconds).</summary>
    /// <summary>How long sharing the radiance tires the incarnate, once it ends: 10 minutes (Magic of Incarnum, the incarnate: the fatigue goes away in 10 minutes).</summary>
    public const double ShareRadianceFatigue = 600;
    const string LocalUsed = "OW_INC_USED_", LocalUntil = "OW_INC_UNTIL_", LocalRadiance = "OW_INC_RADIANCE";
    /// <summary>Source of what the radiance or the defense gives an ally (ForkBonuses, taken back when it ends).</summary>
    public const string ShareSource = "OW_INCARNUM_SHARE/";

    public static int Uses(World w, Creature c, Activated a) => Total(w, c, ActivatedKinds[(int)a]);
    public static int Left(World w, Creature c, Activated a) => Math.Max(0, Uses(w, c, a) - c.Locals.Ints.GetValueOrDefault(LocalUsed + ActivatedKinds[(int)a]));

    public static bool Active(World w, Creature c, Activated a) =>
        double.TryParse(c.Locals.Strings.GetValueOrDefault(LocalUntil + ActivatedKinds[(int)a]), System.Globalization.CultureInfo.InvariantCulture, out double until) && w.GameTime < until;

    

    static void ActivatedRested(Creature c)
    {
        foreach (var k in ActivatedKinds) c.Locals.Ints.Remove(LocalUsed + k);
    }

    /// <summary>Of the incarnate's alignment, the part the radiance shows: "G", "E", "L", "C", or "" (true neutral has none).</summary>
    static string RadiancePart(Creature c)
    {
        var d = AlignmentOf(c);
        return d.HasFlag(Descriptor.Good) ? "G" : d.HasFlag(Descriptor.Evil) ? "E" : d.HasFlag(Descriptor.Lawful) ? "L" : d.HasFlag(Descriptor.Chaotic) ? "C" : "";
    }

    static int LevelOfKind(World w, Creature c, string kind) =>
        ClassesOf(w, c).Where(k => Ability(w, c, k, kind) > 0).Select(k => Level(w, c, k)).DefaultIfEmpty(0).Max();

    /// <summary>What the radiance of this part gives at this class level: the item, its type and its value.</summary>
    static (string Item, string Type, int Value) RadianceOf(string part, int level)
    {
        int step = 1 + level / 5;
        return part switch
        {
            "G" => ("AC", "dodge", step),
            "E" => ("Damage|Melee", "untyped", 2 * step),
            "L" => ("Attack|Melee", "untyped", step),
            _ => ("Speed", "untyped", 10 * step),
        };
    }

    /// <summary>Turns an ability on. <paramref name="share"/>: share the radiance with the allies near; <paramref name="target"/>: whom Share Incarnum Defense touches, or whom Smite Opposition is for.</summary>
    public static AbilityError Activate(World w, Creature c, Activated a, bool share = false, Creature? target = null)
    {
        if (!Enabled(w)) return AbilityError.Off;
        if (Left(w, c, a) <= 0) return AbilityError.NoUses;
        if (InDeadMagic(w, c)) return AbilityError.DeadMagic;
        string kind = ActivatedKinds[(int)a];
        if (a == Activated.Smite) return Smite(w, c, target);
        int rounds = 3 + Math.Max(0, a switch
        {
            Activated.Perfect => CreatureRules.AbilityModifier(w, c, NwRules.AbilityWis),
            Activated.ShareDefense => CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha),
            _ => CreatureRules.AbilityModifier(w, c, NwRules.AbilityCon),
        });
        if (a == Activated.Radiance && RadiancePart(c) == "") return AbilityError.Alignment;
        if (a == Activated.ShareDefense)
        {
            if (target == null || target == c || target.IsDestroyed) return AbilityError.NoSoulmeld;
            if (Opposed(c, target)) return AbilityError.Alignment;
            if (!Combat.TurnEconomy.Spend(w, c, Combat.TurnEconomy.Standard)) return AbilityError.NoAction;
        }
        // Totem Embodiment lasts minutes, as many as the Constitution bonus (at least one).
        double seconds = a == Activated.Embodiment ? 60.0 * Math.Max(1, CreatureRules.AbilityModifier(w, c, NwRules.AbilityCon)) : rounds * 6.0;
        c.Locals.Ints[LocalUsed + kind] = c.Locals.Ints.GetValueOrDefault(LocalUsed + kind) + 1;
        c.Locals.Strings[LocalUntil + kind] = (w.GameTime + seconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (a == Activated.Radiance)
        {
            string part = RadiancePart(c);
            var (item, type, value) = RadianceOf(part, LevelOfKind(w, c, kind));
            c.Locals.Strings[LocalRadiance] = $"{part}:{value}";
            if (share && Total(w, c, "SHARE_RADIANCE") > 0)
            {
                foreach (var ally in Allies(w, c, 30))
                    if (AlignmentOf(ally).HasFlag(PartDescriptor(part))) GiveFor(w, ally, $"{ShareSource}{c.Id:x}/R", [(item, type, value)], seconds);
                // Shared, it tires the incarnate when it ends, for 10 minutes (request 633); from the 17th level (Value 2) it doesn't.
                if (Total(w, c, "SHARE_RADIANCE") < 2)
                    w.After(seconds + 0.1, () => { if (!c.IsDestroyed) ForkFatigue.TireFor(w, c, ShareRadianceFatigue); }, persist: false);
            }
        }
        else if (a == Activated.ShareDefense)
        {
            var given = AbilityBonuses(w, c).Where(g => g.Item.StartsWith("Immune:", StringComparison.OrdinalIgnoreCase)).Select(g => (g.Item, g.Type, g.Value)).ToList();
            GiveFor(w, target!, $"{ShareSource}{c.Id:x}/D", given, seconds);
        }
        ApplyBonuses(w, c);
        w.After(seconds + 0.1, () => { if (!c.IsDestroyed) ApplyBonuses(w, c); }, persist: false);
        w.MarkChanged(c);
        return AbilityError.None;
    }

    /// <summary>Tag of Smite Opposition's bonuses: for the next attack on that creature (<see cref="Combat.ForkNextAttack"/>).</summary>
    static string SmiteTag(Creature target) => $"{Combat.ForkNextAttack.Tag}:{target.Id:x}";

    /// <summary>
    /// Smite Opposition (a free action here): the use is spent; against a target with a part of its alignment opposed to the soulborn's,
    /// its next attack on that target (hit or miss) gets the Charisma bonus on the roll and a point of damage for each soulborn level.
    /// </summary>
    static AbilityError Smite(World w, Creature c, Creature? target)
    {
        if (target == null || target == c || target.IsDestroyed || HitPoints.IsDead(target)) return AbilityError.NoSoulmeld;
        c.Locals.Ints[LocalUsed + "SMITE"] = c.Locals.Ints.GetValueOrDefault(LocalUsed + "SMITE") + 1;
        if (!Opposed(c, target))
        {
            w.Output?.SendMessage(c, "破对斩：目标的阵营没有与你对立的成分，这次斩击无效（次数照扣）。");
            w.MarkChanged(c);
            return AbilityError.Alignment;
        }
        var k = Scripting.EffectConstants.Of(w);
        var system = w.System<EffectSystem>();
        string tag = SmiteTag(target);
        system.RemoveWhere(c, e => e.Tag == tag);
        int cha = CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha), level = LevelOfKind(w, c, "SMITE");
        if (cha > 0)
        {
            var hit = new Scripting.Effect { Type = Combat.CombatK.EffectAttackIncrease, SubType = k.Supernatural, Creator = c.Id, Tag = tag };
            hit.Ints[0] = cha; hit.Ints[1] = Combat.CombatK.AttackBonusMisc;
            system.Apply(hit, k.Temporary, c, (float)SmiteSeconds);
        }
        if (level > 0 && DamageCostRow(w, level) is > 0 and var row)
        {
            var dmg = new Scripting.Effect { Type = Combat.CombatK.EffectDamageIncrease, SubType = k.Supernatural, Creator = c.Id, Tag = tag };
            dmg.Ints[0] = row; dmg.Ints[1] = Combat.CombatK.DamageBaseWeapon;
            system.Apply(dmg, k.Temporary, c, (float)SmiteSeconds);
        }
        w.Output?.SendMessage(c, $"破对斩：下一次攻击 {target.DisplayName(w.Resources.Talk)} 时攻击 +{Math.Max(0, cha)}、伤害 +{level}。");
        w.MarkChanged(c);
        return AbilityError.None;
    }

    /// <summary>The iprp_damagecost row of a flat amount of damage (NumDice 0, Die the amount), or of the largest flat amount under it; 0 for none.</summary>
    static int DamageCostRow(World w, int amount)
    {
        var t = w.Resources.TwoDA("iprp_damagecost");
        int best = 0, bestDie = 0;
        for (int r = 1; r < t.RowCount; r++)
            if (t.GetInt(r, "NumDice", -1) == 0 && t.GetInt(r, "Die", 0) is var die && die <= amount && die > bestDie) (best, bestDie) = (r, die);
        return best;
    }

    static Descriptor PartDescriptor(string part) => part switch
    {
        "G" => Descriptor.Good, "E" => Descriptor.Evil, "L" => Descriptor.Lawful, _ => Descriptor.Chaotic,
    };

    /// <summary>Whether a part of one's alignment is opposed to a part of the other's (lawful and chaotic, good and evil).</summary>
    static bool Opposed(Creature a, Creature b)
    {
        Descriptor x = AlignmentOf(a), y = AlignmentOf(b);
        return (x.HasFlag(Descriptor.Good) && y.HasFlag(Descriptor.Evil)) || (x.HasFlag(Descriptor.Evil) && y.HasFlag(Descriptor.Good))
            || (x.HasFlag(Descriptor.Lawful) && y.HasFlag(Descriptor.Chaotic)) || (x.HasFlag(Descriptor.Chaotic) && y.HasFlag(Descriptor.Lawful));
    }

    /// <summary>The ally nearest the creature within so many feet, or null.</summary>
    public static Creature? NearestAlly(World w, Creature c, float feet) =>
        Allies(w, c, feet).MinBy(a => System.Numerics.Vector3.Distance(a.Position, c.Position));

    static IEnumerable<Creature> Allies(World w, Creature c, float feet)
    {
        float metres = feet * 0.3048f;
        foreach (var o in w.AllObjects)
            if (o is Creature a && a != c && !a.IsDestroyed && a.Area == c.Area && !HitPoints.IsDead(a)
                && System.Numerics.Vector3.Distance(a.Position, c.Position) <= metres && w.Factions.IsFriendOf(c, a))
                yield return a;
    }

    // Bonuses on another creature for a while: an effect (armour class, immunity) or a typed bonus, all taken back when it ends.
    static void GiveFor(World w, Creature on, string source, List<(string Item, string Type, int Value)> what, double seconds)
    {
        var k = Scripting.EffectConstants.Of(w);
        var system = w.System<EffectSystem>();
        int n = 0;
        foreach (var (item, type, value) in what)
        {
            var g = new Given($"{source}/{n++}", item, type, value);
            if (IsEffect(item))
            {
                if (Make(w, on, g) is { } e) { e.Tag = source; system.Apply(e, k.Temporary, on, (float)seconds); }
            }
            else ForkBonuses.Grant(w, on, g.Source, item, type, value, "Session");
        }
        w.After(seconds, () => { if (!on.IsDestroyed) ForkBonuses.Revoke(w, on, source + "/"); }, persist: false);
    }

    /// <summary>The bonuses of an incarnate's own radiance while it lasts.</summary>
    static IEnumerable<Given> ActivatedBonuses(World w, Creature c)
    {
        if (!Active(w, c, Activated.Radiance)) yield break;
        var p = c.Locals.Strings.GetValueOrDefault(LocalRadiance, "").Split(':');
        if (p.Length != 2 || !int.TryParse(p[1], out int value)) yield break;
        var (item, type, _) = RadianceOf(p[0], 0);
        yield return new Given(BonusSource + "RAD", item, type, value);
        // RADIANCE_ITEM rows of fork_inc_ability: more the radiance gives (a substitution level's, with its Feat), while it lasts.
        var t = w.Resources.TwoDA(AbilityTable);
        for (int row = 0; row < t.RowCount; row++)
        {
            if (!string.Equals(t.Get(row, "Kind"), "RADIANCE_ITEM", StringComparison.OrdinalIgnoreCase)) continue;
            int cls = t.GetInt(row, "Class", -1);
            if (CreatureRules.ClassLevel(c, cls) < t.GetInt(row, "Level", 0) || !FeatFits(w, c, t, row)) continue;
            int n = 0;
            foreach (var name in Items(t.Get(row, "Items")))
                if (SkillItem(w, name) is { } it) yield return new Given($"{BonusSource}RADI{row}/{n++}", it, t.Get(row, "Type"), t.GetInt(row, "Flat", 1));
        }
    }

    /// <summary>The essentia a shaped soulmeld counts now: its own, or its capacity under Perfect Meldshaper, or twice on the totem chakra under Totem Embodiment.</summary>
    static int Counted(World w, Creature c, Shaped s)
    {
        if (Active(w, c, Activated.Perfect) && Ability(w, c, s.Class, "PERFECT") > 0) return CapacityOf(w, c, s);
        if (Active(w, c, Activated.Embodiment) && (s.Links & Chakra.Totem) != 0) return 2 * s.Essentia;
        if (MeldOf(w, s.Meld) is { } m && Infused(w, c).Equals(m.Label, StringComparison.OrdinalIgnoreCase)) return Math.Max(s.Essentia, CapacityOf(w, c, s));
        return s.Essentia;
    }
}
