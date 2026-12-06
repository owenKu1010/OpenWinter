using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 474 (Eberron Campaign Setting, chapter 3): the feats are found by their feat.2da LABEL and do nothing while the row isn't there, under
/// both rule sets (they are the book's feats, there is no classic version).
/// <list type="bullet">
/// <item>Wand Mastery (<see cref="WandMastery"/>): the user of a wand adds 2 to its spells' save DC and caster level.</item>
/// <item>Attune Magic Weapon (<see cref="AttuneMagicWeapon"/>, <see cref="ForkAttune"/>): a weapon with any item property, held in a hand for
/// 24 game hours (1440 minutes, counted per weapon and per holder in the item int OW_ATTUNED_ plus the holder's id; saved with the item),
/// gives +1 to attack and damage (an insight bonus: it doesn't add to the opportunist's, the larger counts).</item>
/// </list>
/// </summary>
public static class ForkEberronFeats
{
    public const string WandMastery = "ZH_WandMastery", ExtraRings = "ZH_ExtraRings", AttuneMagicWeapon = "ZH_AttuneMagicWeapon";
    public const int MagicWand = 46, EnchantedWand = 106, WandBonus = 2;

    /// <summary>The feat.2da row with this LABEL (-1: none).</summary>
    public static int FeatOf(World w, string label) => w.Resources.TwoDA("feat").Find("LABEL", label);

    public static bool Has(World w, Creature c, string label) => FeatOf(w, label) is >= 0 and var f && CreatureRules.HasFeat(w, c, f, ignoreUses: true);

    /// <summary>Extra Rings: the creature may wear a third and fourth magic ring (slots 18 and 19, <see cref="EquipSlot.ExtraRings"/>).</summary>
    public static bool CanWearExtraRings(World w, Creature c) => Has(w, c, ExtraRings);

    /// <summary>What a wand's spell gains from its user: <see cref="WandBonus"/> when she has Wand Mastery and the item is a wand (else 0).</summary>
    public static int Wand(World w, GameObject user, Item item) =>
        item.BaseItem is MagicWand or EnchantedWand && user is Creature c && Has(w, c, WandMastery) ? WandBonus : 0;
}

/// <summary>Counts how long the weapons in the hands of those with Attune Magic Weapon have been held (<see cref="ForkEberronFeats"/>).</summary>
public sealed class ForkAttune : IWorldSystem
{
    public const string Local = "OW_ATTUNED_";
    public const int Minutes = 24 * 60;

    readonly World _w;
    float _timer;
    long _last = -1;
    readonly Dictionary<(uint Holder, uint Item), double> _part = new();

    public ForkAttune(World w) => _w = w;
    public int Order => 104;

    /// <summary>The game minutes this holder has held this weapon.</summary>
    public static int Held(Item weapon, uint holder) => weapon.Locals.Ints.GetValueOrDefault(Local + holder);

    public static bool Attuned(Item weapon, uint holder) => Held(weapon, holder) >= Minutes;

    /// <summary>+1 to the attack and the damage of an attuned magic weapon in the hands of one with the feat.</summary>
    public static int Bonus(World w, AttackContext a) =>
        a.Weapon is { IsDestroyed: false } weapon && !a.CreatureWeapon && weapon.Properties.Count > 0 && Attuned(weapon, a.Attacker.Id)
        && ForkEberronFeats.Has(w, a.Attacker, ForkEberronFeats.AttuneMagicWeapon) ? 1 : 0;

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0) return;
        _timer = 5f;
        Tick();
    }

    /// <summary>Adds the game time since the last tick to every magic weapon those with the feat hold.</summary>
    public void Tick()
    {
        long now = _w.Clock.TotalMs;
        long before = _last;
        _last = now;
        if (before < 0 || now <= before) return;
        double minutes = (now - before) / (_w.Clock.HourMs / 60.0);
        if (ForkEberronFeats.FeatOf(_w, ForkEberronFeats.AttuneMagicWeapon) < 0) return;
        foreach (var c in _w.AllObjects.OfType<Creature>().ToList())
        {
            if (c.IsDead || c.IsDestroyed || !ForkEberronFeats.Has(_w, c, ForkEberronFeats.AttuneMagicWeapon)) continue;
            foreach (int slot in new[] { EquipSlot.RightHand, EquipSlot.LeftHand })
            {
                if (!c.Equipment.TryGetValue(slot, out var weapon) || weapon.IsDestroyed || weapon.Properties.Count == 0 || !_w.Inventory.Rules.IsWeapon(weapon.BaseItem) || Attuned(weapon, c.Id)) continue;
                var key = (c.Id, weapon.Id);
                double total = _part.GetValueOrDefault(key) + minutes;
                int whole = (int)total;
                _part[key] = total - whole;
                if (whole <= 0) continue;
                string name = Local + c.Id;
                int was = Held(weapon, c.Id);
                weapon.Locals.Ints[name] = Math.Min(Minutes, was + whole);
                weapon.Locals.Touch(name);
                if (was < Minutes && weapon.Locals.Ints[name] >= Minutes) _w.Output?.SendMessage(c, "You have studied your weapon long enough to feel attuned to it.");
            }
        }
    }
}

/// <summary>
/// Request 474, Extra Rings: the third and fourth ring slots only work for one with the feat. Every five seconds a creature wearing a ring in either
/// without it (the feat lost to a level change, or a saved character read back without it) has the ring taken off into the pack; with the pack full it
/// is put on the ground at its feet. The player is told which.
/// </summary>
public sealed class ForkExtraRings : IWorldSystem
{
    readonly World _w;
    float _timer;

    public ForkExtraRings(World w) => _w = w;
    public int Order => 105;

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0) return;
        _timer = 5f;
        Tick();
    }

    public void Tick()
    {
        foreach (var c in _w.AllObjects.OfType<Creature>().ToList())
        {
            if (c.IsDestroyed || c.Area == null || !c.Equipment.ContainsKey(EquipSlot.LeftRing2) && !c.Equipment.ContainsKey(EquipSlot.RightRing2) || ForkEberronFeats.CanWearExtraRings(_w, c)) continue;
            foreach (int bit in new[] { EquipSlot.LeftRing2, EquipSlot.RightRing2 })
            {
                if (!c.Equipment.TryGetValue(bit, out var ring)) continue;
                if (_w.Inventory.Unequip(c, ring, force: false)) { Tell(c, "Without the Extra Rings feat you can wear only two rings: the ring was taken off."); continue; }
                _w.Inventory.Drop(ring, new Location(c.Area.Id, c.Position, 0), c);
                Tell(c, "Without the Extra Rings feat you can wear only two rings, and your pack is full: the ring fell at your feet.");
            }
        }
    }

    void Tell(Creature c, string text) { if (c.HasPlayer) _w.Output?.SendMessage(c, text); }
}
