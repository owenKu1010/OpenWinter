using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 441 (1): fire damage landing inside an area of effect (Web burns away). When a creature, placeable or door takes
/// fire damage (DAMAGE_TYPE_FIRE, before resistance; the area's own damage does not count) while standing in an area of
/// effect, that area gets the NWNX event <see cref="Event"/> (OBJECT_SELF = the area of effect; DAMAGER, TARGET, SPELL, AMOUNT),
/// once for each fire hit, a moment after the damage. Nothing is done when no script listens. The module's script decides
/// (remove the area, hurt those inside).
/// </summary>
public static class ForkFireInArea
{
    public const string Event = "OW_ON_FIRE_IN_AREA";
    const int Fire = 256;

    public static void Note(World w, GameObject target, uint damager, IReadOnlyDictionary<int, int> byType, int spellId)
    {
        if (!byType.TryGetValue(Fire, out int amount) || amount <= 0 || target.Area is not { } area) return;
        foreach (var aoe in area.Objects.OfType<AreaOfEffect>().ToArray())
        {
            if (aoe.IsDestroyed || aoe.Id == damager || !aoe.Contains(target.Position)) continue;
            var ev = NwnxEvent.Begin(w, Event, aoe);
            if (ev == null) continue;
            ev.Add("DAMAGER", w.Get(damager)).Add("TARGET", target).Add("SPELL", spellId).Add("AMOUNT", amount);
            w.After(0, () => { if (!aoe.IsDestroyed) ev.Fire(); });
        }
    }
}
