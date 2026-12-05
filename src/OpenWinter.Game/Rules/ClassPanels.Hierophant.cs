using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    /// <summary>
    /// The panel of a class whose animal companion is also a familiar (Arcane Hierophant): the companion, the familiar
    /// powers it has, whether it is near enough for shared spells and Alertness, the druid level wild shape counts at,
    /// and whether the armour worn takes the nature powers away.
    /// </summary>
    public static PanelGroup? Hierophant(World w, Creature pc)
    {
        int power = ForkStack.FamiliarPowerLevel(w, pc);
        if (power <= 0) return null;
        bool pnp = ForkClassRules.Pnp(w);
        var rows = new List<PanelRow>();
        if (ForkStack.ArmourForbidden(w, pc))
            rows.Add(ForkStack.LingerHours(w, pc) is > 0 and var linger
                ? Text("Metal armor", "Taken off: {0} more game hours without divine spells or nature powers", PanelSeverity.Bad, linger.ToString())
                : Text("Metal armor", "No divine spells or nature powers", PanelSeverity.Bad));

        rows.Add(Text("Counts as a druid for the companion", "Level {0}", PanelSeverity.Normal,
            CreatureRules.AssociateLevel(w, pc, NwRules.AssociateCompanion).ToString()));
        rows.Add(Text("Familiar powers", "Level {0}", PanelSeverity.Normal, power.ToString()));
        if (CreatureRules.ClassLevel(pc, NwRules.ClassDruid) is > 0 and var druid
            && ForkStack.Levels(w, pc, ForkStack.Feats, NwRules.ClassDruid) is > 0 and var more)
            rows.Add(Text("Counts as a druid for wild shape", "Level {0}", PanelSeverity.Normal, (druid + more).ToString()));

        if (ForkStack.CompanionOf(w, pc) is { } companion)
        {
            rows.Add(Text("Animal companion", "{0}", PanelSeverity.Good, companion.Name.Resolve(w.Resources.Talk)));
            rows.Add(new(PanelRowKind.Bar, "Hit points") { Current = Math.Max(0, companion.CurrentHitPoints), Max = companion.MaxHitPoints });
            if (ForkStack.SpellResistance(w, companion) is > 0 and var resist)
                rows.Add(Text("Spell resistance", "{0}", PanelSeverity.Normal, resist.ToString()));
            bool near = ForkStack.Alert(w, pc);
            rows.Add(near ? Text("Shared spells and Alertness", "Within 5 feet", PanelSeverity.Good)
                : Text("Shared spells and Alertness", "Too far away", PanelSeverity.Warning));
        }
        else rows.Add(Text("Animal companion", "Not here", PanelSeverity.Warning));
        if (Has(w, pc, NwRules.FeatAnimalCompanion))
            rows.Add(Action(w, pc, NwRules.FeatAnimalCompanion, "Summon animal companion"));
        rows.Add(Text("Familiar", pnp ? "Replaced by the companion" : "May be called as well"));
        return new("class:hierophant", "Arcane Hierophant", rows);
    }
}
