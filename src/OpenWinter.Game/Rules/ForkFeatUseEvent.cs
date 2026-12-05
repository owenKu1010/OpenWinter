using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 326 (Dazing power: the target wakes as it tries a standard action), both rule sets. When a creature tries
/// to use an active feat (a player's click or a script's ActionUseFeat that gets past the feat's own checks: owned,
/// uses left; toggled modes such as Power Attack are not uses), the scripts named by its local string
/// OW_ON_FEAT_SCRIPT and by the module's (several split by ';') run with it as OBJECT_SELF. While they run its local
/// ints tell: OW_FEAT_USED the feat, OW_FEAT_SUBFEAT the sub-feat, OW_FEAT_ACTION the action it takes (1 standard,
/// 2 move, 3 swift, 4 immediate, 5 free, 6 full-round), OW_FEAT_SPELL the spell it casts (feat.2da SPELLID, -1 none);
/// its local object OW_FEAT_TARGET the target. With its local int OW_ON_FEAT_ONCE = 1 its own script and that flag
/// are cleared after it runs. It is the attempt that counts: the feat may still be refused afterwards.
/// </summary>
public static class ForkFeatUseEvent
{
    public const string ScriptLocal = "OW_ON_FEAT_SCRIPT", OnceLocal = "OW_ON_FEAT_ONCE";
    public const string FeatLocal = "OW_FEAT_USED", SubFeatLocal = "OW_FEAT_SUBFEAT", ActionLocal = "OW_FEAT_ACTION",
        SpellLocal = "OW_FEAT_SPELL", TargetLocal = "OW_FEAT_TARGET";

    /// <param name="cost">The action it takes (TurnEconomy); 0 counts as a standard action.</param>
    public static void Fire(World w, Creature c, int feat, int sub, uint target, int cost)
    {
        if (w.Scripts is not { } scripts) return;
        var names = new List<string>();
        void Add(string? list)
        {
            if (string.IsNullOrEmpty(list)) return;
            foreach (var n in list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (!names.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n);
        }
        Add(c.Locals.Strings.GetValueOrDefault(ScriptLocal));
        Add(w.Module.Locals.Strings.GetValueOrDefault(ScriptLocal));
        if (names.Count == 0) return;
        if (c.Locals.Ints.GetValueOrDefault(OnceLocal) == 1)
        {
            c.Locals.Strings.Remove(ScriptLocal);
            c.Locals.Ints.Remove(OnceLocal);
        }
        int spell = sub > 0 && w.Resources.TwoDA("feat").GetInt(feat, "SPELLID", -1) >= 0 ? sub : w.Resources.TwoDA("feat").GetInt(feat, "SPELLID", -1);
        c.Locals.Ints[FeatLocal] = feat;
        c.Locals.Ints[SubFeatLocal] = sub;
        c.Locals.Ints[ActionLocal] = cost == TurnEconomy.None ? TurnEconomy.Standard : cost;
        c.Locals.Ints[SpellLocal] = spell;
        c.Locals.Objects[TargetLocal] = target;
        foreach (var name in names) scripts.Run(name, c.Id);
    }
}
