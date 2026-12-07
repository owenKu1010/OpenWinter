using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The new invocations the book has and PRC8 doesn't (法術 21250–21271, A13 new_invocations-原文.tsv, 3R checked), thrown by the
/// engine while INVOCATIONS plays the new version under the PnP rules. With the system off or under the classic rules the
/// handler leaves the spell alone (it has no script: nothing happens, as the row is not on PRC8's lists either).
/// <list type="bullet">
/// <item>Drain Incarnum (MoI, least, 2nd): a creature within 30 ft. makes a Fortitude save or loses 1 essentia point
/// (essentia damage, <see cref="ForkIncarnum.Hurt"/>); a creature with no essentia pool takes 1 point of Wisdom damage instead.
/// Spell resistance applies.</item>
/// <item>Enthralling Voice (DrM, lesser, 6th; Dragonfire Adept): every creature within 40 ft. of the invoker whose HD are no
/// more than the invoker level and who can hear makes a Will save or is fascinated. The invoker keeps it up by concentration
/// (at most 1 round a level) and it lasts 5 rounds after the concentration ends. For 24 hours afterwards each one that was
/// fascinated feels one step friendlier towards the invoker (hostile to neutral, neutral to friendly; NWN's reputation stands in
/// for the NPC attitude), and more uses change it no further. Mind-affecting; spell resistance applies.</item>
/// </list>
/// The save DC is 10 + the invocation's level + Charisma modifier (+2 Ability Focus), +1 with Fey or Fiendish Power, as the blast's.
/// </summary>
public static class ForkInvocationsSpells
{
    public const int DrainIncarnum = 21258, EnthrallingVoice = 21267;
    public const int DrainLevel = 2, VoiceLevel = 6;
    /// <summary>The tag of Enthralling Voice's effects (concentration takes them away with it).</summary>
    public const string VoiceTag = "OW_INV_ENTHRALL";
    /// <summary>Creature local int on the listener: the invoker's id it already warmed to (no further change for 24 hours).</summary>
    public const string VoiceWarmLocal = "OW_INV_ENTHRALL_BY";
    const int Forsaker = 75;
    /// <summary>SHAPE_SPHERE (4). NativeSpell.ShapeSphere is 1, which ShapeList takes for SHAPE_CONE (reported to J 12-07).</summary>
    const int SphereShape = 4;
    const float Foot = 0.3048f, Round = 6f, Day = 24 * 3600f;

    static readonly int[] Handled = [DrainIncarnum, EnthrallingVoice];

    [ModuleInitializer]
    internal static void Register() => ForkNativeSpells.Register(ForkInvocations.System, Cast, Handled);

    /// <summary>The save DC of a native invocation of this level thrown by <paramref name="c"/>.</summary>
    public static int Dc(World w, Creature c, int spell, int level) =>
        ForkInvocations.SaveDc(level, CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha), ForkInvocationsCast.AbilityFocus(w, c, spell))
        + ForkInvocationsCast.PowerBonus(w, c);

    static bool Cast(NativeSpell n)
    {
        var w = n.World;
        if (n.Caster is not Creature c) return false;
        if (!ForkRaceGaps.Tabletop(w)) return true;
        if (CreatureRules.ClassLevel(c, Forsaker) > 0)
        {
            Tell(w, c, "Forsakers cannot use invocations.");
            return true;
        }
        if (ForkInvocationsCast.SpellFailed(w, c)) return true;
        n.Info.CasterLevel += ForkInvocationsCast.PowerBonus(w, c);
        switch (n.SpellId)
        {
            case DrainIncarnum: Drain(n, c); break;
            case EnthrallingVoice: Enthrall(n, c); break;
        }
        return true;
    }

    // ------------------------------------------------------------------ Drain Incarnum

    static void Drain(NativeSpell n, Creature c)
    {
        var w = n.World;
        if (n.Target is not Creature t || t.IsDead) return;
        if (n.Resisted(t)) return;
        if (n.Save(t, NativeSpell.Fortitude, 0, Dc(w, c, DrainIncarnum, DrainLevel) + ForkMetaMagic.HeightenBy(n.Meta)) != 0) return;
        DrainOne(w, c, t);
    }

    /// <summary>What a failed save costs: 1 essentia, or 1 Wisdom when the creature has no essentia pool.</summary>
    public static void DrainOne(World w, Creature by, Creature t)
    {
        if (ForkIncarnum.EssentiaPool(w, t) > 0)
        {
            ForkIncarnum.Hurt(w, t, 1);
            w.MarkChanged(t);
            return;
        }
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = by.Id, SpellId = DrainIncarnum };
        e.Ints[0] = NwRules.AbilityWis; e.Ints[1] = 1;
        w.System<EffectSystem>().Apply(e, k.Permanent, t, 0);
    }

    // ------------------------------------------------------------------ Enthralling Voice

    static void Enthrall(NativeSpell n, Creature c)
    {
        var w = n.World;
        int level = Math.Max(1, n.CasterLevel);
        int dc = Dc(w, c, EnthrallingVoice, VoiceLevel) + ForkMetaMagic.HeightenBy(n.Meta);
        float seconds = (level + 5) * Round;   // concentration ends it sooner (5 rounds after it stops)
        ForkConcentration.Begin(w, c, VoiceTag, EnthrallingVoice, VoiceLevel, lingerRounds: 5);
        var listeners = n.Creatures(SphereShape, 40 * Foot, c.Location, c.Position);
        foreach (var o in listeners)
        {
            if (o is not Creature t || t == c || t.IsDead) continue;
            if (!CanEnthrall(w, c, t, level)) continue;
            if (n.Resisted(t)) continue;
            if (n.Save(t, NativeSpell.Will, NwRules.SaveTypeMind, dc) != 0) continue;
            Fascinate(w, c, t, dc, seconds);
            Warm(w, c, t);
        }
    }

    /// <summary>The listener can be enthralled: HD no more than the invoker level, and it hears (not deafened).</summary>
    public static bool CanEnthrall(World w, Creature c, Creature t, int invokerLevel)
    {
        if (t.TotalLevel > invokerLevel) return false;
        var k = EffectConstants.Of(w);
        int deaf = k["EFFECT_TYPE_DEAF"];
        return !t.Effects.Any(e => e.Type == deaf);
    }

    /// <summary>Fascinated (the engine's condition): no actions, -4 Listen and Spot; new saves against <paramref name="dc"/> when threatened.</summary>
    static void Fascinate(World w, Creature c, Creature t, int dc, float seconds)
    {
        var k = EffectConstants.Of(w);
        var system = w.System<EffectSystem>();
        string link = system.NewLinkId();
        Effect Make(string type, params int[] ints)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = c.Id, SpellId = EnthrallingVoice, Tag = VoiceTag, LinkId = link };
            for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
            return ForkConditions.MarkEffect(e, ForkConditions.Fascinated, dc, NativeSpell.Will);
        }
        foreach (var e in new[] { Make("DAZED"), Make("SKILL_DECREASE", Skills.SkillIds.Listen, 4), Make("SKILL_DECREASE", Skills.SkillIds.Spot, 4) })
            system.Apply(e, k.Temporary, t, seconds);
    }

    /// <summary>One step friendlier towards the invoker for 24 hours, once per invoker.</summary>
    static void Warm(World w, Creature c, Creature t)
    {
        if (t.IsPC || t.Locals.Ints.GetValueOrDefault(VoiceWarmLocal) == (int)c.Id) return;
        int now = w.Factions.Reputation(t, c);
        int to = now <= 10 ? 50 : now < 90 ? 91 : now;
        if (to != now) w.Factions.SetTemporary(t, c, to, false, Day);
        t.Locals.Ints[VoiceWarmLocal] = (int)c.Id;
        w.After(Day, () => { if (!t.IsDestroyed && t.Locals.Ints.GetValueOrDefault(VoiceWarmLocal) == (int)c.Id) t.Locals.Ints.Remove(VoiceWarmLocal); }, persist: false);
    }

    static void Tell(World w, Creature c, string text)
    {
        if (c.IsPC) w.Output?.SendMessage(c, text);
    }
}
