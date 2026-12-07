using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 322 (Oak Body), both rule sets.
/// Creature local int OW_UNARMED_OBJECT_FULL = 1: <see cref="UnarmedObjectLocal"/> multiplies only the blows of a full
/// attack (<see cref="AttackContext.FullAttack"/>): in real time a round's own swings (not attacks of opportunity,
/// cleaves, a charge's single blow, maneuvers or scripted attacks); in turn-based play the turn's attacks once they are
/// a full attack, the first swing declaring it when the move action is still there.
/// Creature local string OW_WEAK_MATERIAL (materials split by ';'): a weapon blow made with something of one of them
/// (the ammunition of a launcher, else the weapon; the material as <see cref="Rules.ForkRaceSkill.ItemMaterial"/> reads it,
/// "Wood" for any wood) hurts it more: its damage times OW_WEAK_MATERIAL_TIMES (≥2), then OW_WEAK_MATERIAL_DMG added
/// (dice such as 1d6, or a number), of the blow's own physical type, before damage reduction, not multiplied on a critical.
/// Request 519 (the same Oak Body, "any special attack that affects wood"): creature local string OW_BODY_MATERIAL, what its
/// body is made of (materials split by ';', "Wood" for any wood); <see cref="BodyMadeOf"/> (OW_BodyMadeOf) answers whether it is
/// of one of the materials asked, so a spell script that works only on a material (warp wood, wood shape, repel wood) takes it
/// as a target and its effect on it as on the wooden thing. Both rule sets; the engine itself casts none of them.
/// </summary>
public sealed partial class CombatSystem
{
    public const string BodyMaterialLocal = "OW_BODY_MATERIAL";
    public const string UnarmedObjectFullLocal = "OW_UNARMED_OBJECT_FULL";
    public const string WeakMaterialLocal = "OW_WEAK_MATERIAL", WeakMaterialDamageLocal = "OW_WEAK_MATERIAL_DMG", WeakMaterialTimesLocal = "OW_WEAK_MATERIAL_TIMES";

    /// <summary>
    /// Asked by a round swing of a driven creature (turn-based play) whether its attacks are a full attack; may make
    /// them one. Set by whoever drives the rounds. Not saved.
    /// </summary>
    public Func<Creature, bool>? FullAttackGate;

    /// <summary>iprp_matcost rows of the woods (ForkSunder's table): darkwood, ironwood, wood and the like.</summary>
    static readonly int[] WoodRows = [37, 40, 41, 42, 43, 44, 45];

    bool RoundSwingIsFullAttack(AttackContext a)
    {
        var c = a.Attacker;
        if (!Driven(c)) return true;
        // Turn-based: asking spends the move action, so only where the answer matters.
        bool matters = c.Locals.Ints.GetValueOrDefault(UnarmedObjectFullLocal) == 1 && c.Locals.Ints.GetValueOrDefault(UnarmedObjectLocal) > 1
            && a.Unarmed && a.Target is Door or Placeable;
        return matters && FullAttackGate?.Invoke(c) == true;
    }

    void MaterialWeakness(AttackContext a, Creature t, DamageRoll d)
    {
        if (t.Locals.Strings.GetValueOrDefault(WeakMaterialLocal) is not { Length: > 0 } list) return;
        var item = a.Ranged && !a.Thrown ? a.Ammo ?? a.Weapon : a.Weapon;
        if (item == null || !MadeOfAny(_world, item, list)) return;
        int times = t.Locals.Ints.GetValueOrDefault(WeakMaterialTimesLocal);
        if (times > 1)
        {
            foreach (var k in d.ByType.Keys.ToList()) d.ByType[k] *= Math.Min(times, 100);
            foreach (var k in d.Unresisted.Keys.ToList()) d.Unresisted[k] *= Math.Min(times, 100);
        }
        if (t.Locals.Strings.GetValueOrDefault(WeakMaterialDamageLocal) is not { Length: > 0 } cell) return;
        int extra = 0;
        if (OpenWinter.Game.Rules.ForkAging.Dice(cell.Trim()) is { } dice)
            for (int i = 0; i < Math.Min(dice.Count, 100); i++) extra += a.Dice.Roll(dice.Faces);
        else if (int.TryParse(cell.Trim(), out int flat)) extra = flat;
        if (extra <= 0) return;
        int type = d.ByType.Keys.Where(k => (k & CombatK.PhysicalDamage) != 0).DefaultIfEmpty(CombatK.DamageBludgeoning).First();
        d.ByType[type] = d.ByType.GetValueOrDefault(type) + extra;
    }

    /// <summary>The creature's body is made of one of <paramref name="materials"/> (split by ';'; "Wood" is any wood, by its own OW_BODY_MATERIAL, which may list several).</summary>
    public static bool BodyMadeOf(Creature c, string materials)
    {
        if (c.Locals.Strings.GetValueOrDefault(BodyMaterialLocal) is not { Length: > 0 } own) return false;
        var mine = own.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var wanted in materials.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            foreach (string m in mine)
                if (m.Equals(wanted, StringComparison.OrdinalIgnoreCase) || wanted.Equals("Wood", StringComparison.OrdinalIgnoreCase) && m.Contains("wood", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>The item is of one of the materials (split by ';'; "Wood" is any wood), as <see cref="Rules.ForkRaceSkill.ItemMaterial"/> reads it, or a material property row number.</summary>
    public static bool MadeOfAny(World w, Item item, string materials)
    {
        string own = OpenWinter.Game.Rules.ForkRaceSkill.ItemMaterial(w, item);
        int row = ForkSunder.Material(item);
        foreach (var wanted in materials.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (own.Length > 0 && own.Equals(wanted, StringComparison.OrdinalIgnoreCase)) return true;
            if (int.TryParse(wanted, out int n) && n > 0 && n == row) return true;
            if (wanted.Equals("Wood", StringComparison.OrdinalIgnoreCase)
                && (WoodRows.Contains(row) || own.Contains("wood", StringComparison.OrdinalIgnoreCase))) return true;
        }
        return false;
    }
}
