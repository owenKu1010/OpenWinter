using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    // The class switches no panel of their own shows: the feats and the local variables their scripts keep (class_port).
    public const int FeatFuriousAssault = 27836, FeatSavantDig = 27825, FeatRimefireDetect = 27258, FeatCerebralImmunity = 27080,
        FeatHunterDetect = 27303, FeatFearAura = 27803, FeatWithstand = 27293,
        FeatDeliverTouch = 27464, FeatShareOnto = 27466;
    const int FuriousAssaultSpell = 20127;
    const string RimefireOn = "ZH_RW_ON", HunterOn = "ZH_HD_ON", FearAuraOff = "ZH_AP_AURA_OFF", ShareOnto = "OW_SHARE_ONTO";

    /// <summary>How a switch stands: whether it is on and a line that says so.</summary>
    readonly record struct SwitchNow(bool On, string Value);

    static SwitchNow Two(bool on, string yes, string no) => new(on, on ? yes : no);

    static bool Set(Creature c, string local) => c.Locals.Ints.GetValueOrDefault(local) != 0;

    static readonly (int Feat, string Label, Func<Creature, SwitchNow> State)[] ClassSwitches =
    [
        (ForkClassRules.FeatBleeding, "Bleeding Wound", c => Two(Set(c, ForkClassRules.BleedModeLocal),
            "On: 1d6 less sneak damage for a bleeding wound", "Off")),
        (FeatFuriousAssault, "Furious Assault", c => Two(c.Effects.Any(e => e.SpellId == FuriousAssaultSpell),
            "On: one more attack, every attack at -2", "Off")),
        (FeatSavantDig, "Move through earth and stone", c => Set(c, CreatureRules.BurrowingLocal) ? new(true, "Under the ground")
            : Two(Set(c, CreatureRules.BurrowWantLocal), "Going under", "On the surface")),
        (FeatRimefireDetect, "Detect Iborighu's minions", c => Two(Set(c, RimefireOn), "Detecting", "Off")),
        (FeatHunterDetect, "Detect Undead", c => Two(Set(c, HunterOn), "Detecting", "Off")),
        (FeatCerebralImmunity, "Cerebral Immunity", c => Two(!Set(c, ForkPsiClassRules.OpenMindLocal),
            "Holds off what affects the mind while you are focused", "Lets what affects the mind through")),
        (FeatFearAura, "Aura of Fear", c => Two(!Set(c, FearAuraOff), "Spread", "Held in")),
        (ForkRogueClassRules.FeatTough, "Stand Tough", c => c.Locals.Ints.GetValueOrDefault(ForkRogueClassRules.ToughLocal) switch
        {
            1 => new(true, "Used on the next blow"),
            2 => new(false, "Not used"),
            _ => new(true, "Kept for dangerous blows"),
        }),
        (FeatWithstand, "Withstand", c => c.Locals.Ints.GetValueOrDefault(KensaiRules.WithstandLocal) switch
        {
            1 => new(true, "Always a Concentration check"),
            2 => new(false, "Always a Reflex save"),
            _ => new(true, "Takes whichever is likelier"),
        }),
        (FeatDeliverTouch, "Familiar delivers touch spells", c => Two(Set(c, ForkStack.DeliverLocal), "On", "Off")),
        (FeatShareOnto, "Cast self spells on your companion", c => Two(Set(c, ShareOnto), "On", "Off")),
    ];

    /// <summary>Every class switch the character has that no class panel shows, each on or off and pressed from here.</summary>
    public static PanelGroup? Switches(World w, Creature pc)
    {
        var rows = new List<PanelRow>();
        foreach (var s in ClassSwitches)
        {
            if (!Has(w, pc, s.Feat)) continue;
            var now = s.State(pc);
            bool spent = CreatureRules.MaxFeatUses(w, pc, s.Feat) >= 0 && CreatureRules.RemainingFeatUses(w, pc, s.Feat) <= 0;
            rows.Add(new(PanelRowKind.Toggle, s.Label)
            {
                On = now.On, Feat = s.Feat, Value = now.Value, Disabled = spent ? NoUsesLeft : "",
                Severity = now.On ? PanelSeverity.Good : PanelSeverity.Normal,
            });
        }
        return rows.Count == 0 ? null : new("class:switches", "Switches", rows);
    }
}
