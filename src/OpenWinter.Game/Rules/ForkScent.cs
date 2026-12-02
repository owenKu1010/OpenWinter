using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The range of the Scent ability (Monster Manual, Scent): 30 feet; 60 if the other creature is upwind, 15 if it is
/// downwind. Only outdoors and where a script has set the wind (SetAreaWind): the wind an area file asks for has no
/// direction. Within 45 degrees of the wind counts as up- or downwind. A strong odour doubles the range and an
/// overpowering one trebles it: a creature with a troglodyte's stench, or whose local <see cref="OdourLocal"/> is 2 or 3.
/// </summary>
public static class ForkScent
{
    const float Feet = 30f, UpwindFeet = 60f, DownwindFeet = 15f, Along = 0.7071f;

    /// <summary>On the scented creature: how many times as far it can be smelled (2 strong, 3 overpowering).</summary>
    public const string OdourLocal = "OW_ODOUR";

    public static float RangeFeet(World w, Creature observer, Creature scented) => WindFeet(w, observer, scented) * Odour(w, scented);

    public static int Odour(World w, Creature c)
    {
        int set = Math.Clamp(c.Locals.Ints.GetValueOrDefault(OdourLocal, 1), 1, 3);
        if (set == 3 || c.Area == null) return set;
        var table = w.Resources.TwoDA("vfx_persistent");
        foreach (var o in c.Area.Objects)
            if (o is AreaOfEffect aoe && aoe.AttachedTo == c.Id
                && table.Get(aoe.AoeId, "LABEL").Contains("TROGLODYTE", StringComparison.OrdinalIgnoreCase)) return 3;
        return set;
    }

    static float WindFeet(World w, Creature observer, Creature scented)
    {
        if (observer.Area is not { IsInterior: false, IsUnderground: false } area) return Feet;
        var env = AreaSettings.Of(w, area);
        var wind = new Vector2(env.WindDirection.X, env.WindDirection.Y);
        var toObserver = new Vector2(observer.Position.X - scented.Position.X, observer.Position.Y - scented.Position.Y);
        if (!env.WindScripted || env.WindMagnitude <= 0 || wind.LengthSquared() < 1e-6f || toObserver.LengthSquared() < 1e-6f) return Feet;
        float along = Vector2.Dot(Vector2.Normalize(wind), Vector2.Normalize(toObserver));
        return along >= Along ? UpwindFeet : along <= -Along ? DownwindFeet : Feet;   // the wind carries the scent to the observer
    }
}
