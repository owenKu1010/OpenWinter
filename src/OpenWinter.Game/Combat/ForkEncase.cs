using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// A creature wrapped in a breakable shell (request 118: Ectoplasmic Cocoon, XPH p.94). While the shell holds, damage
/// meant for the creature hits the shell instead: its hardness comes off each blow and the rest off the shell's hit
/// points; when they reach 0 the shell breaks and the creature is free (what was left of that blow is lost). Inside it
/// can't move and can only take mental actions: psionic powers and spell-like abilities, and spells cast without verbal
/// and somatic components (Silent and Still Spell); no items. It ends when the time runs out or <see cref="Free"/> is called.
/// Both rule sets alike.
/// <para>
/// 接口 307: a shell may reach into the Ethereal Plane (<see cref="Ethereal"/>: the creature inside can't turn
/// ethereal) and may be opaque (<see cref="Opaque"/>: the creature inside sees nothing outside).
/// </para>
/// </summary>
public static class ForkEncase
{
    /// <summary>The tag of the effect that holds the creature inside.</summary>
    public const string Tag = "OW_ENCASED";
    /// <summary>Creature int: the shell's hit points left.</summary>
    public const string HpLocal = "OW_ENCASE_HP";
    /// <summary>Creature int: the shell's hardness.</summary>
    public const string HardnessLocal = "OW_ENCASE_HARDNESS";
    /// <summary>Creature int: what else the shell does (<see cref="Ethereal"/>, <see cref="Opaque"/>).</summary>
    public const string FlagsLocal = "OW_ENCASE_FLAGS";
    public const int Ethereal = 1, Opaque = 2;

    public static bool Encased(Creature c) => c.Locals.Ints.GetValueOrDefault(HpLocal) > 0 && c.Effects.Any(e => e.Tag == Tag);

    /// <summary>Whether the creature is inside a shell with the flag.</summary>
    public static bool Has(Creature c, int flag) => (c.Locals.Ints.GetValueOrDefault(FlagsLocal) & flag) != 0 && Encased(c);

    /// <summary>Sets what else the creature's shell does. False when it has none.</summary>
    public static bool SetFlags(Creature c, int flags)
    {
        if (!Encased(c)) return false;
        c.Locals.Ints[FlagsLocal] = flags & (Ethereal | Opaque);
        return true;
    }

    /// <summary>
    /// Wraps <paramref name="c"/> in a shell for <paramref name="seconds"/> (0 or less: until broken). A new shell replaces an
    /// old one. False when it can't be (dead, no hit points for the shell).
    /// </summary>
    public static bool Encase(World w, Creature c, int hardness, int hitPoints, float seconds)
    {
        if (c.IsDead || c.IsDestroyed || hitPoints <= 0) return false;
        var fx = w.System<EffectSystem>();
        var k = EffectConstants.Of(w);
        fx.RemoveWhere(c, e => e.Tag == Tag);
        c.Locals.Ints.Remove(FlagsLocal);
        c.Locals.Ints[HpLocal] = hitPoints;
        c.Locals.Ints[HardnessLocal] = Math.Max(0, hardness);
        var e = new Effect { Type = k["EFFECT_TYPE_CUTSCENEIMMOBILIZE"], SubType = k.Extraordinary, Creator = c.Id, Tag = Tag };
        if (seconds > 0) fx.Apply(e, k.Temporary, c, seconds);
        else fx.Apply(e, k.Permanent, c, 0);
        ActionQueues.Clear(w, c);
        return true;
    }

    /// <summary>
    /// Damage meant for <paramref name="c"/>: when it is encased the shell takes it (less its hardness) and true comes
    /// back, meaning the creature takes none of it.
    /// </summary>
    public static bool Absorb(World w, Creature c, int total)
    {
        if (!Encased(c)) return false;
        int through = Math.Max(0, total - c.Locals.Ints.GetValueOrDefault(HardnessLocal));
        int left = c.Locals.Ints[HpLocal] - through;
        if (left <= 0) Free(w, c);
        else c.Locals.Ints[HpLocal] = left;
        return true;
    }

    /// <summary>Whether an effect meant for the shell's prisoner is hostile: from a hostile spell, or from a creature that is its enemy.</summary>
    public static bool Hostile(World w, Effect e, Creature c) =>
        e.SpellId >= 0 && Spells.SpellTable.Hostile(w, e.SpellId) || w.Get(e.Creator) is Creature from && from != c && w.Factions.IsEnemy(from, c);

    /// <summary>Whether an encased creature may cast this: powers and spell-like abilities, or a spell without verbal and somatic parts.</summary>
    public static bool MayCast(bool power, bool item, bool feat, bool verbal, bool somatic) =>
        !item && (power || feat || (!verbal && !somatic));

    /// <summary>Breaks the shell open.</summary>
    public static void Free(World w, Creature c)
    {
        c.Locals.Ints.Remove(HpLocal);
        c.Locals.Ints.Remove(HardnessLocal);
        c.Locals.Ints.Remove(FlagsLocal);
        w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == Tag);
    }
}
