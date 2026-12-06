using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The small things the old Customize Character hak did, done by the game (request 459, second batch; not a 3.5 rule):
/// the patron deity, permanent visual effects a player puts on themselves, the sheath and quiver model of a weapon, and
/// identifying what is picked up. All of it is for the player's own creature and its associates.
/// </summary>
public static class ForkCcohMisc
{
    public const string VfxTag = "OW_CCOH_VFX", ScabbardLocal = "OW_SCAB_", ScabbardDefault = "OW_SCAB_DEFAULT", AutoIdentLocal = "OW_AUTOIDENT";
    public const int MaxDeity = 64, MaxVfx = 100000;

    /// <summary>The target is the player's own creature or one of its associates.</summary>
    public static Creature? Mine(World w, Creature player, Creature? target) =>
        target != null && !target.IsDestroyed && AssociateService.PlayerMaster(w, target) == player ? target : null;

    // ------------------------------------------------------------------ deity
    /// <summary>Sets the patron deity (empty clears). False when the target is not the player's or the name is too long.</summary>
    public static bool SetDeity(World w, Creature player, Creature? target, string name)
    {
        name = name.Trim();
        if (Mine(w, player, target) is not { } c || name.Length > MaxDeity) return false;
        c.Deity = name;
        w.MarkChanged(c);
        return true;
    }

    // ------------------------------------------------------------------ visual effects
    /// <summary>The visual effects on the creature put there by the player (their visualeffects.2da numbers).</summary>
    public static List<int> Vfx(Creature c) => c.Effects.Where(e => e.Tag == VfxTag).Select(e => e.Ints[0]).Distinct().Order().ToList();

    /// <summary>Puts a permanent visual effect on, or takes it off when it is there already. 1 on, 0 off, -1 refused.</summary>
    public static int ToggleVfx(World w, Creature player, Creature? target, int vfx, bool supernatural)
    {
        if (Mine(w, player, target) is not { } c || vfx <= 0 || vfx > MaxVfx) return -1;
        var fx = w.System<EffectSystem>();
        var have = c.Effects.Where(e => e.Tag == VfxTag && e.Ints[0] == vfx).ToList();
        if (have.Count > 0) { foreach (var e in have) fx.Remove(c, e); return 0; }
        var k = EffectConstants.Of(w);
        var effect = new Effect { Type = k.VisualEffect, SubType = supernatural ? k.Supernatural : k.Magical, Creator = player.Id, Tag = VfxTag, IgnoreImmunity = true };
        effect.Ints[0] = vfx;
        fx.Apply(effect, k.Permanent, c, 0);
        return 1;
    }

    /// <summary>Takes every visual effect the player put on. How many came off, -1 when refused.</summary>
    public static int ClearVfx(World w, Creature player, Creature? target)
    {
        if (Mine(w, player, target) is not { } c) return -1;
        var fx = w.System<EffectSystem>();
        var have = c.Effects.Where(e => e.Tag == VfxTag).ToList();
        foreach (var e in have) fx.Remove(c, e);
        return have.Count;
    }

    // ------------------------------------------------------------------ sheath and quiver
    /// <summary>One weapon type's wings values (the model of the sheath or quiver): -1 leaves the wings alone.</summary>
    public readonly record struct Scabbard(int OnEquip, int OnUnequip, int NoAmmoEquip, int NoAmmoUnequip);

    /// <summary>The setting for a base item type (-1 for the default one for any weapon); null when none is set.</summary>
    public static Scabbard? ScabbardOf(Creature c, int baseItem)
    {
        if (!c.Locals.Strings.TryGetValue(baseItem < 0 ? ScabbardDefault : ScabbardLocal + baseItem, out var s)) return null;
        var p = s.Split(',');
        if (p.Length != 4 || p.Any(x => !int.TryParse(x, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))) return null;
        int V(int i) => int.Parse(p[i], CultureInfo.InvariantCulture);
        return new Scabbard(V(0), V(1), V(2), V(3));
    }

    /// <summary>Remembers (or, with all four -1 and clear true, forgets) the setting on the creature. False when refused.</summary>
    public static bool SetScabbard(World w, Creature player, Creature? target, int baseItem, Scabbard s, bool clear)
    {
        if (Mine(w, player, target) is not { } c || baseItem < -1 || baseItem > 5000) return false;
        string key = baseItem < 0 ? ScabbardDefault : ScabbardLocal + baseItem;
        if (clear) c.Locals.Strings.Remove(key);
        else c.Locals.Strings[key] = string.Join(',', new[] { s.OnEquip, s.OnUnequip, s.NoAmmoEquip, s.NoAmmoUnequip }.Select(x => x.ToString(CultureInfo.InvariantCulture)));
        c.Locals.Touch(key);
        return true;
    }

    /// <summary>
    /// A weapon was put on or taken off: the wings take the model its setting gives (the type's own, else the default one; a ranged
    /// weapon with no ammunition takes the NoAmmo values).
    /// </summary>
    public static void WeaponMoved(World w, Creature c, Item item, bool equipped)
    {
        var baseitems = w.Resources.TwoDA("baseitems");
        if (item.BaseItem < 0 || item.BaseItem >= baseitems.RowCount || baseitems.GetInt(item.BaseItem, "WeaponType", 0) <= 0) return;
        if ((ScabbardOf(c, item.BaseItem) ?? ScabbardOf(c, -1)) is not { } s) return;
        bool noAmmo = !baseitems.IsEmpty(item.BaseItem, "RangedWeapon") && baseitems.GetInt(item.BaseItem, "RangedWeapon", 0) > 0
            && !c.Equipment.ContainsKey(EquipSlot.Arrows) && !c.Equipment.ContainsKey(EquipSlot.Bullets) && !c.Equipment.ContainsKey(EquipSlot.Bolts);
        int wings = equipped ? (noAmmo ? s.NoAmmoEquip : s.OnEquip) : (noAmmo ? s.NoAmmoUnequip : s.OnUnequip);
        if (wings < 0 || c.Wings == wings) return;
        c.Wings = wings;
        w.MarkChanged(c);
    }

    // ------------------------------------------------------------------ auto-identify
    /// <summary>Whether what the player picks up is identified at once: their own setting if they made one, else the module's.</summary>
    public static bool AutoIdentify(World w, Creature c) =>
        (c.Locals.Ints.TryGetValue(AutoIdentLocal, out int own) ? own : w.Module.Locals.Ints.GetValueOrDefault(AutoIdentLocal)) > 0;

    public static void SetAutoIdentify(Creature c, bool on)
    {
        c.Locals.Ints[AutoIdentLocal] = on ? 1 : 0;
        c.Locals.Touch(AutoIdentLocal);
    }
}
