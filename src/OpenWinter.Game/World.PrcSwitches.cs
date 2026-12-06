using OpenWinter.Game.Rules;

namespace OpenWinter.Game;

/// <summary>
/// The host's values for PRC8's module switches (<see cref="PrcSwitchCatalog"/>; F8, 2026-12-06). PRC scripts read a
/// switch as <c>GetLocalInt(GetModule(), name)</c>; the host's value is written to that variable each time a module
/// loads (a new game, the next module of a campaign, a saved game), so the scripts read it as if the module had set it.
/// Who decides, first to last:
/// <list type="number">
/// <item>the module, with <c>OW_PRCSWITCH_KEEP_&lt;name&gt;</c> = 1, or by setting the variable in its own module.ifo;</item>
/// <item>the host (these choices);</item>
/// <item>under the tabletop rules, fork_prcsw_pnp.2da's book value (<see cref="ForkPrcSwitches"/>);</item>
/// <item>whatever PRC's scripts set at load, else 0.</item>
/// </list>
/// A switch the host leaves at its default isn't written at all. A value changed later in the game (PRC's own options
/// conversation) lasts until the next load, when the host's value is written again.
/// </summary>
public sealed partial class World
{
    /// <summary>Module local string: the switches the host's values were written to, ';'-separated.</summary>
    public const string PrcSwitchHostVariable = "OW_PRCSW_HOST";
    /// <summary>Module local string: the switches the module's own file set, ';'-separated (kept for saved games, which can't tell them apart any more).</summary>
    public const string PrcSwitchFixedVariable = "OW_PRCSW_FIXED";

    /// <summary>The host's values (switch name → value); a switch not named is left to the module. Set before <see cref="LoadModule"/>, or at any time after.</summary>
    public readonly Dictionary<string, int> PrcSwitchChoices = new(StringComparer.Ordinal);

    readonly HashSet<string> _prcSwitchFixed = new(StringComparer.Ordinal);

    /// <summary>The module decides that switch itself: its own file set it, or it asks to keep its value.</summary>
    public bool PrcSwitchFixedByModule(string name) =>
        _prcSwitchFixed.Contains(name) || Module.Locals.Ints.GetValueOrDefault(ForkPrcSwitches.KeepPrefix + name) != 0;

    /// <summary>Whether the host's value was written to that switch (it then stands over fork_prcsw_pnp's book value).</summary>
    public bool PrcSwitchByHost(string name) => Names(Module.Locals.Strings.GetValueOrDefault(PrcSwitchHostVariable)).Contains(name);

    /// <summary>Replaces the host's values and writes them at once (the options were changed during a game).</summary>
    public void ChoosePrcSwitches(IReadOnlyDictionary<string, int> values)
    {
        PrcSwitchChoices.Clear();
        foreach (var (k, v) in values) PrcSwitchChoices[k] = v;
        ApplyPrcSwitchChoices();
    }

    static HashSet<string> Names(string? list) => new((list ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

    /// <summary>Part of <see cref="LoadModule"/>'s rules choice: notes what the module's file sets, then writes the host's values.</summary>
    void LoadPrcSwitchChoices()
    {
        _prcSwitchFixed.Clear();
        var locals = Module.Locals;
        if (locals.Strings.TryGetValue(PrcSwitchFixedVariable, out var saved))
            _prcSwitchFixed.UnionWith(Names(saved));                 // a saved game: what the module's file had set
        else
        {
            var written = Names(locals.Strings.GetValueOrDefault(PrcSwitchHostVariable));
            foreach (var name in locals.Ints.Keys)
                if (PrcSwitchCatalog.Find(name) != null && !written.Contains(name)) _prcSwitchFixed.Add(name);
            locals.Strings[PrcSwitchFixedVariable] = string.Join(";", _prcSwitchFixed.OrderBy(x => x, StringComparer.Ordinal));
            locals.Touch(PrcSwitchFixedVariable);
        }
        ApplyPrcSwitchChoices();
    }

    void ApplyPrcSwitchChoices()
    {
        var locals = Module.Locals;
        var before = Names(locals.Strings.GetValueOrDefault(PrcSwitchHostVariable));
        var now = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, value) in PrcSwitchChoices)
        {
            if (PrcSwitchFixedByModule(name)) continue;
            Set(name, value);
            now.Add(name);
        }
        // A switch the host no longer sets goes back to its default (PRC's own load-time value where it has one).
        foreach (var name in before)
            if (!now.Contains(name) && !PrcSwitchFixedByModule(name)) Set(name, PrcSwitchCatalog.Find(name)?.Default ?? 0);
        // PRC's module load sets the epic spell switches a moment later unless told not to: then all of them are written.
        if (now.Any(PrcSwitchCatalog.EpicDefaults.ContainsKey) && !PrcSwitchFixedByModule(PrcSwitchCatalog.EpicIgnoreDefaults))
        {
            Set(PrcSwitchCatalog.EpicIgnoreDefaults, 1);
            foreach (var (name, value) in PrcSwitchCatalog.EpicDefaults)
                if (!now.Contains(name) && !PrcSwitchFixedByModule(name)) Set(name, value);
            now.Add(PrcSwitchCatalog.EpicIgnoreDefaults);
        }
        string list = string.Join(";", now.OrderBy(x => x, StringComparer.Ordinal));
        if (list.Length > 0) locals.Strings[PrcSwitchHostVariable] = list;
        else locals.Strings.Remove(PrcSwitchHostVariable);
        locals.Touch(PrcSwitchHostVariable);

        void Set(string name, int value)
        {
            if (value != 0) locals.Ints[name] = value;
            else locals.Ints.Remove(name);
            locals.Touch(name);
        }
    }
}
