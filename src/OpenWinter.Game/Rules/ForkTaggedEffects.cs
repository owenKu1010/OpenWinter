using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Effects found again by their tag (TagEffect): removing them from one object or from everywhere, and the tag that a
/// healing spell clears (PHB 3.5 spike stones, spike growth: "until healed by a cure spell"; both rule sets).
/// <para>
/// When a healing spell lands on an object (its EventSpellCastAt arrives), every effect on it tagged
/// <see cref="Healable"/> goes. Healing spells: spells.2da rows labelled Cure_*, Heal or Mass_Heal, and the rows of
/// fork_healspells (Spell) a module adds.
/// </para>
/// </summary>
public static class ForkTaggedEffects
{
    /// <summary>Effect tag: a healing spell landing on the object removes the effect.</summary>
    public const string Healable = "OW_HEALABLE";
    public const string HealTable = "fork_healspells";

    /// <summary>Removes the effects with the tag from the object (with their links); creator InvalidId: whoever made them. Returns how many went.</summary>
    public static int Remove(World w, GameObject target, string tag, uint creator = GameObject.InvalidId) =>
        tag.Length == 0 || target.Effects.Count == 0 ? 0
            : w.System<EffectSystem>().RemoveWhere(target, e => e.Tag == tag && (creator == GameObject.InvalidId || e.Creator == creator));

    /// <summary>
    /// Removes every effect with the tag that the creator made from every object, and the creator's areas of effect with
    /// the tag. creator InvalidId: whoever made them. Returns how many effects and areas went.
    /// </summary>
    public static int RemoveEverywhere(World w, uint creator, string tag)
    {
        if (tag.Length == 0) return 0;
        var fx = w.System<EffectSystem>();
        int n = 0;
        foreach (var o in w.AllObjects.ToList()) n += Remove(w, o, tag, creator);
        foreach (var aoe in fx.AreasOfEffect.ToList())
            if (aoe.Tag == tag && (creator == GameObject.InvalidId || aoe.Creator == creator)) { fx.DestroyAreaOfEffect(aoe); n++; }
        return n;
    }

    /// <summary>Whether the spell heals in the sense of "until healed" (see the class summary).</summary>
    public static bool Heals(World w, int spell)
    {
        if (spell < 0) return false;
        string label = w.Resources.TwoDA("spells").Get(spell, "Label") ?? "";
        if (label.StartsWith("Cure_", StringComparison.OrdinalIgnoreCase) || label.Equals("Heal", StringComparison.OrdinalIgnoreCase)
            || label.Equals("Mass_Heal", StringComparison.OrdinalIgnoreCase)) return true;
        var t = w.Resources.TwoDA(HealTable);
        for (int r = 0; r < t.RowCount; r++) if (t.GetInt(r, "Spell", -1) == spell) return true;
        return false;
    }

    /// <summary>A spell's EventSpellCastAt reached the object (SpellSystem.Landed).</summary>
    internal static void Landed(World w, GameObject target, int spell)
    {
        if (target.Effects.Count > 0 && target.Effects.Any(e => e.Tag == Healable) && Heals(w, spell)) Remove(w, target, Healable);
    }
}
