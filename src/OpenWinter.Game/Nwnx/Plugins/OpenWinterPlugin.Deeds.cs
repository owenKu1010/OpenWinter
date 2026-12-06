using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>DeedDone (push the player's character, the deed's label of fork_deed; pops 1 noted, 0 not a player or no such deed): Combat.ForkDeedTable.Mark (request 551).</summary>
    [NwnxFunc("OpenWinter", "DeedDone")]
    static void DeedDone(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && ForkDeedTable.Mark(n.World, c, label) ? 1 : 0);
    }

    /// <summary>DeedHas (push the creature, the label; pops 1 it has done the deed, 0 it hasn't): Combat.ForkDeedTable.Has.</summary>
    [NwnxFunc("OpenWinter", "DeedHas")]
    static void DeedHas(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && ForkDeedTable.Has(n.World, c, label) ? 1 : 0);
    }

    /// <summary>TemplateClassChoices (push the class row; pops the kinds it can be taken as, ';' between, empty for none): Rules.ForkTemplateClass.Choices (request 549).</summary>
    [NwnxFunc("OpenWinter", "TemplateClassChoices")]
    static void TemplateClassChoices(NwnxCall n) => n.Push(string.Join(";", ForkTemplateClass.Choices(n.World, n.PopInt())));

    /// <summary>TemplateClassChoose (push the creature, the class row, the kind; pops 1 chosen, 0 not one of its kinds or a level is already taken): Rules.ForkTemplateClass.ChooseAndSync.</summary>
    [NwnxFunc("OpenWinter", "TemplateClassChoose")]
    static void TemplateClassChoose(NwnxCall n)
    {
        string kind = n.PopString();
        int cls = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkTemplateClass.ChooseAndSync(n.World, c, cls, kind) ? 1 : 0);
    }
}
