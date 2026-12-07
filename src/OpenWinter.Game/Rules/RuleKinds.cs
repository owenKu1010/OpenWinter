namespace OpenWinter.Game.Rules;

/// <summary>What a switch on the rules page is, so that a player can tell the book's rules from the rest.</summary>
public enum RuleKind
{
    /// <summary>A tabletop rule: on plays it, off plays what the game (NWN or PRC8) does.</summary>
    Pnp,
    /// <summary>Not a rule of the book: makes playing easier or changes only what is shown.</summary>
    Convenience,
    /// <summary>Neither: a module option, a restriction or a house variant.</summary>
    Other,
}

/// <summary>
/// The kind of every switch on the rules page, and the ones whose stored value runs the other way from "on = the tabletop
/// rule" (group-friend wish, 12-07: "有的选项打开是pnp，有的选项关闭是pnp"). Only what is shown is turned round: settings,
/// saved games and scripts keep the stored value, so a choice made before still means the same.
/// </summary>
public static class RuleKinds
{
    public static RuleKind Of(PnpRule rule) => rule switch
    {
        PnpRule.PartyCarry or PnpRule.PartyXpFull or PnpRule.TempleRelicIdentify => RuleKind.Convenience,
        PnpRule.LanguageExtras or PnpRule.CampaignTime or PnpRule.FormGearRuin or PnpRule.LegendLocations or PnpRule.EpicCompromise => RuleKind.Other,
        _ => RuleKind.Pnp,
    };

    /// <summary>The sub-rule's bit is the shortcut, not the book's rule: its switch is shown on when the rule is left out.</summary>
    public static bool Reversed(PnpRule rule) => rule == PnpRule.KoboldRiteFast;

    /// <summary>Finer rules that are on when the game departs from the book: the title and text of the switch turned round.</summary>
    static readonly Dictionary<string, (string Title, string Text)> Turned = new(StringComparer.Ordinal)
    {
        ["PRC_BIOWARE_GRRESTORE"] = ("Capped Greater Restoration", "On: PRC8's cap applies to Greater Restoration. Off: no cap, as in the original game."),
        ["PRC_BIOWARE_HEAL"] = ("Capped Heal", "On: PRC8's cap applies to Heal. Off: no cap, as in the original game."),
        ["PRC_BIOWARE_MASS_HEAL"] = ("Capped Mass Heal", "On: PRC8's cap applies to Mass Heal. Off: no cap, as in the original game."),
        ["PRC_BIOWARE_HARM"] = ("Capped Harm", "On: PRC8's cap applies to Harm. Off: no cap, as in the original game."),
        ["PRC_BIOWARE_NEUTRALIZE_POISON"] = ("Capped Neutralize Poison", "On: PRC8's cap applies to Neutralize Poison. Off: no cap, as in the original game."),
        ["PRC_BIOWARE_REMOVE_DISEASE"] = ("Capped Remove Disease", "On: PRC8's cap applies to Remove Disease. Off: no cap, as in the original game."),
        ["PRC_TIMESTOP_BIOWARE_DURATION"] = ("Tabletop Time Stop duration", "On: Time Stop lasts 1d4+1 rounds (the greater version 2d4+2). Off: the NWN time, 9 seconds (18)."),
        ["PRC_BIOWARE_INVISIBILITY"] = ("PRC8 Invisibility", "On: Invisibility and Improved Invisibility use PRC8's versions, which follow the book more closely. Off: the NWN versions."),
        ["PRC_SLEEP_NO_HD_CAP"] = ("Hit Die limit on Sleep", "On: Sleep and Deep Slumber only affect targets within the book's Hit Die limit. Off: no limit."),
        ["PRC_BIOWARE_PLANT_DOMAIN_POWER"] = ("PRC8 Plant domain power", "On: PRC8's version of the Plant domain power. Off: the NWN version (turn vermin)."),
        ["PRC_BIOWARE_ANIMAL_DOMAIN_POWER"] = ("PRC8 Animal domain power", "On: PRC8's version of the Animal domain power. Off: the NWN version (better summons)."),
        ["PRC_BIOWARE_MONK_ATTACKS"] = ("PRC8 monk attacks", "On: PRC8's monk attack progression. Off: the NWN one, up to 6 monk attacks a round."),
        ["PRC_BIOWARE_DIVINE_POWER"] = ("PRC8 Divine Power", "On: PRC8's version of Divine Power. Off: the NWN version (bonus attacks at full attack bonus)."),
        ["PRC_LAW_OF_SEQUENCE"] = ("Law of Sequence", "On: truenamers are bound by the Law of Sequence, as on the tabletop. Off: they are not."),
        ["PRC_LAW_OF_RESISTANCE"] = ("Law of Resistance", "On: truenamers are bound by the Law of Resistance, as on the tabletop. Off: they are not."),
        ["PRC_SPELL_SNEAK_DISABLE"] = ("Sneak attack with spells", "On: touch and ray spell attacks add sneak attack damage, as in the book. Off: they don't."),
        ["PRC_CRAFTING_ARBITRARY"] = ("Tabletop crafting properties and costs", "On: crafting allows the tabletop properties at their costs. Off: any item property, at NWN item costs."),
        ["PRC_DEXBASED_WEAPON_POISONING_FAILURE_CHANCE"] = ("Flat chance to slip when poisoning", "On: applying poison to a weapon fails 5% of the time, as in the DMG. Off: a Dexterity check against the poison's handling DC."),
        ["PRC_ALLOW_ALL_POISONS_ON_WEAPONS"] = ("Only contact and injury poisons on weapons", "On: only contact and injury poisons go on weapons. Off: inhaled and ingested ones too."),
        ["PRC_CAPPED_ATTACK_BONUS"] = ("No cap on attack bonus", "On: the attack bonus has no cap. Off: capped as in the original game."),
    };

    public static IEnumerable<string> TurnedNames => Turned.Keys;

    public static bool Reversed(PrcSwitchInfo e) => Turned.ContainsKey(e.Name);

    public static string Title(PrcSwitchInfo e) => Turned.TryGetValue(e.Name, out var t) ? t.Title : e.Title;

    public static string Text(PrcSwitchInfo e) => Turned.TryGetValue(e.Name, out var t) ? t.Text : e.Text;

    /// <summary>A stored value as the switch shows it, and back again (the same step both ways).</summary>
    public static int Shown(PrcSwitchInfo e, int stored) => Reversed(e) ? (stored == 0 ? 1 : 0) : stored;

    static readonly HashSet<string> Book = new(StringComparer.Ordinal)
    {
        "PRC_35_SPELL_FOCUS", "PRC_35_TWO_WEAPON_FIGHTING", "PRC_35ED_WORD_OF_FAITH", "PRC_3_5e_FIST_DAMAGE", "PRC_MATERIAL_COMPONENTS",
        "PRC_TIMESTOP_LOCAL", "PRC_TIMESTOP_NO_HOSTILE", "PRC_MULTISUMMON", "PRC_SUMMON_ROUND_PER_LEVEL",
        "PRC_CREATE_UNDEAD_UNCONTROLLED", "PRC_CREATE_UNDEAD_PERMANENT", "PRC_BEBILITH_CLAWS_DESTROY", "PRC_BARD_LIGHT_ARMOR_SPELLCASTING",
        "PRC_EPIC_XP_COSTS", "PRC_EPIC_BACKLASH_DAMAGE", "PRC_STAFF_CASTER_LEVEL", "PRC_CREATE_INFUSION_OPTIONAL_HERBS",
        "PRC_SMALL_CREATURE_FINESSE", "PRC_ALLOW_ONLY_SHARP_WEAPONS", "PRC_XP_USE_PNP_XP", "PRC_REMOVE_PLAYER_SPEED", "PNP_SHFT_USECR",
    };

    static readonly HashSet<string> Easy = new(StringComparer.Ordinal)
    {
        "PRC_DISABLE_COMPONENTS_SHOP", "PRC_TIMESTOP_BLANK_PC", "PRC_ABILITY_BURN_HEAL_ON_REST", "PRC_PSI_ASTRAL_SEED_RESPAWN_NO_LEVEL_LOSS",
        "PRC_CRAFTING_BASE_ITEMS", "PRC_SAMURAI_ALLOW_STOLEN_SACRIFICE", "PRC_SAMURAI_ALLOW_UNIDENTIFIED_SACRIFICE", "PRC_FAST_TRAVEL_SPEED",
    };

    public static RuleKind Of(PrcSwitchInfo e)
    {
        if (Turned.ContainsKey(e.Name)) return RuleKind.Pnp;
        if (Easy.Contains(e.Name) || e.Group == "Display and convenience") return RuleKind.Convenience;
        if (Book.Contains(e.Name) || e.Name.StartsWith("PRC_PNP_", StringComparison.Ordinal) || e.Book == 1) return RuleKind.Pnp;
        return RuleKind.Other;
    }

    /// <summary>The mark in front of a switch's name (English; cn.tsv translates).</summary>
    public static string Mark(RuleKind kind) => kind switch { RuleKind.Pnp => "[PnP]", RuleKind.Convenience => "[Convenience]", _ => "[Other]" };
}
