using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Tabletop abilities a module's scripts switch on with creature locals (a fork addition); each does nothing without
/// its local, and the module local <c>OW_RULES_CLASSIC</c> turns them all off.
///
/// OW_REROLL: 1, the next failed saving throw or skill check is rolled again; 2, the next attack roll that misses is.
/// OW_SMITE (count) with OW_SMITE_EVIL (1 against evil, -1 against good): that many spells also deal 2d6 damage to a
/// creature of that alignment they target.
/// OW_ITEM_SPELLS (string): spell items whose spell label starts with it ignore their class limitation.
/// OW_EVIL_ITEMS: items limited to evil characters can be used.
/// OW_HELLBOUND: Raise Dead does not bring the creature back.
/// OW_FEARPROOF_DRAGON: immune to the fear auras of dragons.
/// </summary>
public static partial class CreatureRules
{
    public const string LocalReroll = "OW_REROLL", LocalSmite = "OW_SMITE", LocalSmiteEvil = "OW_SMITE_EVIL",
        LocalItemSpells = "OW_ITEM_SPELLS", LocalEvilItems = "OW_EVIL_ITEMS", LocalHellbound = "OW_HELLBOUND",
        LocalDragonFearProof = "OW_FEARPROOF_DRAGON";

    static bool Tabletop(World w) => w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) == 0;

    public static bool HasForkAbility(World w, GameObject? o, string local) =>
        o is Creature c && c.Locals.Ints.GetValueOrDefault(local) != 0 && Tabletop(w);

    public const int RerollChecks = 1, RerollAttack = 2;

    /// <summary>Spends a reroll armed for this kind of roll, if there is one.</summary>
    public static bool TakeReroll(World w, Creature c, int kind = RerollChecks)
    {
        if (!HasForkAbility(w, c, LocalReroll) || (c.Locals.Ints[LocalReroll] == RerollAttack) != (kind == RerollAttack)) return false;
        c.Locals.Ints.Remove(LocalReroll);
        c.Locals.Touch(LocalReroll);
        if (c.HasPlayer) w.Output?.SendMessage(c, "The power of chaos rewrites the result; roll again.");
        return true;
    }

    const int RaceDragonKind = 11;

    /// <summary>A dragon's fear aura against a creature that is as unafraid of it as a dragon.</summary>
    static bool IgnoresDragonFear(World w, Creature c, int saveType, GameObject? versus) =>
        saveType == NwRules.SaveTypeFear && versus is AreaOfEffect && CasterOf(w, versus) is { Race: RaceDragonKind }
        && HasForkAbility(w, c, LocalDragonFearProof);

    /// <summary>Whether an item that casts spells lets this creature past its class limitation.</summary>
    public static bool ItemSpellIsListed(World w, Creature c, Item item)
    {
        if (!c.Locals.Strings.TryGetValue(LocalItemSpells, out var prefix) || prefix.Length == 0 || !Tabletop(w)) return false;
        var iprp = w.Resources.TwoDA("iprp_spells");
        var spells = w.Resources.TwoDA("spells");
        var cast = item.Properties.Where(p => p.Valid && p.Type == Inventory.ItemRules.PropCastSpell).ToList();
        return cast.Count > 0 && cast.All(p => iprp.GetInt(p.SubType, "SpellIndex", -1) is int s and >= 0
            && spells.Get(s, "Label").StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether a resurrection effect from this spell fails on the creature.</summary>
    public static bool ResurrectionRefused(World w, GameObject target, int spell) =>
        Combat.HunterOfTheDeadRules.Destroyed(target, spell) || ForkDeathSource.Refuses(w, target, spell) || spell >= 0 && HasForkAbility(w, target, LocalHellbound)
        && w.Resources.TwoDA("spells").Get(spell, "Label").Replace("_", "").Equals("RaiseDead", StringComparison.OrdinalIgnoreCase);

    const float SmiteReach = 5f;

    /// <summary>The creature an armed smite falls on when a spell goes off, or null.</summary>
    public static Creature? SmiteVictim(World w, Creature caster, uint target, Location where)
    {
        if (caster.Locals.Ints.GetValueOrDefault(LocalSmite) <= 0 || !Tabletop(w)) return null;
        int side = caster.Locals.Ints.GetValueOrDefault(LocalSmiteEvil);
        if (side == 0) return null;
        bool Fits(Creature c) => c != caster && !c.IsDead && !c.IsDestroyed && (side > 0 ? c.GoodEvil <= 30 : c.GoodEvil >= 70);
        if (w.Get(target) is Creature aimed) return Fits(aimed) ? aimed : null;
        if (target != GameObject.InvalidId || caster.Area is not { } area || where.Area != area.Id) return null;
        return area.Objects.OfType<Creature>()
            .Where(c => Fits(c) && System.Numerics.Vector3.Distance(c.Position, where.Position) <= SmiteReach)
            .MinBy(c => System.Numerics.Vector3.Distance(c.Position, where.Position));
    }
}
