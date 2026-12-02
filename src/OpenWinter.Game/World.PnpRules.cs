namespace OpenWinter.Game;

/// <summary>
/// A part of the tabletop (PnP) rules that can be left out by itself. The numbers are kept in settings, saved games and
/// the module variable: never change one. A new one is a new line here, its use in the code, and a line in the
/// client's options (OptionsView.PnpRules). Numbers 0–31 live in OW_PNP_OFF, 32–63 in OW_PNP_OFF2 (PnpRuleLimit).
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
    /// <summary>Spell ranges by caster level. 32 as on zh-api (19 and 20 went to Environment and Survival).</summary>
    SpellRange = 32,
    CraftXp = 26, CraftCasterLevel = 27, CraftFeat = 28, CraftGold = 29, CraftTime = 30,
}

public sealed partial class World
{
    /// <summary>Module local int: a bit for each <see cref="PnpRule"/> 0–31 left out, for scripts to read.</summary>
    public const string PnpOffVariable = "OW_PNP_OFF";
    /// <summary>Module local int: a bit for each <see cref="PnpRule"/> 32–63 left out (bit 0 is rule 32).</summary>
    public const string PnpOff2Variable = "OW_PNP_OFF2";
    /// <summary>One more than the highest number a <see cref="PnpRule"/> may have.</summary>
    public const int PnpRuleLimit = 64;

    int? _pnpOffChoice, _pnpOff2Choice;

    /// <summary>
    /// The host's choice of what to leave out of rules 0–31 (a bit for each <see cref="PnpRule"/>); null follows the module's variable.
    /// Set before <see cref="LoadModule"/>, or at any time after.
    /// </summary>
    public int? PnpOffChoice
    {
        get => _pnpOffChoice;
        set { _pnpOffChoice = value; ApplyPnpOff(); }
    }

    /// <summary>The same for rules 32–63 (bit 0 is rule 32); null follows the module's variable, which an older save lacks (all on).</summary>
    public int? PnpOff2Choice
    {
        get => _pnpOff2Choice;
        set { _pnpOff2Choice = value; ApplyPnpOff(); }
    }

    /// <summary>What is left out of rules 0–31 (a bit for each <see cref="PnpRule"/>).</summary>
    public int PnpOff => Module.Locals.Ints.GetValueOrDefault(PnpOffVariable);

    /// <summary>What is left out of rules 32–63 (bit 0 is rule 32).</summary>
    public int PnpOff2 => Module.Locals.Ints.GetValueOrDefault(PnpOff2Variable);

    /// <summary>Whether that part of the tabletop rules is played: never under classic rules.</summary>
    public bool Pnp(PnpRule rule) => !ClassicRules && !PnpLeftOut(PnpOff, PnpOff2, rule);

    /// <summary>Whether the two words of bits leave that rule out; a number out of range is never left out.</summary>
    public static bool PnpLeftOut(int off, int off2, PnpRule rule) => (int)rule switch
    {
        >= 0 and < 32 and var n => (off & (1 << n)) != 0,
        >= 32 and < PnpRuleLimit and var n => (off2 & (1 << (n - 32))) != 0,
        _ => false,
    };

    /// <summary>The two words of bits with that rule left out (<paramref name="leftOut"/>) or played.</summary>
    public static (int Off, int Off2) PnpWith(int off, int off2, PnpRule rule, bool leftOut)
    {
        int n = (int)rule;
        if (n is >= 0 and < 32) return (leftOut ? off | 1 << n : off & ~(1 << n), off2);
        if (n is >= 32 and < PnpRuleLimit) return (off, leftOut ? off2 | 1 << (n - 32) : off2 & ~(1 << (n - 32)));
        return (off, off2);
    }

    void ApplyPnpOff()
    {
        Apply(_pnpOffChoice, PnpOffVariable);
        Apply(_pnpOff2Choice, PnpOff2Variable);

        void Apply(int? choice, string name)
        {
            if (choice is not { } off || off == Module.Locals.Ints.GetValueOrDefault(name)) return;
            if (off != 0) Module.Locals.Ints[name] = off;
            else Module.Locals.Ints.Remove(name);
            Module.Locals.Touch(name);
        }
    }
}
