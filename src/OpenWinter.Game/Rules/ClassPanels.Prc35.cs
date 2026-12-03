using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    // The prc35 classes with something to press (class_port prc35.py, restore_*.toml of a7_prc35): the bowman, blood archer, alaghar and vigilant.
    public const int FeatBowmanFocus = 27490, FeatBloodPoison = 27493, FeatAlagStrike = 27829, FeatAlagMight = 27830, FeatAlagRockburst = 27831, FeatVgSprint = 27853;
    const int BowmanFocusSpell = 19990, AlagMightSpell = 20125, VgSprintSpell = 20132;

    /// <summary>A bar of the uses left and the button, and a line while the spell the button casts is still running on the creature.</summary>
    static void UsesAndButton(World w, Creature pc, List<PanelRow> rows, int feat, string label, string button, int spell = -1, string runningValue = "")
    {
        if (!Has(w, pc, feat)) return;
        if (Uses(w, pc, feat, label) is { } bar) rows.Add(bar);
        if (spell >= 0 && pc.Effects.Any(e => e.SpellId == spell && e.ExpiresAt > w.Time))
            rows.Add(Text(label, runningValue, PanelSeverity.Good));
        rows.Add(Action(w, pc, feat, button));
    }

    /// <summary>The Bowman's Archer's Focus, the Blood Archer's Blood Poison, the Alaghar's three powers and the Vigilant's Sprint.</summary>
    public static PanelGroup? Prc35(World w, Creature pc)
    {
        var rows = new List<PanelRow>();
        UsesAndButton(w, pc, rows, FeatBowmanFocus, "Archer's Focus", "Hold your breath and focus", BowmanFocusSpell, "Focused: more Dexterity and extra attacks each round");
        if (Has(w, pc, FeatBloodPoison)) rows.Add(Action(w, pc, FeatBloodPoison, "Coat a weapon with poisonous blood"));
        UsesAndButton(w, pc, rows, FeatAlagStrike, "Clangeddin's Strike", "Strike with Clangeddin's Strike");
        UsesAndButton(w, pc, rows, FeatAlagMight, "Clangeddin's Might", "Call on Clangeddin's Might", AlagMightSpell, "Might: one more attack each round");
        UsesAndButton(w, pc, rows, FeatAlagRockburst, "Rockburst", "Burst rocks");
        UsesAndButton(w, pc, rows, FeatVgSprint, "Sprint", "Sprint", VgSprintSpell, "Sprinting: hasted");
        return rows.Count == 0 ? null : new("class:prc35", "Prestige class abilities", rows);
    }
}
