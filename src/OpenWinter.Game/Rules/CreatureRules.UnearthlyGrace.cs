using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A gloura's Unearthly Grace (a PRC feat): her Charisma bonus as deflection on her armour class and on every save.
/// PRC's script gives it as an effect that ends after 9999 seconds and doesn't follow Charisma, so the engine works it
/// out and leaves that effect (race_gloura's spell) out. Deflection doesn't stack. The same under both rules.
/// </summary>
public static partial class CreatureRules
{
    const int FeatUnearthlyGrace = 4593, SpellUnearthlyGrace = 19015;

    static bool HasUnearthlyGrace(World w, Creature c) => HasFeat(w, c, FeatUnearthlyGrace, ignoreUses: true)
        && w.Resources.TwoDA("feat").Get(FeatUnearthlyGrace, "Label").Equals("Unearthly_Grace", StringComparison.OrdinalIgnoreCase);

    static int UnearthlyGrace(World w, Creature c) => HasUnearthlyGrace(w, c) ? Math.Max(0, AbilityModifier(w, c, NwRules.AbilityCha)) : 0;
}
