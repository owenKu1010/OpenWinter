using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 767 item 3 (LEoF, curst). fork_template columns:
/// DownCheck (a DC, curst 20): hit point loss never kills it. At 0 or less it falls paralysed and its fast healing stops; an hour later
/// it makes a level check (d20 + Hit Dice) against the DC and gets up with 1 hit point, or tries again every 24 hours. Disintegrate
/// and undeath to death destroy the body.
/// RemoveKills (1): taking the template off by magic (RemoveDC) destroys the creature.
/// </summary>
public sealed partial class ForkTemplates
{
    public const string DownTag = "OW_TEMPLATE_DOWN", DownNextLocal = "OW_TEMPLATE_DOWN_NEXT";
    const int FirstCheckHours = 1, AgainHours = 24;

    public static bool IsDown(Creature c) => c.Locals.Strings.Count > 0 && c.Locals.Strings.ContainsKey(DownNextLocal);

    static int DownDC(World w, Creature c) =>
        c.Locals.Strings.ContainsKey(ListLocal) && On(w) ? Rows(w, c).Select(row => Int(w, row, "DownCheck")).DefaultIfEmpty(0).Max() : 0;

    static bool DestroysBody(World w, int spell) =>
        spell >= 0 && Spells.SpellTable.ImpactScript(w, spell) is var s
        && (s.Contains("disint", StringComparison.OrdinalIgnoreCase) || s.Contains("undeath", StringComparison.OrdinalIgnoreCase));

    /// <summary>A blow has left the creature at 0 or less: true when it falls instead of dying.</summary>
    public static bool Fall(World w, Creature c, int spell)
    {
        if (DownDC(w, c) <= 0 || DestroysBody(w, spell)) return false;
        c.CurrentHitPoints = 0;
        if (!IsDown(c)) SetNext(w, c, FirstCheckHours);
        var k = EffectConstants.Of(w);
        if (!c.Effects.Any(e => e.Tag == DownTag))
            w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_CUTSCENE_PARALYZE"], SubType = k.Supernatural, Creator = c.Id, Tag = DownTag }, k.Permanent, c, 0);
        ActionQueues.Clear(w, c);
        w.System<Combat.CombatSystem>().Stop(c);
        w.MarkChanged(c);
        return true;
    }

    static void SetNext(World w, Creature c, int hours)
    {
        c.Locals.Strings[DownNextLocal] = (w.Clock.TotalMs + hours * (long)w.Clock.HourMs).ToString(System.Globalization.CultureInfo.InvariantCulture);
        c.Locals.Touch(DownNextLocal);
    }

    /// <summary>On its feet again: healed above 0, destroyed, or its check made.</summary>
    static void Rise(World w, Creature c)
    {
        c.Locals.Strings.Remove(DownNextLocal);
        c.Locals.Touch(DownNextLocal);
        w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == DownTag);
    }

    /// <summary>The check that is due, if one is.</summary>
    public static void DownStep(World w, Creature c)
    {
        if (!IsDown(c)) return;
        if (c.CurrentHitPoints > 0) { Rise(w, c); return; }
        if (!long.TryParse(c.Locals.Strings[DownNextLocal], out long next) || w.Clock.TotalMs < next) return;
        if (w.System<ForkTemplates>().Dice(20) + c.TotalLevel < DownDC(w, c)) { SetNext(w, c, AgainHours); return; }
        c.CurrentHitPoints = 1;
        Rise(w, c);
        w.MarkChanged(c);
    }

    /// <summary>A spell has gone off at a creature: remove curse takes off the templates it can (RemoveDC), at the caster level.</summary>
    public static void MagicUndoes(World w, GameObject caster, int spell, uint target, int casterLevel)
    {
        if (w.Get(target) is not Creature { IsDead: false } c || !c.Locals.Strings.ContainsKey(ListLocal) || !On(w) || spell < 0) return;
        string script = Spells.SpellTable.ImpactScript(w, spell).Replace("_", "");
        if (!script.Contains("rmvcurse", StringComparison.OrdinalIgnoreCase) && !script.Contains("removecurse", StringComparison.OrdinalIgnoreCase)) return;
        foreach (var label in Of(c))
            RemoveByMagic(w, c, label, casterLevel, caster.Id);
    }

    /// <summary><see cref="TryRemoveByMagic"/>, then the death a RemoveKills row brings.</summary>
    public static int RemoveByMagic(World w, Creature c, string label, int casterLevel, uint by, int d20 = 0)
    {
        int row = Row(w, label);
        bool kills = row >= 0 && Int(w, row, "RemoveKills") == 1;
        int result = TryRemoveByMagic(w, c, label, casterLevel, d20);
        if (result == 1 && kills)
        {
            if (IsDown(c)) Rise(w, c);
            Rules.HitPoints.Kill(w, c, by);
        }
        return result;
    }

    /// <summary>TemplateRemoveByMagic (push the creature, the label, the caster level; pops TryRemoveByMagic's result).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "TemplateRemoveByMagic")]
    static void RemoveByMagicCall(Nwnx.NwnxCall n)
    {
        int level = n.PopInt();
        string label = n.PopString();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? -1 : RemoveByMagic(n.World, c, label, level, GameObject.InvalidId));
    }
}
