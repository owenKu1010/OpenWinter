namespace OpenWinter.Game;

/// <summary>
/// The choice between the tabletop (PnP, the default) and classic rules: the module variable
/// <see cref="Skills.SkillSystem.ClassicRulesVariable"/>, which the host sets on the character selection screen.
/// A module that sets the variable itself decides. The choice goes with saved games (module variables are saved)
/// and on to the next module of a campaign.
/// </summary>
public sealed partial class World
{
    /// <summary>The host's choice for the module being loaded (true: classic); null leaves the module as it is. Set before <see cref="LoadModule"/>.</summary>
    public bool? ClassicChoice;

    /// <summary>The module sets the variable itself, so the host can't choose.</summary>
    public bool RulesFixedByModule { get; private set; }

    public bool ClassicRules => Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0;

    /// <summary>The host's choice of incarnum for the module being loaded (true: the engine's, false: PRC8's); null leaves
    /// the module as it is. Set before <see cref="LoadModule"/>; a module that sets <see cref="Rules.ForkIncarnum.Switch"/> decides.</summary>
    public bool? IncarnumChoice;

    /// <summary>The module sets the incarnum variable itself.</summary>
    public bool IncarnumFixedByModule { get; private set; }

    /// <summary>The incarnum variable is 1 (whether or not the rules allow it to do anything).</summary>
    public bool IncarnumWanted => Module.Locals.Ints.GetValueOrDefault(Rules.ForkIncarnum.Switch) == 1;

    public void ChooseIncarnum(bool engine)
    {
        if (IncarnumFixedByModule) return;
        IncarnumChoice = engine;
        ApplyIncarnumChoice();
    }

    void ApplyIncarnumChoice()
    {
        if (IncarnumFixedByModule || IncarnumChoice is not { } engine) return;
        const string name = Rules.ForkIncarnum.Switch;
        if (engine) Module.Locals.Ints[name] = 1;
        else Module.Locals.Ints.Remove(name);
        Module.Locals.Touch(name);
    }

    public void ChooseRules(bool classic)
    {
        if (RulesFixedByModule) return;
        ClassicChoice = classic;
        ApplyRulesChoice();
    }

    void ApplyRulesChoice()
    {
        if (RulesFixedByModule || ClassicChoice is not { } classic) return;
        const string name = Skills.SkillSystem.ClassicRulesVariable;
        if (classic) Module.Locals.Ints[name] = 1;
        else Module.Locals.Ints.Remove(name);
        Module.Locals.Touch(name);
    }

    /// <summary>Called by <see cref="LoadModule"/> once the module's variables are read, before any of its scripts run.</summary>
    void LoadRulesChoice()
    {
        RulesFixedByModule = Module.Locals.Ints.ContainsKey(Skills.SkillSystem.ClassicRulesVariable);
        IncarnumFixedByModule = Module.Locals.Ints.ContainsKey(Rules.ForkIncarnum.Switch);
        ApplyIncarnumChoice();
        ApplyRulesChoice();
        ApplyPnpOff();
    }
}
