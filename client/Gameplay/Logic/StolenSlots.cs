namespace OpenWinter.Client.Gameplay;

/// <summary>A spellthief's stolen spell held now: the server's sub for that one theft, the spell, its level and whether it's spell-like.</summary>
public readonly record struct HeldStolen(int Spell, int Sub, int Level, bool Sla);

/// <summary>
/// Action bar slots for stolen spells. The server's sub names one theft and dies with it, so the bar keeps
/// <see cref="BySpell"/> + spell number instead and looks up the theft held now when the slot is used: the slot
/// works again whenever the same spell is stolen. The sub never reaches the server in this form.
/// </summary>
public static class StolenSlots
{
    public const int BySpell = 0x38000000;
    public static int Sub(int spell) => BySpell + spell;
    public static bool Is(int sub) => sub >= BySpell && sub < BySpell + 0x01000000;
    public static int Spell(int sub) => sub - BySpell;

    /// <summary>The held theft of this spell to cast (a real spell before a spell-like ability), or null.</summary>
    public static HeldStolen? Pick(IEnumerable<HeldStolen> held, int spell) =>
        held.Where(x => x.Spell == spell).OrderBy(x => x.Sla).Select(x => (HeldStolen?)x).FirstOrDefault();
}
