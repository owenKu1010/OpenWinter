using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Light a creature gives off itself (a fork addition: a race's glow, a feat, a sigil; Races of Destiny p.53 sigils as a
/// candle). Set by script with <c>OpenWinter.Light(creature, bright feet, shadowy feet, colour, source)</c>: the feet are
/// the PHB p.164 lighting table's two radii (a torch 20 and 40, a candle 0 and 5: the shadowy one is the outer edge),
/// the colour 0xRRGGBB (0 white). Each source holds one light: setting it again replaces it, both feet 0 takes it away,
/// so a script that sets the same light every time it runs adds nothing. Not saved (the script that gives it gives it
/// again after a load). The rules and the client use the farthest-reaching source: at night (tabletop rules) the
/// creature sees out to its light's edge, times its low-light multiple (<see cref="ForkDimSight"/>), and it is seen at
/// the usual range; in the stealth night rules a hider with a light is lit, and an observer has a light for a hider
/// within its edge (times the low-light multiple). The client draws it, or the light of an equipped item if that
/// reaches farther.
/// </summary>
public static class ForkLight
{
    public readonly record struct Glow(int Bright, int Shadowy, int Rgb)
    {
        /// <summary>How far it reaches, in feet: the shadowy edge, or the bright one if that is farther.</summary>
        public int Feet => Math.Max(Bright, Shadowy);
    }

    static readonly ConditionalWeakTable<Creature, Dictionary<string, Glow>> Sources = new();

    /// <summary>Sets, replaces or (both feet 0) takes away this source's light; players see the change. Returns 1.</summary>
    public static int Set(World w, Creature c, int bright, int shadowy, int rgb, string source)
    {
        var all = Sources.GetOrCreateValue(c);
        var before = Of(c);
        bright = Math.Max(0, bright);
        shadowy = Math.Max(0, shadowy);
        if (bright == 0 && shadowy == 0) all.Remove(source ?? "");
        else all[source ?? ""] = new Glow(bright, shadowy, rgb <= 0 ? 0xFFFFFF : rgb & 0xFFFFFF);
        if (Of(c) != before) w.MarkChanged(c);
        return 1;
    }

    /// <summary>The farthest-reaching light the creature gives off itself, if any (brighter first on a tie).</summary>
    public static Glow? Of(Creature c)
    {
        if (!Sources.TryGetValue(c, out var all) || all.Count == 0) return null;
        Glow? best = null;
        foreach (var g in all.Values)
            if (best is not { } b || g.Feet > b.Feet || g.Feet == b.Feet && g.Bright > b.Bright) best = g;
        return best;
    }

    /// <summary>How far, in feet, the creature's own light reaches (0 none).</summary>
    public static int Feet(Creature c) => Of(c)?.Feet ?? 0;
}
