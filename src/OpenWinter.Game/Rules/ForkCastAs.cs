using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 259: a script casts a spell for a creature once, as a copy (reality revision copying a power, a wish copying a
/// spell): no slot, no power points, nothing known, no casting time. It goes off at once, outside the action queue,
/// at the caster level given. Its save DC is the caster's own: 10 + the level (given, else the spell's level in the class
/// given, else innate) + the class's casting ability (Charisma with no class).
/// </summary>
public static class ForkCastAs
{
    /// <summary>Starts the copy. False: no spell, or nothing to aim at.</summary>
    public static bool Cast(World w, GameObject caster, int spell, GameObject? target, Location at, int casterLevel,
        int cls = NwRules.ClassInvalid, int spellLevel = -1, int dc = -1, float seconds = 0f)
    {
        if (spell < 0 || caster.IsDestroyed || SpellTable.Get(w, spell, "ImpactScript").Length == 0 && PowerScript(w, spell) == null) return false;
        if (target == null && w.Get(at.Area) == null) return false;
        var action = new CastSpellAction
        {
            Spell = spell, Cheat = true, Instant = true, Copy = true,
            CopyClass = cls < 0 ? NwRules.ClassInvalid : cls, CopyLevel = Math.Min(9, spellLevel),
            CasterLevel = Math.Max(1, casterLevel),
            SaveDc = dc > 0 ? dc : -1,
        };
        if (seconds > 0f) Capped(w).Add((caster.Id, spell, seconds, w.RuleTime + CapWindow));
        if (target != null) action.Target = target.Id; else action.TargetLocation = at;
        if (caster is Creature c) CastSpellAction.RunAtOnce(w, c, action);
        else caster.Actions.Add(action);
        return true;
    }

    /// <summary>
    /// Request 722: the script fork_powers.2da gives a power, which a copy runs instead of spells.2da's ImpactScript (our earlier
    /// powers keep their work there); null for anything else, and under the classic rules.
    /// </summary>
    public static string? PowerScript(World w, int spell)
    {
        if (ForkMetaMagic.Classic(w)) return null;
        var powers = w.Resources.TwoDA("fork_powers");
        for (int row = 0; row < powers.RowCount; row++)
            if (powers.GetInt(row, "Spell", -1) == spell)
                return powers.Get(row, "Script") is { Length: > 0 } s && s != "****" ? s : null;
        return null;
    }

    /// <summary>How long after the call the caps below still catch effects of the copy (a copy may wait a few steps to go off).</summary>
    const double CapWindow = 3;

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, List<(uint Caster, int Spell, float Seconds, double Until)>> Caps = new();

    static List<(uint Caster, int Spell, float Seconds, double Until)> Capped(World w) => Caps.GetOrCreateValue(w);

    /// <summary>Cuts short what the creature's spell leaves, if it goes off within the next few seconds (request 733: a spell-like ability of a few rounds).</summary>
    public static void CapNext(World w, uint caster, int spell, float seconds) => Capped(w).Add((caster, spell, seconds, w.RuleTime + CapWindow));

    /// <summary>
    /// The longest a temporary effect a copy made may last (request 456 item 27), or a negative number when no copy is capping
    /// it: the effect is the spell's own (<paramref name="spell"/>) and its caster is the one a copy was cast for within the
    /// last few seconds. The spell's own script still picks the duration; the cap only cuts it short.
    /// </summary>
    public static float Cap(World w, uint caster, int spell)
    {
        if (!Caps.TryGetValue(w, out var list) || list.Count == 0) return -1f;
        list.RemoveAll(c => c.Until < w.RuleTime);
        float best = -1f;
        foreach (var c in list)
            if (c.Caster == caster && c.Spell == spell && (best < 0f || c.Seconds < best)) best = c.Seconds;
        return best;
    }
}
