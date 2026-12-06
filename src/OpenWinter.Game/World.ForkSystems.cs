using OpenWinter.Game.Rules;

namespace OpenWinter.Game;

/// <summary>The host's choice of PRC8's or the new version of each replaced system (<see cref="ForkSystems"/>, request 285).</summary>
public sealed partial class World
{
    /// <summary>The host's choices for the module being loaded (true: the new version); a system not named is left as the
    /// module has it. Set before <see cref="LoadModule"/>.</summary>
    public readonly Dictionary<string, bool> SystemChoices = new(StringComparer.OrdinalIgnoreCase);

    readonly HashSet<string> _systemsFixed = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The versions a character recorded, standing in for the game's while its levels are checked again.</summary>
    internal Dictionary<string, bool>? SystemReplay;

    /// <summary>The module (or the saved game) sets the system's variable itself.</summary>
    public bool SystemFixedByModule(string code) => _systemsFixed.Contains(code);

    /// <summary>A character has entered: the choices stay as they are.</summary>
    public bool SystemsLocked => Module.Locals.Ints.GetValueOrDefault(ForkSystems.LockedVariable) != 0;

    /// <summary>The new version is chosen (whether or not the rules allow it to be played: <see cref="ForkSystems.On"/>).</summary>
    public bool SystemWanted(string code) => Module.Locals.Ints.GetValueOrDefault(ForkSystems.Variable(code)) switch
    {
        ForkSystems.New => true,
        ForkSystems.Prc => false,
        _ => ForkSystems.Find(this, code)?.DefaultNew ?? false,
    };

    public void ChooseSystem(string code, bool newVersion)
    {
        if (SystemFixedByModule(code) || SystemsLocked) return;
        SystemChoices[code] = newVersion;
        ApplySystemChoice(code, newVersion);
    }

    void ApplySystemChoice(string code, bool newVersion)
    {
        string name = ForkSystems.Variable(code);
        Module.Locals.Ints[name] = newVersion ? ForkSystems.New : ForkSystems.Prc;
        Module.Locals.Touch(name);
    }

    /// <summary>Part of <see cref="LoadModule"/>'s rules choice.</summary>
    void LoadSystemChoices()
    {
        _systemsFixed.Clear();
        foreach (var s in ForkSystems.All(this))
            if (Module.Locals.Ints.ContainsKey(ForkSystems.Variable(s.Code))) _systemsFixed.Add(s.Code);
        foreach (var (code, newVersion) in SystemChoices)
            if (!SystemFixedByModule(code)) ApplySystemChoice(code, newVersion);
    }

    /// <summary>As a character enters: writes every system's version down (a later default can't move it) and closes the choice.</summary>
    internal void LockSystems()
    {
        if (SystemsLocked) return;
        foreach (var s in ForkSystems.All(this))
            if (!Module.Locals.Ints.ContainsKey(ForkSystems.Variable(s.Code))) ApplySystemChoice(s.Code, s.DefaultNew);
        Module.Locals.Ints[ForkSystems.LockedVariable] = 1;
        Module.Locals.Touch(ForkSystems.LockedVariable);
    }

    /// <summary>What the next module of a campaign is given: this game's versions; one this module fixed isn't passed on.</summary>
    internal void CarrySystems(World next)
    {
        foreach (var s in ForkSystems.All(this))
            if (!SystemFixedByModule(s.Code)) next.SystemChoices[s.Code] = SystemWanted(s.Code);
            else if (SystemChoices.TryGetValue(s.Code, out bool chosen)) next.SystemChoices[s.Code] = chosen;
    }

    // Incarnum had its switch before the other systems; the names stay for those that use them.
    public bool? IncarnumChoice
    {
        get => SystemChoices.TryGetValue(ForkSystems.Incarnum, out bool v) ? v : null;
        set
        {
            if (value is { } v) SystemChoices[ForkSystems.Incarnum] = v;
            else SystemChoices.Remove(ForkSystems.Incarnum);
        }
    }

    public bool IncarnumFixedByModule => SystemFixedByModule(ForkSystems.Incarnum);

    public bool IncarnumWanted => SystemWanted(ForkSystems.Incarnum);

    public void ChooseIncarnum(bool engine) => ChooseSystem(ForkSystems.Incarnum, engine);
}
