using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 642 item 6 (XPH Control Sound on a creature): while the effect is on it, clients play none of the creature's own
/// noises, its footsteps and its sound set's voice (battle cries, pain, death). Spells' sounds and what scripts play are as before.
/// An effect that shows nothing; removed, dispelled and saved like any other.
/// </summary>
public static class ForkMuteSounds
{
    public const string Mark = "OW_MUTE_SOUNDS|";

    public static Effect Make(World w)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical };
        e.Ints[0] = 0;   // no icon
        e.Strings[3] = Mark;
        return e;
    }

    public static bool Has(Creature c) => c.Effects.Any(e => e.Strings.Length > 3 && e.Strings[3] == Mark);
}
