namespace OpenWinter.Game;

/// <summary>The host's choice of forced racial Hit Dice (<see cref="Rules.ForkRacialHitDice"/>); a module that sets the variable itself decides.</summary>
public sealed partial class World
{
    /// <summary>The host's choice for the module being loaded: 0 never, 1 always, 2 under the tabletop rules
    /// (<see cref="Rules.ForkRacialHitDice.TabletopOnly"/>); null leaves the module as it is. Set before <see cref="LoadModule"/>.</summary>
    public int? RacialHitDiceChoice;

    /// <summary>The module sets <see cref="Rules.ForkRacialHitDice.Variable"/> itself.</summary>
    public bool RacialHitDiceFixedByModule { get; private set; }

    public bool RacialHitDiceForced => Rules.ForkRacialHitDice.On(this);

    /// <summary>The value the module has now (0, 1 or 2), for the next module of a campaign.</summary>
    public int RacialHitDiceMode => Module.Locals.Ints.GetValueOrDefault(Rules.ForkRacialHitDice.Variable);

    public void ChooseRacialHitDice(int mode)
    {
        if (RacialHitDiceFixedByModule) return;
        RacialHitDiceChoice = mode;
        ApplyRacialHitDiceChoice();
    }

    void LoadRacialHitDiceChoice()
    {
        RacialHitDiceFixedByModule = Module.Locals.Ints.ContainsKey(Rules.ForkRacialHitDice.Variable);
        ApplyRacialHitDiceChoice();
    }

    void ApplyRacialHitDiceChoice()
    {
        if (RacialHitDiceFixedByModule || RacialHitDiceChoice is not { } mode) return;
        const string name = Rules.ForkRacialHitDice.Variable;
        if (mode != 0) Module.Locals.Ints[name] = mode;
        else Module.Locals.Ints.Remove(name);
        Module.Locals.Touch(name);
    }
}
