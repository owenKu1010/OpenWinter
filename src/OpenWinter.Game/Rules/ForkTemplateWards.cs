using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 719: what some templates do to those who reach for their bearer, and to its own numbers. Each is a creature integer a template's
/// Locals column (or a script) gives; tabletop rules only.
/// <list type="bullet">
/// <item><see cref="MindWisLocal"/> N, <see cref="MindTaintLocal"/> N (FoW mist template, HoH tainted raver): whoever aims detect thoughts,
/// mind control or telepathy at it takes 1dN Wisdom damage, or 1dN taint (<see cref="TaintLocal"/>, event <see cref="TaintEvent"/>).</item>
/// <item><see cref="MindLockLocal"/> 1 (SoS dream-born): a divination aimed at it needs a caster level check against 20 + its Hit Dice.</item>
/// <item><see cref="DcIntLocal"/> 1 (the same): an ability's save DC that would go by Wisdom or Charisma may go by Intelligence.</item>
/// <item><see cref="NecromancyDcLocal"/> N, <see cref="SlaDcLocal"/> N (MM5 blood of Orcus): on its necromancy spells' DCs, and its spell-like and supernatural abilities' (those cast as abilities).</item>
/// <item><see cref="SecretLocal"/> 1 (blood of Vecna): a divination that seeks it fails, and it learns who tried and where.</item>
/// <item><see cref="ConHalfLocal"/> 1 (blood of Kord): Constitution damage it takes is halved.</item>
/// </list>
/// </summary>
public static class ForkTemplateWards
{
    public const string MindWisLocal = "OW_MINDREAD_WIS", MindTaintLocal = "OW_MINDREAD_TAINT", TaintLocal = "OW_TAINT", TaintEvent = "OW_ON_TAINT",
        MindLockLocal = "OW_MIND_LOCKED", DcIntLocal = "OW_DC_INT", NecromancyDcLocal = "OW_DC_NECROMANCY", SlaDcLocal = "OW_DC_SLA",
        SecretLocal = "OW_SECRET_CLOAK", ConHalfLocal = "OW_CON_DAMAGE_HALF";
    /// <summary>An optional table of more spells that count as reading or taking a mind (column Spell).</summary>
    public const string MindTable = "fork_mindread";
    const int MindLockBase = 20;

    static readonly string[] MindWords = ["detectthought", "readthought", "probethought", "mindprobe", "dominat", "mindcontrol", "telepath", "mindlink"];

    static int Flag(Creature c, string local) => c.Locals.Ints.Count == 0 ? 0 : c.Locals.Ints.GetValueOrDefault(local);

    static int Value(World w, Creature c, string local) => Flag(c, local) is var n and > 0 && !ForkMetaMagic.Classic(w) ? n : 0;

    // ------------------------------------------------------------------ reading its mind

    public static bool ReadsMinds(World w, int spell)
    {
        var spells = w.Resources.TwoDA("spells");
        string label = new((spells.Get(spell, "Label") ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        if (MindWords.Any(label.Contains)) return true;
        var more = w.Resources.TwoDA(MindTable);
        for (int r = 0; r < more.RowCount; r++)
            if (more.GetInt(r, "Spell", -1) == spell) return true;
        return false;
    }

    /// <summary>A spell or power aimed at a creature: its guarded mind strikes back.</summary>
    public static void Targeted(World w, GameObject caster, SpellCastInfo info)
    {
        if (caster is not Creature by || w.Get(info.Target) is not Creature t || t == by) return;
        int wis = Value(w, t, MindWisLocal), taint = Value(w, t, MindTaintLocal);
        if (wis == 0 && taint == 0 || !ReadsMinds(w, info.SpellId)) return;
        var dice = w.System<CombatSystem>().Dice;
        if (wis > 0)
        {
            var k = EffectConstants.Of(w);
            var hurt = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = t.Id, SpellId = -1 };
            hurt.Ints[0] = NwRules.AbilityWis;
            hurt.Ints[1] = dice.Roll(wis);
            hurt.Ints[2] = 1;
            w.System<EffectSystem>().Apply(hurt, k.Permanent, by, 0);
            if (by.IsPC) w.Output?.SendMessage(by, "The mind you touched wounds your own.");
        }
        if (taint > 0)
        {
            int amount = dice.Roll(taint);
            by.Locals.Ints[TaintLocal] = by.Locals.Ints.GetValueOrDefault(TaintLocal) + amount;
            by.Locals.Touch(TaintLocal);
            w.MarkChanged(by);
            if (by.IsPC) w.Output?.SendMessage(by, $"The mind you touched taints you: {amount}.");
            Nwnx.NwnxEvent.Begin(w, TaintEvent, by)?.Add("AMOUNT", amount).AddObject("SOURCE", t.Id).Fire();
            w.System<ForkTaint>().Gain(by, ForkTaint.Depravity, amount, from: t);   // request 731: it is depravity (HoH tainted raver)
        }
    }

    // ------------------------------------------------------------------ divinations

    /// <summary>The difficulty a dream-born mind puts before a divination aimed at it; 0 without.</summary>
    public static int MindLock(World w, Creature c) => Value(w, c, MindLockLocal) > 0 ? MindLockBase + c.TotalLevel : 0;

    /// <summary>A divination seeking a creature under Vecna's secrecy: it fails, and the creature is told. True when so.</summary>
    public static bool Hidden(World w, GameObject target, GameObject? diviner)
    {
        if (target is not Creature c || Value(w, c, SecretLocal) == 0 || diviner == c) return false;
        if (c.IsPC && diviner != null)
        {
            string name = diviner.DisplayName(w.Resources.Talk);
            string where = diviner.Area?.DisplayName(w.Resources.Talk) ?? "?";
            w.Output?.SendMessage(c, $"Someone sought you with a divination: {name}, in {where}.");
        }
        return true;
    }

    // ------------------------------------------------------------------ its own numbers

    /// <summary>The ability modifier an ability's DC uses: Intelligence's instead of Wisdom's or Charisma's when that is better and allowed.</summary>
    public static int DcModifier(World w, Creature c, int ability)
    {
        int own = CreatureRules.AbilityModifier(w, c, ability);
        return ability is NwRules.AbilityWis or NwRules.AbilityCha && Value(w, c, DcIntLocal) > 0
            ? Math.Max(own, CreatureRules.AbilityModifier(w, c, NwRules.AbilityInt)) : own;
    }

    /// <summary>AbilityDcModifier (push the creature, the ability; pops the modifier its ability DCs use).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "AbilityDcModifier")]
    static void ModifierCall(Nwnx.NwnxCall n)
    {
        int ability = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ability is >= 0 and < 6 ? DcModifier(n.World, c, ability) : 0);
    }

    public static int DcBonus(World w, Creature c, SpellCastInfo info)
    {
        int bonus = info.SpellLike ? Value(w, c, SlaDcLocal) : 0;
        if (Value(w, c, NecromancyDcLocal) is > 0 and var necro && w.Resources.TwoDA("spells").Get(info.SpellId, "School") is { } school
            && school.Equals("N", StringComparison.OrdinalIgnoreCase)) bonus += necro;
        return bonus;
    }

    /// <summary>Constitution damage (a lasting decrease that isn't drain) after the halving: at least 1 point.</summary>
    public static int ConDamage(World w, Creature c, Effect e) =>
        e.Ints[0] == NwRules.AbilityCon && e.Ints[1] > 1 && e.DurationType == Inventory.ItemRules.DurationPermanent
        && e.Tag != ForkAbilityRecovery.DrainTag && Value(w, c, ConHalfLocal) > 0 ? e.Ints[1] / 2 : e.Ints[1];
}
