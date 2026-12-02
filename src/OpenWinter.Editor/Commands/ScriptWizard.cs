using System.Globalization;
using System.Text;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// A script written from steps chosen in a form: what it does (an event's or a conversation
/// line's script) or what it asks (a conversation line's condition). The text is plain
/// NWScript of the game's own functions, to be read and changed like any script.
/// </summary>
public static class ScriptWizard
{
    /// <summary>Who the script acts on: the player character speaking, the one who came in, or the one who used the object.</summary>
    public enum Who { Speaker, Entering, User, Self }

    public enum Act { GiveGold, TakeGold, GiveXp, GiveItem, TakeItem, SetInt, Journal, Jump, Heal, Speak, Plot, Follow, Leave }
    public enum Ask { HasItem, IntIs, GoldAtLeast, LevelAtLeast, JournalAtLeast, IsFemale, PlotIs, IsDead, IsNear }

    /// <summary>One step: what, and its words and number (a resource name or tag, a variable's name, an amount).</summary>
    public sealed record Step(Act What, string Text = "", int Number = 0);
    public sealed record Test(Ask What, string Text = "", int Number = 0, bool Not = false);

    public static readonly (Act Act, string Name, string Text, string Number)[] Acts =
    [
        (Act.GiveGold, "Give gold", "", "Gold"),
        (Act.TakeGold, "Take gold", "", "Gold"),
        (Act.GiveXp, "Give experience", "", "Experience"),
        (Act.GiveItem, "Give an item", "Item blueprint", "How many"),
        (Act.TakeItem, "Take an item", "Item tag", ""),
        (Act.SetInt, "Set a variable on the character", "Variable", "Value"),
        (Act.Journal, "Move a quest on", "Quest tag", "Entry"),
        (Act.Jump, "Send to a waypoint", "Waypoint tag", ""),
        (Act.Heal, "Heal fully", "", ""),
        (Act.Speak, "Say a line aloud", "Text", ""),
        (Act.Plot, "Set a plot variable on the module", "Variable", "Value"),
        (Act.Follow, "A creature joins as henchman", "Creature tag", ""),
        (Act.Leave, "A henchman leaves", "Creature tag", ""),
    ];

    public static readonly (Ask Ask, string Name, string Text, string Number)[] Asks =
    [
        (Ask.HasItem, "Has an item", "Item tag", ""),
        (Ask.IntIs, "A variable on the character is", "Variable", "Value"),
        (Ask.GoldAtLeast, "Has at least this much gold", "", "Gold"),
        (Ask.LevelAtLeast, "Is at least of this level", "", "Level"),
        (Ask.JournalAtLeast, "A quest is at least at this entry", "Quest tag", "Entry"),
        (Ask.IsFemale, "Is female", "", ""),
        (Ask.PlotIs, "A plot variable on the module is", "Variable", "Value"),
        (Ask.IsDead, "A creature is dead or gone", "Creature tag", ""),
        (Ask.IsNear, "A creature is near the speaker", "Creature tag", "Metres"),
    ];

    static string Quote(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n") + "\"";
    static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

    static string Subject(Who who) => who switch
    {
        Who.Speaker => "GetPCSpeaker()",
        Who.Entering => "GetEnteringObject()",
        Who.User => "GetLastUsedBy()",
        _ => "OBJECT_SELF",
    };

    /// <summary>A refusal of a step: a name it needs and lacks, or a number out of reach. Null when it can be written.</summary>
    public static string? Refusal(Step s) => s.What switch
    {
        Act.GiveItem or Act.TakeItem or Act.SetInt or Act.Journal or Act.Jump or Act.Plot or Act.Follow or Act.Leave when s.Text.Trim().Length == 0 => "A step lacks the name it acts on.",
        Act.GiveItem when s.Text.Trim().Length > 16 => "An item blueprint's name is 16 letters at most.",
        Act.GiveGold or Act.TakeGold or Act.GiveXp when s.Number <= 0 => "An amount is more than 0.",
        _ => null,
    };

    public static string? Refusal(Test t) => t.What switch
    {
        Ask.HasItem or Ask.IntIs or Ask.JournalAtLeast or Ask.PlotIs or Ask.IsDead or Ask.IsNear when t.Text.Trim().Length == 0 => "A test lacks the name it asks of.",
        Ask.IsNear when t.Number <= 0 => "A distance is more than 0.",
        _ => null,
    };

    static string Line(Step s, string pc) => s.What switch
    {
        Act.GiveGold => $"    GiveGoldToCreature({pc}, {N(s.Number)});",
        Act.TakeGold => $"    TakeGoldFromCreature({N(s.Number)}, {pc}, TRUE);",
        Act.GiveXp => $"    GiveXPToCreature({pc}, {N(s.Number)});",
        Act.GiveItem => $"    CreateItemOnObject({Quote(s.Text.Trim().ToLowerInvariant())}, {pc}, {N(Math.Max(1, s.Number))});",
        Act.TakeItem => $"    oItem = GetItemPossessedBy({pc}, {Quote(s.Text.Trim())});\n    if (GetIsObjectValid(oItem)) DestroyObject(oItem);",
        Act.SetInt => $"    SetLocalInt({pc}, {Quote(s.Text.Trim())}, {N(s.Number)});",
        Act.Journal => $"    AddJournalQuestEntry({Quote(s.Text.Trim())}, {N(s.Number)}, {pc});",
        Act.Jump => $"    AssignCommand({pc}, ActionJumpToObject(GetWaypointByTag({Quote(s.Text.Trim())})));",
        Act.Heal => $"    ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectHeal(GetMaxHitPoints({pc})), {pc});",
        Act.Speak => $"    SpeakString({Quote(s.Text)});",
        Act.Plot => $"    SetLocalInt(GetModule(), {Quote(s.Text.Trim())}, {N(s.Number)});",
        Act.Follow => $"    AddHenchman({pc}, GetObjectByTag({Quote(s.Text.Trim())}));",
        Act.Leave => $"    RemoveHenchman({pc}, GetObjectByTag({Quote(s.Text.Trim())}));",
        _ => "",
    };

    static string Condition(Test t, string pc)
    {
        string c = t.What switch
        {
            Ask.HasItem => $"GetIsObjectValid(GetItemPossessedBy({pc}, {Quote(t.Text.Trim())}))",
            Ask.IntIs => $"GetLocalInt({pc}, {Quote(t.Text.Trim())}) == {N(t.Number)}",
            Ask.GoldAtLeast => $"GetGold({pc}) >= {N(t.Number)}",
            Ask.LevelAtLeast => $"GetHitDice({pc}) >= {N(t.Number)}",
            Ask.JournalAtLeast => $"GetLocalInt({pc}, \"NW_JOURNAL_ENTRY\" + {Quote(t.Text.Trim())}) >= {N(t.Number)}",
            Ask.IsFemale => $"GetGender({pc}) == GENDER_FEMALE",
            Ask.PlotIs => $"GetLocalInt(GetModule(), {Quote(t.Text.Trim())}) == {N(t.Number)}",
            // A creature that was never placed counts as gone: the quest's target is to be placed in an area.
            Ask.IsDead => $"(!GetIsObjectValid(GetObjectByTag({Quote(t.Text.Trim())})) || GetIsDead(GetObjectByTag({Quote(t.Text.Trim())})))",
            Ask.IsNear => $"(GetIsObjectValid(GetObjectByTag({Quote(t.Text.Trim())})) && !GetIsDead(GetObjectByTag({Quote(t.Text.Trim())})) && GetArea(GetObjectByTag({Quote(t.Text.Trim())})) == GetArea(OBJECT_SELF) && GetDistanceBetween(GetObjectByTag({Quote(t.Text.Trim())}), OBJECT_SELF) <= {N(t.Number)}.0)",
            _ => "TRUE",
        };
        return t.Not ? "!(" + c + ")" : c;
    }

    /// <summary>A script run by an event or a line: <c>void main()</c> doing the steps in order.</summary>
    public static string Action(IReadOnlyList<Step> steps, Who who, string note = "")
    {
        var sb = new StringBuilder();
        sb.Append("// Written by the script wizard").Append(note.Length > 0 ? ": " + note.Replace("\n", " ") : ".").Append("\r\n");
        sb.Append("void main()\r\n{\r\n");
        sb.Append("    object oPC = ").Append(Subject(who)).Append(";\r\n");
        if (steps.Any(s => s.What == Act.TakeItem)) sb.Append("    object oItem;\r\n");
        foreach (var s in steps) sb.Append(Line(s, "oPC").Replace("\n", "\r\n")).Append("\r\n");
        sb.Append("}\r\n");
        return sb.ToString();
    }

    /// <summary>A conversation line's condition: <c>int StartingConditional()</c>, true when every test holds (or any, with <paramref name="any"/>).</summary>
    public static string Condition(IReadOnlyList<Test> tests, Who who, bool any)
    {
        var sb = new StringBuilder();
        sb.Append("// Written by the script wizard.\r\n");
        sb.Append("int StartingConditional()\r\n{\r\n");
        sb.Append("    object oPC = ").Append(Subject(who)).Append(";\r\n");
        string join = any ? "\r\n        || " : "\r\n        && ";
        sb.Append("    return ").Append(tests.Count == 0 ? "TRUE" : string.Join(join, tests.Select(t => Condition(t, "oPC")))).Append(";\r\n");
        sb.Append("}\r\n");
        return sb.ToString();
    }
}
