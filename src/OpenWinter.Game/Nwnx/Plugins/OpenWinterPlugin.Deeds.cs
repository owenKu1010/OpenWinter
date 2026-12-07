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

    /// <summary>Infect (push the target, the disease id, the source, the DC; pops 1 it took hold, 0 not: immune, saved, already diseased, no such disease): a DISEASE effect, Rules.ForkDisease.</summary>
    [NwnxFunc("OpenWinter", "Infect")]
    static void Infect(NwnxCall n)
    {
        int dc = n.PopInt();
        var source = n.PopObject<GameObject>();
        int id = n.PopInt();
        if (n.PopObject<Creature>() is not { } t || t.IsDead || Rules.ForkDisease.Get(n.World, id) == null) { n.Push(0); return; }
        var k = Scripting.EffectConstants.Of(n.World);
        var e = new Scripting.Effect { Type = k["EFFECT_TYPE_DISEASE"], SubType = k.Supernatural, Creator = source?.Id ?? GameObject.InvalidId, SpellId = -1 };
        e.Ints[0] = id;
        e.Ints[5] = Math.Max(0, dc);
        n.World.System<Rules.EffectSystem>().Apply(e, k.Permanent, t, 0);
        n.Push(t.Effects.Contains(e) ? 1 : 0);
    }

    /// <summary>TreatDisease (push the healer, the patient; pops the Heal check total, -1 when the patient has no disease): Skills.SkillSystem.TreatDisease.</summary>
    [NwnxFunc("OpenWinter", "TreatDisease")]
    static void TreatDisease(NwnxCall n)
    {
        var patient = n.PopObject<Creature>();
        var healer = n.PopObject<Creature>();
        n.Push(healer != null && patient != null ? n.World.System<Skills.SkillSystem>().TreatDisease(healer, patient) : -1);
    }

    /// <summary>Wound (push the target, the source, the points a round; pops 1 a wound opened, 0 it can't bleed): Rules.ForkWound.Start.</summary>
    [NwnxFunc("OpenWinter", "Wound")]
    static void Wound(NwnxCall n)
    {
        int amount = n.PopInt();
        var source = n.PopObject<GameObject>();
        n.Push(n.PopObject<Creature>() is { } t && Rules.ForkWound.Start(n.World, t, source?.Id ?? GameObject.InvalidId, amount) ? 1 : 0);
    }

    /// <summary>WoundRate (push the target; pops the points a round it is bleeding): Rules.ForkWound.Total.</summary>
    [NwnxFunc("OpenWinter", "WoundRate")]
    static void WoundRate(NwnxCall n) => n.Push(n.PopObject<GameObject>() is { } t ? Rules.ForkWound.Total(t) : 0);

    /// <summary>StopWounds (push the target; pops how many wounds ended): Rules.ForkWound.Stop.</summary>
    [NwnxFunc("OpenWinter", "StopWounds")]
    static void StopWounds(NwnxCall n) => n.Push(n.PopObject<GameObject>() is { } t ? Rules.ForkWound.Stop(n.World, t) : 0);

    /// <summary>DeityAlignment (push the deity's name; pops its alignment code LG..CE, "" when fork_deity doesn't have it): Rules.ForkDeity.AlignmentOf.</summary>
    [NwnxFunc("OpenWinter", "DeityAlignment")]
    static void DeityAlignment(NwnxCall n) => n.Push(ForkDeity.AlignmentOf(n.World, n.PopString()));

    /// <summary>DeityDistance (push the creature, the deity's name; pops the steps along the alignment grid, -1 unknown deity): Rules.ForkDeity.Distance.</summary>
    [NwnxFunc("OpenWinter", "DeityDistance")]
    static void DeityDistance(NwnxCall n)
    {
        string deity = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkDeity.Distance(n.World, c, deity) : -1);
    }

    /// <summary>RelicState (push the item; pops 0 off, 1 the base effect only, 2 tier 1, 3 tier 2, for whoever carries it): Rules.ForkRelic.State (request 568).</summary>
    [NwnxFunc("OpenWinter", "RelicState")]
    static void RelicState(NwnxCall n) => n.Push(n.PopObject<Item>() is { } item ? ForkRelic.State(n.World, item) : 0);

    /// <summary>RelicOpen (push the item, the tier, the class position; pops 1 the connection is open, 0 refused): Rules.ForkRelic.OpenConnection.</summary>
    [NwnxFunc("OpenWinter", "RelicOpen")]
    static void RelicOpen(NwnxCall n)
    {
        int ci = n.PopInt(), tier = n.PopInt();
        n.Push(n.PopObject<Item>() is { } item && ForkRelic.Holder(n.World, item) is { } c && ForkRelic.OpenConnection(n.World, c, item, tier, ci) ? 1 : 0);
    }

    /// <summary>RelicClose (push the item; pops 1 a connection was closed and its slot given back): Rules.ForkRelic.Close.</summary>
    [NwnxFunc("OpenWinter", "RelicClose")]
    static void RelicClose(NwnxCall n) => n.Push(n.PopObject<Item>() is { } item && ForkRelic.Holder(n.World, item) is { } c && ForkRelic.Close(n.World, c, item) ? 1 : 0);
}
