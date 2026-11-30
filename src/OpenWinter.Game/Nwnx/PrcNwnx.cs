using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Nwnx;

/// <summary>
/// PRC8 and NWNX. prc_onmodload sets a module switch when NWNX answers, and PRC then gives up part of its ordinary
/// way of changing abilities (the creature skin) for the prcx_* scripts, which come in a hak of their own. Without
/// that hak those changes are lost and marked on the character as done, so the load script is told there is no NWNX.
/// </summary>
public static class PrcNwnx
{
    public const string LoadScript = "prc_onmodload", Shim = "prcx_mod_ability", Switch = "PRC_NWNXEE_ENABLED";

    /// <summary>Whether NWNXGetIsAvailable answers no to this script.</summary>
    public static bool HiddenFrom(ScriptHost host, string script) =>
        script.Equals(LoadScript, StringComparison.OrdinalIgnoreCase) && !host.Exists(Shim);

    /// <summary>Loading a saved game doesn't run the load script again: a switch saved on without the shims goes off.</summary>
    public static void AfterLoad(World w)
    {
        if (w.Scripts is { } host && host.Exists(LoadScript) && !host.Exists(Shim)) w.Module.Locals.Ints.Remove(Switch);
    }
}
