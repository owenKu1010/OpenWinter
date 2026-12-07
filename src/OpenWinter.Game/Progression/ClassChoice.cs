using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Progression;

/// <summary>
/// What a character picks before its first level of a class (requests 549, 554): the kind of a template class (the half-dragon's colour,
/// <see cref="ForkTemplateClass"/>) or the sect and element of an element caster (<see cref="ForkElementCaster"/>). The level-up window's class
/// list carries it as <c>choice</c> ({kind "template", options, picked} or {kind "element", sects [{label, name, elements}]}) for a class of which the
/// character has no level and has not chosen yet; "class-choice-pick" {class, kind, option | sect, element} makes the choice and sends the list again.
/// </summary>
public static class ClassChoice
{
    public static object? Of(World w, Creature c, int cls)
    {
        if (CreatureRules.ClassLevel(c, cls) > 0) return null;
        if (ForkTemplateClass.Choices(w, cls) is { Count: > 0 } kinds && ForkTemplateClass.Picked(w, c, cls).Length == 0)
            return new { kind = "template", options = kinds.ToArray(), names = kinds.Select(k => ForkTemplateClass.KindName(w, cls, k)).ToArray() };   // request 635
        if (ForkElementCaster.IsElementClass(w, cls) && !ForkElementCaster.Chosen(c, cls))
        {
            var allowed = ForkElementCaster.Allowed(w, cls);
            var sects = ForkElementCaster.Sects(w, cls).Select(s => new { label = s.Label, name = s.Name, elements = s.Elements.Intersect(allowed).ToArray() }).Where(s => s.elements.Length > 0).ToArray();
            if (sects.Length > 0) return new { kind = "element", sects };
        }
        return null;
    }

    /// <summary>Makes the choice for a class: true when it was taken.</summary>
    public static bool Pick(World w, Creature c, int cls, string kind, string option, string sect, string element) => kind switch
    {
        "template" => ForkTemplateClass.Choose(w, c, cls, option),
        "element" => ForkElementCaster.Choose(w, c, cls, sect, element) == ForkElementCaster.Done,
        _ => false,
    };

    [ClientRequest("class-choice-pick")]
    static void PickRequest(Request r)
    {
        Pick(r.World, r.Player, r.Int("class", -1), r.Str("kind"), r.Str("option"), r.Str("sect"), r.Str("element"));
        r.World.Output?.Notify("levelup-data", r.Player, LevelUpRequests.Summary(r.World, r.Player), r.Player);
    }
}
