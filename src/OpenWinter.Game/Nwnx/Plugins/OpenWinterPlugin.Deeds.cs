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

    /// <summary>ElementChoices (push the class row; pops "sect:element,element;..."): Spells.ForkElementCaster.Choices.</summary>
    [NwnxFunc("OpenWinter", "ElementChoices")]
    static void ElementChoices(NwnxCall n) => n.Push(Spells.ForkElementCaster.Choices(n.World, n.PopInt()));

    /// <summary>ElementChoose (push the creature, the class row, the sect label, the element; pops 1 chosen, 0 not an element class, -1 bad sect, -2 bad element, -3 already chosen): Spells.ForkElementCaster.Choose.</summary>
    [NwnxFunc("OpenWinter", "ElementChoose")]
    static void ElementChoose(NwnxCall n)
    {
        string element = n.PopString();
        string sect = n.PopString();
        int cls = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? Spells.ForkElementCaster.Choose(n.World, c, cls, sect, element) : 0);
    }
}
