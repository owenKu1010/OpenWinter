namespace OpenWinter.Game;

/// <summary>
/// A part of the tabletop (PnP) rules that can be left out by itself. The numbers are kept in settings, saved games and
/// the module variable: never change one. A new one is a new line here, its use in the code, and a line in the
/// client's options (OptionsView.PnpRules). Numbers 0–31 live in OW_PNP_OFF, 32–63 in OW_PNP_OFF2, 64–95 in OW_PNP_OFF3 (PnpRuleLimit).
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
    /// <summary>Flanking by position and cover (PHB ch. 8): the attackers' places decide flanking (the original goes by whom the target attacks), and walls, low obstacles, creatures in the way and trenches or mounds give cover (+4 armour class, no attack of opportunity against it).</summary>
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
    // 33 on: single pieces of a part above (see World.PnpParent). Each is played only while its part is.
    /// <summary>Of <see cref="Environment"/>.</summary>
    DifficultTerrain = 33, Gravity = 34, ColdAndHeat = 35, Sunlight = 36, ColdWater = 37, DustStorms = 38, Altitude = 39,
    /// <summary>Of <see cref="Survival"/>.</summary>
    HungerAndThirst = 40, Fatigue = 41,
    /// <summary>Of <see cref="PlaneTraits"/>; time, morphic traits and a layer's gravity stay with the whole.</summary>
    PlaneAlignment = 42, PlaneEnergy = 43, PlaneMagic = 44, PlaneHazards = 45, PlaneEncounters = 46,
    /// <summary>Of <see cref="Maneuvers"/>.</summary>
    Sunder = 47, Trip = 48, Disarm = 49, BullRushAndOverrun = 50, Charge = 51, FightingDefensively = 52, AidAnother = 53, ShieldBash = 54, Feint = 55,
    /// <summary>
    /// A caster needs a spell component pouch, or a divine one a holy symbol, for unpriced components (request 331).
    /// Played unless left out (request 444: it used to be opt-in, so a save that chose it now has it left out and one that never did has it on).
    /// </summary>
    ComponentPouch = 56,
    /// <summary>Of <see cref="Languages"/>: the fork's own language effects (request 349: war cries, parley, kinship in trade, guessing).</summary>
    LanguageExtras = 57,
    /// <summary>A player of any race may climb rock faces by the Climb skill, and falls on a failed check (<see cref="Rules.ForkClimb"/>). F8, 58: free on zh when written; check before merging.</summary>
    Climb = 58,
    /// <summary>A form that makes the creature larger ruins the plain armor and clothes it wears (fork_form Gear ruin_if_bigger; request 365). 58 is Climb elsewhere.</summary>
    FormGearRuin = 59,
    /// <summary>Not a book rule (W011): a player's carrying capacity counts a share of each henchman's (<see cref="Rules.ForkPartyCarry"/>). Off unless chosen.</summary>
    PartyCarry = 60,
    /// <summary>
    /// A player with the Leadership feat may bring a cohort and followers by the leadership table (<see cref="Rules.ForkLeadership"/>; request 434).
    /// Off unless chosen: its bit in <see cref="World.PnpOff2Variable"/> is set to play it (<see cref="World.PnpOptIn"/>).
    /// </summary>
    PartyLeadership = 61,
    /// <summary>
    /// The fast of the kobold's Dragon Rite and Greater Dragon Rite shrinks from 9 days (3 in a warm place) to 1 game hour (<see cref="Rules.ForkKoboldRite"/>; request 436).
    /// Off unless chosen: its bit in <see cref="World.PnpOff2Variable"/> is set to play it (<see cref="World.PnpOptIn"/>). 62: 60 and 61 are PartyCarry and PartyLeadership on other lines.
    /// </summary>
    KoboldRiteFast = 62,
    /// <summary>A class held to the druid's armour loses its divine spells and nature powers in metal armour and for 24 hours after (<see cref="Combat.ForkStack.ArmourForbidden"/>). F8, 63 (60 is PartyCarry, 61 PartyLeadership, 62 KoboldRiteFast on zh): 59 is FormGearRuin on zh-api; check before merging.</summary>
    DruidArmour = 63,
    /// <summary>
    /// A module's legendary locations (fork_legendloc.2da, area or trigger string OW_LEGEND_LOC) give their rewards (<see cref="Rules.ForkLegendLoc"/>; request 439). On unless left out.
    /// 64: the first number in OW_PNP_OFF3 (63 is DruidArmour, F8, on zh).
    /// </summary>
    LegendLocations = 64,
    /// <summary>Not a book rule: henchmen, cohorts, familiars and summons no longer thin out a player's kill experience (the original divides it by players + associates/4). Off unless chosen. 65: the second number in OW_PNP_OFF3 (64 is LegendLocations).</summary>
    PartyXpFull = 65,
    /// <summary>Putting on and taking off body armour takes the PHB's time (Table 7-6; <see cref="Rules.ForkDonning"/>; request 579). Off unless chosen (it turns every armour change a player makes into minutes, and tests and scripts that change armour would all wait); off: at once, in and out of combat, with no penalty. 66: the third number in OW_PNP_OFF3.</summary>
    ArmourDonning = 66,
    /// <summary>Crafting a mundane item without the right tools costs 2 on the check, and masterwork tools give 2 (PHB p.70; request 619). On unless left out; 66 is ArmourDonning on another line.</summary>
    CraftTools = 67,
    /// <summary>A temple NPC identifies relics for 110 gp (an optional service, off unless chosen).</summary>
    TempleRelicIdentify = 68,
    /// <summary>Massive damage (PHB p.145; <see cref="Rules.ForkMassiveDamage"/>; request 642): 50 damage at once, Fortitude DC 15 or die. Off unless chosen (it changes who survives every big hit). 69: the sixth number in OW_PNP_OFF3.</summary>
    MassiveDamage = 69,
    /// <summary>A base class whose alignment the creature no longer has loses what the PHB says it loses (<see cref="Rules.ForkFallen.OutOfAlignment"/>). Off unless chosen: it takes powers from characters already made.</summary>
    ExClassAlignment = 70,
    /// <summary>Not a book rule (request 701): a player character bound to come back waits only fork_rebirth's PCShortHours (<see cref="Rules.ForkRebirth"/>). Off unless chosen. 71: 70 is ExClassAlignment on other lines.</summary>
    PlayerQuickRebirth = 71,
    /// <summary>
    /// Of the epic spells of one's own and the book's added ones (<see cref="Rules.ForkEpicDesign"/>): those the game can only act out
    /// in part, with stand-ins, may be developed and cast. On unless left out. 72: 71 is PlayerQuickRebirth.
    /// </summary>
    EpicCompromise = 72,
    /// <summary>
    /// Invisibility and Improved Invisibility by the book (<see cref="Rules.ForkInvisibility"/>): invisibility gives 50%
    /// concealment, improved invisibility lasts one round a level and does not end when the creature attacks. On unless
    /// left out; left out (or under the classic rules) they are the original NWN spells. 73: the tenth number in OW_PNP_OFF3.
    /// </summary>
    Invisibility = 73,
}

public sealed partial class World
{
    /// <summary>Module local int: a bit for each <see cref="PnpRule"/> 0–31 left out, for scripts to read.</summary>
    public const string PnpOffVariable = "OW_PNP_OFF";
    /// <summary>Module local int: a bit for each <see cref="PnpRule"/> 32–63 left out (bit 0 is rule 32).</summary>
    public const string PnpOff2Variable = "OW_PNP_OFF2";
    /// <summary>Module local int: a bit for each <see cref="PnpRule"/> 64–95 left out (bit 0 is rule 64).</summary>
    public const string PnpOff3Variable = "OW_PNP_OFF3";
    /// <summary>One more than the highest number a <see cref="PnpRule"/> may have.</summary>
    public const int PnpRuleLimit = 96;

    int? _pnpOffChoice, _pnpOff2Choice, _pnpOff3Choice;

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

    /// <summary>The same for rules 64–95 (bit 0 is rule 64); null follows the module's variable, which an older save lacks (all on).</summary>
    public int? PnpOff3Choice
    {
        get => _pnpOff3Choice;
        set { _pnpOff3Choice = value; ApplyPnpOff(); }
    }

    /// <summary>What is left out of rules 0–31 (a bit for each <see cref="PnpRule"/>).</summary>
    public int PnpOff => Module.Locals.Ints.GetValueOrDefault(PnpOffVariable);

    /// <summary>What is left out of rules 32–63 (bit 0 is rule 32).</summary>
    public int PnpOff2 => Module.Locals.Ints.GetValueOrDefault(PnpOff2Variable);

    /// <summary>What is left out of rules 64–95 (bit 0 is rule 64).</summary>
    public int PnpOff3 => Module.Locals.Ints.GetValueOrDefault(PnpOff3Variable);

    /// <summary>Whether that part of the tabletop rules is played: never under classic rules, nor while the part it belongs to is left out.</summary>
    public bool Pnp(PnpRule rule) => !ClassicRules && !PnpLeftOut(PnpOff, PnpOff2, rule, PnpOff3)
        && (PnpParent(rule) is not { } whole || !PnpLeftOut(PnpOff, PnpOff2, whole, PnpOff3));

    /// <summary>The part a single piece belongs to; null for a part by itself.</summary>
    public static PnpRule? PnpParent(PnpRule rule) => rule switch
    {
        >= PnpRule.DifficultTerrain and <= PnpRule.Altitude => PnpRule.Environment,
        PnpRule.HungerAndThirst or PnpRule.Fatigue => PnpRule.Survival,
        >= PnpRule.PlaneAlignment and <= PnpRule.PlaneEncounters => PnpRule.PlaneTraits,
        >= PnpRule.Sunder and <= PnpRule.Feint => PnpRule.Maneuvers,
        PnpRule.LanguageExtras => PnpRule.Languages,
        _ => null,
    };

    /// <summary>
    /// A rule that is left out unless chosen: its bit says it is played, the other way round from the rest, so that a
    /// module or a save that never heard of it leaves it out.
    /// </summary>
    public static bool PnpOptIn(PnpRule rule) => rule is PnpRule.PartyCarry or PnpRule.PartyLeadership or PnpRule.KoboldRiteFast or PnpRule.PartyXpFull or PnpRule.ArmourDonning or PnpRule.TempleRelicIdentify or PnpRule.MassiveDamage or PnpRule.ExClassAlignment or PnpRule.PlayerQuickRebirth;

    /// <summary>Whether the two words of bits leave that rule out; a number out of range is never left out.</summary>
    public static bool PnpLeftOut(int off, int off2, PnpRule rule, int off3 = 0) => PnpOptIn(rule) != ((int)rule switch
    {
        >= 0 and < 32 and var n => (off & (1 << n)) != 0,
        >= 32 and < 64 and var n => (off2 & (1 << (n - 32))) != 0,
        >= 64 and < PnpRuleLimit and var n => (off3 & (1 << (n - 64))) != 0,
        _ => false,
    });

    /// <summary>The two words of bits with that rule left out (<paramref name="leftOut"/>) or played.</summary>
    public static (int Off, int Off2) PnpWith(int off, int off2, PnpRule rule, bool leftOut)
    {
        int n = (int)rule;
        if (PnpOptIn(rule)) leftOut = !leftOut;   // its bit says it is played
        if (n is >= 0 and < 32) return (leftOut ? off | 1 << n : off & ~(1 << n), off2);
        if (n is >= 32 and < 64) return (off, leftOut ? off2 | 1 << (n - 32) : off2 & ~(1 << (n - 32)));
        return (off, off2);
    }

    /// <summary>The three words of bits with that rule left out or played (<see cref="PnpWith"/> for rules 64–95 too).</summary>
    public static (int Off, int Off2, int Off3) PnpWith3(int off, int off2, int off3, PnpRule rule, bool leftOut)
    {
        int n = (int)rule;
        if (n is >= 64 and < PnpRuleLimit)
        {
            if (PnpOptIn(rule)) leftOut = !leftOut;
            return (off, off2, leftOut ? off3 | 1 << (n - 64) : off3 & ~(1 << (n - 64)));
        }
        var (a, b) = PnpWith(off, off2, rule, leftOut);
        return (a, b, off3);
    }

    void ApplyPnpOff()
    {
        Apply(_pnpOffChoice, PnpOffVariable);
        Apply(_pnpOff2Choice, PnpOff2Variable);
        Apply(_pnpOff3Choice, PnpOff3Variable);

        void Apply(int? choice, string name)
        {
            if (choice is not { } off || off == Module.Locals.Ints.GetValueOrDefault(name)) return;
            if (off != 0) Module.Locals.Ints[name] = off;
            else Module.Locals.Ints.Remove(name);
            Module.Locals.Touch(name);
        }
    }
}
