namespace OpenWinter.Game;

/// <summary>
/// A part of the tabletop (PnP) rules that can be left out by itself. The numbers are kept in settings, saved games and
/// the module variable: never change one. A new one is a new line here, its use in the code, and a line in the
/// client's options (OptionsView.PnpRules).
/// </summary>
public enum PnpRule
{
    Tumble = 0, Spellcraft = 1, Vision = 2, FiveFootStep = 3, WaterDependency = 4, Languages = 5, Grapple = 6, Metamagic = 7,
    RaceSpeed = 8, ClassSpeed = 9, ArmourSpeed = 10, DomainSlot = 11, Conversion = 12, AdamantineFists = 13, Swimming = 14, Familiars = 15,
    /// <summary>A finished rest moves the calendar on by the hours it stands for (request 159).</summary>
    RestHours = 16,
    /// <summary>The calendar goes on from one module of a campaign to the next (request 158).</summary>
    CampaignTime = 17,
    Flight = 24,   // 18-23: SpellSwap, Environment, Survival, Aging, Maneuvers, Positioning
    DamageReduction = 25,
    /// <summary>The combat maneuvers (sunder, trip, disarm, bull rush, overrun, charge, total defense, aid another, shield bash, repair) and what goes with them; grapple is <see cref="Grapple"/>.</summary>
    Maneuvers = 22,
    /// <summary>Flanking by position and cover. Kept for them: nothing reads it yet.</summary>
    Positioning = 23,
    Aging = 21,   // 18–25 are shared out between the new-system lines; crafting takes 26–30
    /// <summary>The planes have their traits (G8). 18 is SpellSwap on zh; the master line gave this 31.</summary>
    PlaneTraits = 31,
    SpellSwap = 18,
    /// <summary>Terrain and weather: difficult ground, gravity, cold and heat, sun, cold water, dust and altitude.</summary>
    Environment = 19,
    /// <summary>Hunger, thirst and fatigue.</summary>
    Survival = 20,
    /// <summary>Spell ranges: close, medium and long reach by the caster's level (interface 137). Chosen unused number: the master line's 32 does not fit the 31-bit mask.</summary>
    SpellRange = 30,
}

public sealed partial class World
{
    /// <summary>Module local int: a bit for each <see cref="PnpRule"/> left out, for scripts to read.</summary>
    public const string PnpOffVariable = "OW_PNP_OFF";

    int? _pnpOffChoice;

    /// <summary>
    /// The host's choice of what to leave out (a bit for each <see cref="PnpRule"/>); null follows the module's variable.
    /// Set before <see cref="LoadModule"/>, or at any time after.
    /// </summary>
    public int? PnpOffChoice
    {
        get => _pnpOffChoice;
        set { _pnpOffChoice = value; ApplyPnpOff(); }
    }

    /// <summary>What is left out (a bit for each <see cref="PnpRule"/>).</summary>
    public int PnpOff => Module.Locals.Ints.GetValueOrDefault(PnpOffVariable);

    /// <summary>Whether that part of the tabletop rules is played: never under classic rules.</summary>
    public bool Pnp(PnpRule rule) => !ClassicRules && (PnpOff & (1 << (int)rule)) == 0;

    void ApplyPnpOff()
    {
        if (_pnpOffChoice is not { } off || off == PnpOff) return;
        if (off != 0) Module.Locals.Ints[PnpOffVariable] = off;
        else Module.Locals.Ints.Remove(PnpOffVariable);
        Module.Locals.Touch(PnpOffVariable);
    }
}
