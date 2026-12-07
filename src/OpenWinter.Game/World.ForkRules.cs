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
        LoadSystemChoices();
        ApplyRulesChoice();
        ApplyPnpOff();
        LoadPrcSwitchChoices();
        ApplyBookChoices();
        LoadRacialHitDiceChoice();
    }
}
