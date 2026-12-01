namespace OpenWinter.Game;

/// <summary>
/// The host's wish for turn-based combat (a fork addition): the module variable <see cref="Combat.ForkTurnBased.Switch"/>,
/// set on the character selection screen beside the rules choice, off by default. A module that sets the variable itself decides. Like the rules choice
/// (<see cref="ClassicChoice"/>) it goes with saved games and on to the next module of a campaign. It has no effect
/// under the classic rules (<see cref="Combat.ForkTurnBased.Enabled"/>).
/// </summary>
public sealed partial class World
{
    /// <summary>The host's choice for the module being loaded; null leaves the module as it is. Set before <see cref="LoadModule"/>.</summary>
    public bool? TurnBasedChoice;

    /// <summary>The module sets the variable itself, so the host can't choose.</summary>
    public bool TurnBasedFixedByModule { get; private set; }

    /// <summary>The variable is 1 (whether or not the rules allow it to do anything).</summary>
    public bool TurnBasedWanted => Module.Locals.Ints.GetValueOrDefault(Combat.ForkTurnBased.Switch) == 1;

    public void ChooseTurnBased(bool on)
    {
        if (TurnBasedFixedByModule) return;
        TurnBasedChoice = on;
        ApplyTurnBasedChoice();
    }

    void ApplyTurnBasedChoice()
    {
        if (TurnBasedFixedByModule || TurnBasedChoice is not { } on) return;
        const string name = Combat.ForkTurnBased.Switch;
        if (on) Module.Locals.Ints[name] = 1;
        else Module.Locals.Ints.Remove(name);
        Module.Locals.Touch(name);
    }

    /// <summary>Called by <see cref="LoadModule"/> once the module's variables are read, before any of its scripts run.</summary>
    void LoadTurnBasedChoice()
    {
        TurnBasedFixedByModule = Module.Locals.Ints.ContainsKey(Combat.ForkTurnBased.Switch);
        ApplyTurnBasedChoice();
    }
}
