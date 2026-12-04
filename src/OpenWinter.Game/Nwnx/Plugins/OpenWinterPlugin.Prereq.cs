using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Request 199: what a level in a class asks of a creature, asked by scripts (the C# side is <see cref="ProgressionRules.Prerequisites"/>).</summary>
public static partial class OpenWinterPlugin
{
    static List<ClassPrerequisite> PrereqList(NwnxCall n, out int cls)
    {
        cls = n.PopInt();
        return n.PopObject<Creature>() is { } c ? ProgressionRules.Prerequisites(n.World, c, cls) : [];
    }

    /// <summary>ClassPrereqCount (push the creature, then the class; pops how many conditions a level in the class asks, 0 for none or not a creature).</summary>
    [NwnxFunc("OpenWinter", "ClassPrereqCount")]
    static void ClassPrereqCount(NwnxCall n) => n.Push(PrereqList(n, out _).Count);

    /// <summary>ClassPrereqField (push the creature, the class, the index from 0, then the field's name; pops the field as text, "" when there is none).</summary>
    [NwnxFunc("OpenWinter", "ClassPrereqField")]
    static void ClassPrereqField(NwnxCall n)
    {
        string field = n.PopString();
        int index = n.PopInt();
        var list = PrereqList(n, out _);
        if (index < 0 || index >= list.Count) { n.Push(""); return; }
        var p = list[index];
        n.Push(field.ToUpperInvariant() switch
        {
            "ROW" => p.Row.ToString(),
            "TYPE" => p.Type,
            "PARAM1" => p.Param1,
            "PARAM2" => p.Param2,
            "PARAM3" => p.Param3,
            "NAME" => p.Name,
            "NEED" => p.Need.ToString(),
            "HAVE" => p.Have.ToString(),
            "MET" => p.Met ? "1" : "0",
            "WAIVED" => p.Waived ? "1" : "0",
            "CHECK" => p.Check.ToString().ToUpperInvariant(),
            "GROUP" => p.Group,
            "GROUPNEED" => p.GroupNeed.ToString(),
            "GROUPHAVE" => p.GroupHave.ToString(),
            "GROUPMET" => p.GroupMet ? "1" : "0",
            "SOURCE" => p.Source,
            "CODE" => p.Code,
            "TEXT" => p.Text,
            "BLOCKS" => p.Blocks ? "1" : "0",
            _ => "",
        });
    }
}
