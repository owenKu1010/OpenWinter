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
    SpellSwap = 18,
    Flight = 24,   // 19-23 are taken on other lines (PlaneTraits, ...)
    /// <summary>
    /// Unlike the others, a bit SET here turns it ON (it is off by default, so saved settings and modules without the bit have no weather): every open-sky
    /// area without a wind of its own gets one that changes through the day (<see cref="Rules.ForkWind"/>).
    /// </summary>
    Wind = 25,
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

    /// <summary>Whether the optional wind (<see cref="PnpRule.Wind"/>, off unless asked for) blows in every open-sky area: never under classic rules.</summary>
    public bool RandomWind => !ClassicRules && (PnpOff & (1 << (int)PnpRule.Wind)) != 0;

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
