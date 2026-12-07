using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Lowered damage reduction (request 677 B; the Complete Arcane's baleful utterance family): an effect tagged "OW_LOWERDR:n" takes n off every
/// damage reduction the creature has, whatever overcomes it. They don't add up (the largest counts); putting a new one on starts the time again.
/// </summary>
public static class ForkLowerReduction
{
    public const string Tag = "OW_LOWERDR";

    public static int Of(Creature c)
    {
        int best = 0;
        foreach (var e in c.Effects)
            if (e.Tag.StartsWith(Tag + ":", StringComparison.Ordinal) && int.TryParse(e.Tag[(Tag.Length + 1)..], out int n)) best = Math.Max(best, n);
        return best;
    }

    /// <summary>Puts it on for <paramref name="seconds"/>, in place of the one already there.</summary>
    public static void Apply(World w, Creature target, uint creator, int amount, float seconds)
    {
        var k = EffectConstants.Of(w);
        var effects = w.System<EffectSystem>();
        effects.RemoveWhere(target, e => e.Tag.StartsWith(Tag + ":", StringComparison.Ordinal));
        effects.Apply(new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Magical, Creator = creator, SpellId = -1, Tag = Tag + ":" + amount }, k.Temporary, target, seconds);
    }
}
