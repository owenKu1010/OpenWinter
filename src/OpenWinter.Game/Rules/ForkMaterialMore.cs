using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 581, the rest of what the special materials do. Columns of fork_material.2da, all optional:
/// <c>DimSkillBonus</c> ("hide:2": while the wearer stands in dim light or darkness; thistledown), <c>HideFree</c> (forest or
/// undergrowth: there this armour's or shield's check penalty doesn't count against Hide; bronzewood, wildwood),
/// <c>GhostTouch</c> = 1 (a bow or its arrows; serren), <c>HitWill</c> = DC and <c>HitWis</c> = points (a damaging hit takes
/// Wisdom unless the save is made; stygian ice) with <c>Brittle</c> = DC (the wielder's Reflex save on each damaging hit, or
/// the weapon takes the same damage), <c>SoulTrap</c> = 1 (a melee kill holds the soul in the weapon until it is destroyed;
/// thinaun), <c>Reforms</c> = 1 (broken, it stays as pieces that go together again with no check or cost; aurorum),
/// <c>DeflectHalf</c> = 1 (half the armour or shield bonus, rounded down, is a deflection bonus instead; hydraulic crystal).
/// Classic rules ignore all of them.
/// </summary>
public static class ForkMaterialMore
{
    public const string SoulLocal = "OW_THINAUN_SOUL";

    static int Number(World w, Item? item, string column) => int.TryParse(ForkMaterial.Cell(w, item, column), out int n) ? n : 0;

    public static int DimSkillBonus(World w, Creature c, int skill)
    {
        int total = 0;
        foreach (var item in c.Equipment.Values.Distinct())
            if (ForkMaterial.Cell(w, item, "DimSkillBonus") is { Length: > 0 } cell) total += ForkMaterial.SkillPart(w, cell, skill);
        return total > 0 && ForkLightLevel.Dimly(w, c) ? total : 0;
    }

    /// <summary>The check penalty points the creature's wooden armour and shield give back to Hide where it stands.</summary>
    public static int HideFree(World w, Creature c, int skill)
    {
        if (skill != Society.PerceptionSystem.SkillHide || w.ClassicRules || c.Area is not { } area) return 0;
        int back = 0;
        foreach (var (slot, item) in c.Equipment)
        {
            if (slot != EquipSlot.Chest && slot != EquipSlot.LeftHand) continue;
            bool there = ForkMaterial.Cell(w, item, "HideFree").ToLowerInvariant() switch
            {
                "forest" => ForkTerrain.Of(w, c) == Terrain.Forest,
                "undergrowth" => ForkTerrain.Undergrowth(w, area, c.Position),
                _ => false,
            };
            if (!there) continue;
            back += slot == EquipSlot.Chest ? CreatureRules.ArmourCheck(w, item)
                : ForkSunder.IsShield(w, item) ? Math.Abs(CreatureRules.ShieldCheckPenalty(w, item)) : 0;
        }
        return back;
    }

    public static bool GhostTouch(World w, Item? item) => Number(w, item, "GhostTouch") == 1;

    public static bool Reforms(World w, Item item) => Number(w, item, "Reforms") == 1;

    public static bool DeflectsHalf(World w, Item? item) => Number(w, item, "DeflectHalf") == 1;

    /// <summary>A blow of a weapon has landed (after its damage).</summary>
    public static void Landed(World w, AttackOutcome o)
    {
        var a = o.Context;
        if (o.Dealt <= 0 || w.ClassicRules || a.Weapon is not { IsDestroyed: false } weapon || a.Target is not Creature t) return;
        var att = a.Attacker;
        var dice = w.System<CombatSystem>().Dice;
        if (Number(w, weapon, "SoulTrap") == 1 && !a.Ranged && o.Killed && !weapon.Locals.Objects.ContainsKey(SoulLocal)) Trap(t, weapon);
        if (Number(w, weapon, "HitWill") is > 0 and var dc && !o.Killed && !Saves(w, dice, t, NwRules.SaveWill, dc, att))
        {
            var k = EffectConstants.Of(w);
            var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Extraordinary, Creator = att.Id };
            e.Ints[0] = NwRules.AbilityWis;
            e.Ints[1] = Math.Max(1, Number(w, weapon, "HitWis"));
            w.System<EffectSystem>().Apply(e, k.Permanent, t, 0);
        }
        if (Number(w, weapon, "Brittle") is > 0 and var reflex && !Saves(w, dice, att, NwRules.SaveReflex, reflex, null))
            ForkSunder.Damage(w, weapon, o.Dealt, null);
    }

    static bool Saves(World w, IDice dice, Creature c, int save, int dc, GameObject? versus)
    {
        int roll = dice.Roll(20);
        return roll == 20 || roll != 1 && roll + CreatureRules.SavingThrow(w, c, save, NwRules.SaveTypeAll, versus) >= dc;
    }

    /// <summary>The weapon holds the dead creature's soul: it can't be raised while the weapon exists.</summary>
    public static void Trap(Creature corpse, Item weapon)
    {
        weapon.Locals.Objects[SoulLocal] = corpse.Id;
        weapon.Locals.Touch(SoulLocal);
        corpse.Locals.Ints[ForkSoulBind.LocalBound] = 1;
        corpse.Locals.Objects[ForkSoulBind.LocalGem] = weapon.Id;
        corpse.Locals.Touch(ForkSoulBind.LocalBound);
        corpse.Locals.Touch(ForkSoulBind.LocalGem);
    }
}
