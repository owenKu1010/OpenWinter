using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The net (a fork addition; baseitems label "zh_net", a thrown weapon that does no damage): a hit entangles the target, if it
/// is no more than one size larger than the thrower. Tabletop rules: nor more than one size smaller; a ranged touch attack at up
/// to 10 ft; the entangled creature moves at half speed with -2 to attacks and -4 to Dexterity, can't charge, has to make a
/// Concentration check (DC 15) to cast (<see cref="Hampers"/>), and gets free with Escape Artist (DC
/// <see cref="EscapeDc"/>) or by bursting the net (Strength, DC <see cref="BurstDc"/>), whichever it is better at. A creature
/// without a player tries every round, a player by using Escape Artist. Classic rules (OW_RULES_CLASSIC): an ordinary
/// attack at any range, and the target is rooted for <see cref="HoldSeconds"/> (ten rounds).
/// </summary>
public static class NetWeapon
{
    public const string Label = "zh_net", Tag = "OW_NET";
    public const int EscapeDc = 20, BurstDc = 25;
    public const float HoldSeconds = 60f, RangeMetres = 3.048f;

    public static bool IsNet(World w, int baseItem) =>
        baseItem >= 0 && w.Resources.TwoDA("baseitems").Get(baseItem, "label").Equals(Label, StringComparison.OrdinalIgnoreCase);

    /// <summary>Entangles the target of a net that hit. False when the target is too big, immune or already netted.</summary>
    public static bool Entangle(World w, Creature thrower, Creature target)
    {
        if (target.IsDead || target.Effects.Any(e => e.Tag == Tag)) return false;
        int larger = CreatureRules.CreatureSize(w, target) - CreatureRules.CreatureSize(w, thrower);
        if (larger > 1 || larger < -1 && Combat.ForkClassRules.Pnp(w)) return false;
        if (CreatureRules.IsImmune(w, target, NwRules.ImmunityEntangle, thrower)) return false;
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        if (!Combat.ForkClassRules.Pnp(w))
            fx.Apply(new Effect { Type = NwRules.EffectEntangle, SubType = k.Extraordinary, Tag = Tag, Creator = thrower.Id, Ints = new[] { EscapeDc } },
                k.Temporary, target, HoldSeconds);
        else
        {
            void Part(string type, params int[] ints)
            {
                var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Extraordinary, Tag = Tag, Creator = thrower.Id };
                for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
                fx.Apply(e, k.Permanent, target, 0);
            }
            Part("MOVEMENT_SPEED_DECREASE", 50);
            Part("ATTACK_DECREASE", 2, Combat.CombatK.AttackBonusMisc);
            Part("ABILITY_DECREASE", NwRules.AbilityDex, 4);
            if (!IsNetted(target)) return false;   // immune to every part
        }
        w.Output?.SendMessage(target, "You are caught in the net!");
        return true;
    }

    public static bool IsNetted(Creature c) => c.Effects.Any(e => e.Tag == Tag);

    /// <summary>In a net under tabletop rules: no charging, and a Concentration check to cast.</summary>
    public static bool Hampers(World w, Creature c) => IsNetted(c) && Combat.ForkClassRules.Pnp(w);

    /// <summary>A net thrown under tabletop rules: a touch attack within <see cref="RangeMetres"/>.</summary>
    public static bool IsPnpNet(World w, Item? weapon) => weapon != null && IsNet(w, weapon.BaseItem) && Combat.ForkClassRules.Pnp(w);

    /// <summary>One try to get out: Escape Artist (int.MinValue without the skill) or bursting the net, whichever is likelier. A roll of 0 is rolled here.</summary>
    public static bool TryFree(World w, Creature c, int escapeBonus, int roll = 0)
    {
        int cutter = ForkGear.EntangleBonus(w, c);                      // 586-8
        int burst = CreatureRules.AbilityModifier(w, c, NwRules.AbilityStr) + cutter;
        if (escapeBonus != int.MinValue) escapeBonus += cutter;
        bool escape = escapeBonus != int.MinValue && escapeBonus - EscapeDc >= burst - BurstDc;
        if ((roll > 0 ? roll : Random.Shared.Next(1, 21)) + (escape ? escapeBonus : burst) < (escape ? EscapeDc : BurstDc)) return false;
        w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == Tag);
        w.Output?.SendMessage(c, "You break free of the net.");
        return true;
    }
}
