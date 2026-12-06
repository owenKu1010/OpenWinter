using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 514: the acid of the oozes that eats gear (MM gray ooze, black pudding; tabletop rules only). The creature int
/// <see cref="DcLocal"/> (OW_ACID_DISSOLVE) is the Reflex DC (the gray ooze's 16, the black pudding's 21), and the int
/// <see cref="MaterialsLocal"/> (OW_ACID_MATERIALS, a sum of 1 metal, 2 wood, 4 organic matter: leather, hide, cloth; 7 when unset) what it
/// eats (an ochre jelly's acid only flesh: leave DcLocal off; a gelatinous cube's spares iron: 6).
/// <list type="bullet">
/// <item>Its blow that hurt, or what it does to the one it holds each round (constrict): the victim makes a Reflex save (DC +4 while
/// held: the book's -4 on the gear's save), and failing it the worn armour (the chest piece, clothing as armour in this game, and a shield)
/// made of what the acid eats is destroyed, as a smashed item is (<see cref="ForkSunder.Destroy"/>).</item>
/// <item>A weapon of what the acid eats that hits it: its wielder's Reflex save against the same DC, or the weapon is destroyed. Natural
/// weapons and fists are not weapons that dissolve.</item>
/// </list>
/// What an item is made of: its material (fork_material / material property / base item) when it has one, else by the kind: armour of AC 4 and
/// more, blades and metal-headed hafted weapons are metal; AC 3 and less (clothing, padded, leather, hide) is organic; shields, hafted weapons
/// and launchers are wood. Stone, glass, crystal and ice are never eaten.
/// </summary>
public static class ForkDissolve
{
    public const string DcLocal = "OW_ACID_DISSOLVE", MaterialsLocal = "OW_ACID_MATERIALS";
    public const int Metal = 1, Wood = 2, Organic = 4, All = Metal | Wood | Organic;
    public const int HeldPenalty = 4;

    static bool On(World w) => ForkRaceGaps.Tabletop(w);

    static int Dc(Creature c) => c.Locals.Ints.GetValueOrDefault(DcLocal);
    static int Eats(Creature c) => c.Locals.Ints.TryGetValue(MaterialsLocal, out int m) && m > 0 ? m : All;

    /// <summary>Metal, Wood or Organic for the kind of thing an item is made of; 0 for what acid doesn't eat (stone and the like).</summary>
    public static int KindOf(World w, Item item)
    {
        string label = (ForkMaterial.Of(w, item)?.Label ?? ForkRaceSkill.ItemMaterial(w, item)).Trim().ToLowerInvariant();
        if (label.Length > 0)
        {
            if (label.Contains("stone") || label.Contains("glass") || label.Contains("crystal") || label.Contains("ice")) return 0;
            if (label.Contains("wood")) return Wood;
            if (ForkMaterial.Of(w, item) is { NotMetal: true }) return label.Contains("hide") || label.Contains("leather") || label.Contains("cloth") ? Organic : Wood;
            return Metal;
        }
        int material = ForkSunder.Material(item);
        if (material is 37 or 40 or 41 or 42 or 43 or 44 or 45) return Wood;
        if (material is 17 or 31 or 33 or >= 21 and <= 30) return Organic;
        if (material is 1 or 5 or 9 or 11 or 14 or 15) return Metal;
        if (material is 76 or 77 or 100 or 101 or 102 or 103 or 104) return 0;
        return ForkSunder.BuildOf(w, item) switch
        {
            ForkSunder.Build.Blade or ForkSunder.Build.MetalHafted => Metal,
            ForkSunder.Build.Hafted or ForkSunder.Build.Launcher or ForkSunder.Build.LightShield or ForkSunder.Build.HeavyShield or ForkSunder.Build.TowerShield => Wood,
            _ => CreatureRules.ArmourItemAC(w, item) >= 4 ? Metal : Organic,
        };
    }

    /// <summary>
    /// The ooze <paramref name="ooze"/>'s acid on the armour <paramref name="victim"/> wears. <paramref name="held"/>: it holds the victim (the
    /// save is 4 harder). The pieces destroyed, 0 when the save was made or nothing worn is eaten.
    /// </summary>
    public static int Armour(World w, Creature ooze, Creature victim, bool held)
    {
        if (!On(w) || Dc(ooze) <= 0 || ooze == victim || victim.IsDead || ooze.IsDead) return 0;
        var worn = new List<Item>();
        int eats = Eats(ooze);
        foreach (var slot in new[] { EquipSlot.Chest, EquipSlot.LeftHand })
            if (victim.Equipment.TryGetValue(slot, out var item) && !item.Plot && (slot == EquipSlot.Chest || ForkSunder.IsShield(w, item))
                && (KindOf(w, item) & eats) != 0) worn.Add(item);
        if (worn.Count == 0) return 0;
        if (w.System<CombatSystem>().SavingThrow(victim, NwRules.SaveReflex, Dc(ooze) + (held ? HeldPenalty : 0), NwRules.SaveTypeAcid, ooze) != 0) return 0;
        foreach (var item in worn)
            if (!item.IsDestroyed) ForkSunder.Destroy(w, item);
        ForkManeuvers.Tell(w, victim, "强酸溶掉了你身上的防具。");
        return worn.Count;
    }

    /// <summary>An ooze's blow landed (<see cref="CombatSystem"/> calls it): its acid goes to work on the armour of the one struck.</summary>
    public static void OnHit(World w, AttackContext a, int dealt)
    {
        if (dealt <= 0 || a.Ranged || a.Target is not Creature victim || Dc(a.Attacker) <= 0) return;
        Armour(w, a.Attacker, victim, w.System<CombatSystem>().GrapplingWith(a.Attacker, victim));
    }

    /// <summary>A melee blow landed on an ooze (<see cref="CombatSystem"/> calls it): a weapon its acid eats may dissolve.</summary>
    public static void Struck(World w, AttackContext a)
    {
        if (a.Ranged || a.Target is not Creature ooze || Dc(ooze) <= 0 || ooze.IsDead || a.Weapon is not { } weapon || NaturalWeapons.Is(weapon)
            || a.CreatureWeapon || weapon.Plot || !On(w) || a.Attacker == ooze || a.Attacker.IsDead) return;
        if (ForkSunder.BuildOf(w, weapon) == ForkSunder.Build.None || (KindOf(w, weapon) & Eats(ooze)) == 0) return;
        if (w.System<CombatSystem>().SavingThrow(a.Attacker, NwRules.SaveReflex, Dc(ooze), NwRules.SaveTypeAcid, ooze) != 0) return;
        ForkSunder.Destroy(w, weapon);
        ForkManeuvers.Tell(w, a.Attacker, "强酸溶掉了你的武器。");
    }
}
