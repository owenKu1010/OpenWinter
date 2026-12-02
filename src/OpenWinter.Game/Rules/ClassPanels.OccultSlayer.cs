using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    public const int FeatOccultAura = 27300, FeatOccultBlank = 27302;

    /// <summary>
    /// The Occult Slayer (OccultSlayerRules, occult.py): the save bonus against magic, the bonded weapon and what bonding the one in
    /// hand would take, a readied Vicious Strike, Auravision, the cloak's check and Blank Thoughts.
    /// </summary>
    public static PanelGroup? OccultSlayer(World w, Creature pc)
    {
        if (!Has(w, pc, OccultSlayerRules.FeatDefense) && !Has(w, pc, OccultSlayerRules.FeatBond)) return null;
        var rows = new List<PanelRow>();
        if (Has(w, pc, OccultSlayerRules.FeatDefense) && DervishRules.Level(w, pc, OccultSlayerRules.FeatDefense) is > 0 and var level)
            rows.Add(Text("Magical Defense", "+{0} on saves against spells and spell-like abilities", PanelSeverity.Normal, ((level + 1) / 2).ToString()));

        if (Has(w, pc, OccultSlayerRules.FeatBond))
        {
            var weapon = pc.Equipment.GetValueOrDefault(EquipSlot.RightHand);
            if (OccultSlayerRules.IsBonded(w, pc, weapon))
                rows.Add(Text("Weapon Bond", "{0}, in your hand", PanelSeverity.Good, weapon!.DisplayName(w.Resources.Talk)));
            else
            {
                var (value, sev) = OccultSlayerRules.Quote(w, pc) switch
                {
                    OccultSlayerRules.BondNow => ("Bonds the weapon in your hand at once", PanelSeverity.Good),
                    OccultSlayerRules.BondByPractice => ("Bonding the weapon in your hand takes a day of practice per level", PanelSeverity.Normal),
                    OccultSlayerRules.WrongType => ("Only a weapon of the same kind can take the old one's place", PanelSeverity.Warning),
                    OccultSlayerRules.OldStillHeld => ("The bonded weapon is still with you, just not in your hand", PanelSeverity.Warning),
                    OccultSlayerRules.NotMasterwork => ("The weapon in your hand isn't masterwork", PanelSeverity.Warning),
                    _ => ("Hold a weapon to bond it", PanelSeverity.Warning),
                };
                rows.Add(Text("Weapon Bond", value, sev));
            }
            rows.Add(Action(w, pc, OccultSlayerRules.FeatBond, "Bond the weapon in hand"));
        }
        if (Has(w, pc, OccultSlayerRules.FeatVicious))
        {
            if (w.System<CombatSystem>().HasReadied(pc)) rows.Add(Text("Vicious Strike", "Readied: the next spell this round is struck", PanelSeverity.Good));
            rows.Add(Action(w, pc, OccultSlayerRules.FeatVicious, "Ready a Vicious Strike"));
        }
        if (Has(w, pc, FeatOccultAura)) rows.Add(Action(w, pc, FeatOccultAura, "Auravision: count the magic auras"));
        if (Has(w, pc, OccultSlayerRules.FeatCloak))
            rows.Add(Text("Nondetection Cloak", "Divinations on you need a caster level check, DC {0}", PanelSeverity.Normal,
                (11 + DervishRules.Level(w, pc, OccultSlayerRules.FeatCloak)).ToString()));
        if (Has(w, pc, FeatOccultBlank))
        {
            bool on = pc.Effects.Any(e => e.Tag == OccultSlayerRules.BlankTag);
            rows.Add(new(PanelRowKind.Toggle, "Blank Thoughts")
            {
                On = on, Feat = FeatOccultBlank, Value = on ? "On: immune to mind-affecting effects, helpful ones too" : "Off",
                Severity = on ? PanelSeverity.Good : PanelSeverity.Normal,
            });
        }
        return new("class:occultslayer", "Occult Slayer", rows);
    }
}
