using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 613 (a feat that gives a kind of movement, with the conditions the book puts on it; tabletop rules only): fork_feat_move.2da, one row a feat and a kind.
/// Feat (feat.2da row) and Kind (Land, Swim, Climb or Burrow) and Feet: a number, <c>land</c> (the creature's land speed) or <c>half</c> (half of it) — Land adds the feet to the land speed
/// (as a movement speed effect), the others set the creature's swim, climb or burrow speed (OW_SWIM, the climb and burrow locals of <see cref="CreatureRules"/>) to what it had plus the feet.
/// Kinds beyond the speeds (request 613): WaterWalk (it walks on water, <see cref="ForkWaterWalk"/>; Feet 1), Leap, Rise and WallRun (feet for <see cref="ForkLeap"/>), Glide (glide speed in feet, <see cref="ForkFlight.GlideLocal"/>: the medium-load glider).
/// Cond, words with ";" between that must all hold: armor:light (no armour above light on the chest), armor:medium (none above medium), load:light or load:medium (what it carries is within encumbrance.2da Normal
/// for its Strength), swimmer (it has a swim speed of its own already, of the race or a template: the bonus is for that, as the aquatic fast movement of the barbarian), terrain:NAME
/// (<see cref="Terrain"/>, where it stands: the Frostfell mastery on cold ground), uphill and downhill (the ground ahead of it rises or falls by a slope of about 20 degrees or more, <see cref="ForkTerrain.Slope"/>: the Mountain Warrior's speed uphill). Looked at every few seconds; what the feat added is taken back when a condition stops holding.
/// </summary>
public sealed class ForkFeatMove(World world) : IWorldSystem
{
    public const string Table = "fork_feat_move", AddedPrefix = "OW_FMOVE_ADD_", EffectTag = "OW_FMOVE_LAND";
    const float Scan = 3f;
    float _wait;
    static readonly (string Kind, string Local)[] Kinds = [("Swim", "OW_SWIM"), ("Climb", CreatureRules.ClimbSpeedLocal), ("Burrow", CreatureRules.BurrowSpeedLocal),
        ("WaterWalk", ForkWaterWalk.Local), ("Leap", ForkLeap.FeetLocal), ("Rise", ForkLeap.RiseLocal), ("WallRun", ForkLeap.WallLocal), ("Glide", ForkFlight.GlideLocal)];

    public void Step(float dt)
    {
        if ((_wait += dt) < Scan) return;
        _wait = 0;
        if (!ForkRaceGaps.Tabletop(world) || world.Resources.TwoDA(Table).RowCount == 0) return;
        foreach (var c in world.AllObjects.OfType<Creature>().ToList())
            if (!c.IsDead && !c.IsDestroyed && c.Area != null) Sync(c);
    }

    public void Sync(Creature c)
    {
        var t = world.Resources.TwoDA(Table);
        var add = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int landFeet = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Feat", -1) is not (>= 0 and var feat) || !CreatureRules.HasFeat(world, c, feat, ignoreUses: true)) continue;
            string kind = t.Get(r, "Kind").Trim();
            if (!Holds(c, t.Get(r, "Cond"), kind)) continue;
            int feet = Feet(c, t.Get(r, "Feet").Trim());
            if (kind.Equals("Land", StringComparison.OrdinalIgnoreCase)) landFeet += feet;
            else add[kind] = add.GetValueOrDefault(kind) + feet;
        }
        foreach (var (kind, local) in Kinds)
        {
            string key = AddedPrefix + kind.ToUpperInvariant();
            int was = c.Locals.Ints.GetValueOrDefault(key), now = add.GetValueOrDefault(kind);
            if (was == now) continue;
            int value = Math.Max(0, c.Locals.Ints.GetValueOrDefault(local) - was + now);
            if (value > 0) c.Locals.Ints[local] = value; else c.Locals.Ints.Remove(local);
            c.Locals.Touch(local);
            if (now > 0) c.Locals.Ints[key] = now; else c.Locals.Ints.Remove(key);
            c.Locals.Touch(key);
        }
        SyncLand(c, landFeet);
    }

    void SyncLand(Creature c, int feet)
    {
        var sys = world.System<EffectSystem>();
        var k = EffectConstants.Of(world);
        var have = c.Effects.FirstOrDefault(e => e.Tag == EffectTag);
        if (have != null && have.Ints[1] == feet) return;
        if (have != null) sys.RemoveOnly(c, have);
        if (feet <= 0) return;
        int percent = Math.Max(1, feet * 100 / Math.Max(1, CreatureRules.LandSpeedFeet(world, c)));   // of the speed it has without this
        var e = new Effect { Type = k["EFFECT_TYPE_MOVEMENT_SPEED_INCREASE"], SubType = k.Extraordinary, Creator = c.Id, SpellId = -1, Tag = EffectTag };
        e.Ints[0] = percent; e.Ints[1] = feet;
        sys.Apply(e, k.Permanent, c, 0);
    }

    int Feet(Creature c, string cell) => cell.ToLowerInvariant() switch
    {
        "land" => CreatureRules.LandSpeedFeet(world, c),
        "half" => CreatureRules.LandSpeedFeet(world, c) / 2,
        var s => int.TryParse(s, out int feet) ? feet : 0,
    };

    bool Holds(Creature c, string cond, string kind)
    {
        foreach (var word in cond.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = word.IndexOf(':');
            string name = (colon >= 0 ? word[..colon] : word).ToLowerInvariant(), arg = colon >= 0 ? word[(colon + 1)..].Trim().ToLowerInvariant() : "";
            bool ok = name switch
            {
                "armor" => ArmorRank(c) <= (arg == "light" ? 1 : arg == "medium" ? 2 : 3),
                "load" => arg == "medium" ? Medium(c) : Light(c),
                "swimmer" => Kinds.FirstOrDefault(k => k.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase)).Local is { } local
                    && c.Locals.Ints.GetValueOrDefault(local) - c.Locals.Ints.GetValueOrDefault(AddedPrefix + kind.ToUpperInvariant()) > 0,
                "terrain" => c.Area != null && Enum.TryParse<Terrain>(arg, true, out var terrain) && ForkTerrain.Of(world, c) == terrain,
                "uphill" => ForkTerrain.Slope(world, c) >= ForkTerrain.SlopeLimit,          // request 596-3: the ground ahead rises
                "downhill" => ForkTerrain.Slope(world, c) <= -ForkTerrain.SlopeLimit,
                _ => true,
            };
            if (!ok) return false;
        }
        return true;
    }

    /// <summary>1 none or light, 2 medium, 3 heavy: the armour on the chest.</summary>
    int ArmorRank(Creature c)
    {
        if (!c.Equipment.TryGetValue(EquipSlot.Chest, out var armor) || armor.BaseItem != ItemRules.BaseItemArmor) return 1;
        string kind = ForkArmor.Kind(world, armor);
        if (kind.Length > 0) return kind.StartsWith("l", StringComparison.OrdinalIgnoreCase) ? 1 : kind.StartsWith("m", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
        int ac = world.Inventory.Rules.BaseAC(armor);
        return ac <= 3 ? 1 : ac <= 5 ? 2 : 3;
    }

    /// <summary>Within a medium load: up to the weight where heavy encumbrance begins (encumbrance.2da Heavy).</summary>
    bool Medium(Creature c)
    {
        var t = world.Resources.TwoDA("encumbrance");
        int str = Math.Clamp(world.Inventory.Rules.CarryStrength(c), 0, Math.Max(0, t.RowCount - 1));
        return CreatureRules.CarriedWeight(world, c) <= t.GetInt(str, "Heavy", int.MaxValue / 2);
    }

    bool Light(Creature c)
    {
        var t = world.Resources.TwoDA("encumbrance");
        int str = Math.Clamp(world.Inventory.Rules.CarryStrength(c), 0, Math.Max(0, t.RowCount - 1));
        return CreatureRules.CarriedWeight(world, c) <= t.GetInt(str, "Normal", int.MaxValue / 2) * 10 / 10;
    }
}
