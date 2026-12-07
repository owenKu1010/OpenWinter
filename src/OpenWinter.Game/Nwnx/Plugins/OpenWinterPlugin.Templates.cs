using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Templates on creatures (request 332, <see cref="ForkTemplates"/>; tabletop rules).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>TemplatePick (push the creature, the group, the option (a Row label or feat number; "" finishes the group); pops 1 done, 2 no such group or option, 3 finished, 4 full, 5 classic rules, 6 too few): request 591.</summary>
    [NwnxFunc("OpenWinter", "TemplatePick")]
    static void TemplatePick(NwnxCall n)
    {
        string option = n.PopString();
        string group = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkTemplatePick.Choose(n.World, c, group, option) : ForkTemplatePick.Bad);
    }

    /// <summary>TemplatePicked (push the creature, the group; pops what it picked there, "option,option", "" nothing).</summary>
    [NwnxFunc("OpenWinter", "TemplatePicked")]
    static void TemplatePicked(NwnxCall n)
    {
        string group = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? string.Join(",", ForkTemplatePick.Picked(c, group)) : "");
    }

    /// <summary>TemplateCommand (push the creature, the number of words of what it is told; pops 1 it understands it, 0 it does not (confused a round)): request 594 CommandLimit.</summary>
    [NwnxFunc("OpenWinter", "TemplateCommand")]
    static void TemplateCommand(NwnxCall n)
    {
        int words = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && !ForkTemplates.Understands(n.World, c, words) ? 0 : 1);
    }

    /// <summary>
    /// ApplyTemplate (push the creature, then the template's label; pops 1 done, 0 not a creature, -1 no such template,
    /// -2 it has it already, -3 it can't stand beside one the creature has, -4 not for its race or type, -5 classic rules).
    /// </summary>
    [NwnxFunc("OpenWinter", "ApplyTemplate")]
    static void ApplyTemplate(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkTemplates.Apply(n.World, c, label, n.Thread != null ? n.World.Get<Creature>(n.Thread.Self) : null) : ForkTemplates.NotApplicable);
    }

    /// <summary>RemoveTemplate (push the creature, then the label; pops 1 taken off, 0 it hadn't it).</summary>
    [NwnxFunc("OpenWinter", "RemoveTemplate")]
    static void RemoveTemplate(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkTemplates.Remove(n.World, c, label) : 0);
    }

    /// <summary>HasTemplate (push the creature, then the label; pops 1 or 0).</summary>
    [NwnxFunc("OpenWinter", "HasTemplate")]
    static void HasTemplate(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && ForkTemplates.Has(c, label));
    }

    /// <summary>CanTakeTemplate (push the creature, then the label; pops 1 it may, else what ApplyTemplate would answer).</summary>
    [NwnxFunc("OpenWinter", "CanTakeTemplate")]
    static void CanTakeTemplate(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkTemplates.CanTake(n.World, c, label) : ForkTemplates.NotApplicable);
    }

    /// <summary>
    /// TemplatesFor (push the creature, then the Kind, 0 any; pops the labels it may take, ";" between): for character
    /// creation, the inherited ones (Kind 1). Empty under the classic rules or PRC8's templates.
    /// </summary>
    [NwnxFunc("OpenWinter", "TemplatesFor")]
    static void TemplatesFor(NwnxCall n)
    {
        int kind = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? string.Join(";", ForkTemplates.Available(n.World, c, kind)) : "");
    }

    /// <summary>TemplateLA (push the label; pops its level adjustment, 0 no such template).</summary>
    [NwnxFunc("OpenWinter", "TemplateLA")]
    static void TemplateLA(NwnxCall n) => n.Push(ForkTemplates.LA(n.World, ForkTemplates.Row(n.World, n.PopString())));

    /// <summary>TemplateName (push the label; pops its name for a player, from Name, else the label).</summary>
    [NwnxFunc("OpenWinter", "TemplateName")]
    static void TemplateName(NwnxCall n)
    {
        int row = ForkTemplates.Row(n.World, n.PopString());
        n.Push(row < 0 ? "" : ForkTemplates.Name(n.World, row));
    }
}
