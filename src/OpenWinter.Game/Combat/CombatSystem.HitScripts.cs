using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Scripts of a blow that hurt, for class abilities that need no item property (both rule sets).
/// The attacker's: the local string OW_ONHIT_SCRIPT on the weapon, its ammunition or, bare-handed, the gloves runs with
/// the attacker as OBJECT_SELF, GetSpellTargetObject() the target and GetSpellCastItem() that item. The target's: its own
/// local string OW_ONHURT_SCRIPT, and the Script of each fork_onhurt.2da row (Feat, Script, Melee) whose feat it has
/// (Melee 1: melee blows only), run with the hurt creature as OBJECT_SELF and GetLastDamager() the attacker.
/// The attacker's own local string OW_ONHIT_SCRIPT (several names split by ';') runs the same way on each of its blows
/// that hurt, whatever it strikes with (a power or spell that rides on the next weapon hit: GetSpellCastItem() is the
/// weapon, or OBJECT_INVALID bare-handed); with its local int OW_ONHIT_ONCE = 1 both locals are cleared after the first.
/// While they run the acting creature's locals OW_HIT_DAMAGE, OW_HIT_RANGED and OW_HIT_CRITICAL tell of the blow.
/// </summary>
public sealed partial class CombatSystem
{
    public const string OnHitScriptLocal = "OW_ONHIT_SCRIPT", OnHurtScriptLocal = "OW_ONHURT_SCRIPT", OnHitOnceLocal = "OW_ONHIT_ONCE";
    public const string HitDamageLocal = "OW_HIT_DAMAGE", HitRangedLocal = "OW_HIT_RANGED", HitCriticalLocal = "OW_HIT_CRITICAL";

    /// <summary>Request 734-7: scripts for the next blow of one kind that hurts ("bite", "claw", "natural", "any" or empty).</summary>
    public const string NextHitScriptLocal = "OW_NEXT_HIT_SCRIPT", NextHitKindLocal = "OW_NEXT_HIT_KIND";

    /// <summary>
    /// Whether the attack is of the kind OW_NEXT_HIT_KIND asks for. The kind may be followed by ";spend" (request 765): then
    /// <see cref="SpendNextHit"/> uses it up on a matching attack that did no damage too. "unarmed" is a bare-handed strike.
    /// </summary>
    bool NextHitMatches(AttackContext a)
    {
        string kind = (a.Attacker.Locals.Strings.GetValueOrDefault(NextHitKindLocal) ?? "").Split(';')[0].Trim().ToLowerInvariant();
        if (kind == "unarmed") return !a.CreatureWeapon && !a.Ranged && (a.Weapon == null || Creature?.Stats(a.Weapon).Unarmed == true);
        return OpenWinter.Game.Rules.ForkTemplates.SpreadHitMatches(kind.Length == 0 ? "any" : kind, a.Weapon, a.CreatureWeapon, a.Attacker);
    }

    /// <summary>Request 765: a matching attack that missed (or did nothing) uses a ";spend" next-hit script up.</summary>
    void SpendNextHit(AttackOutcome o)
    {
        var locals = o.Context.Attacker.Locals.Strings;
        if (locals.GetValueOrDefault(NextHitKindLocal) is not { } kind || !kind.Split(';').Any(p => p.Trim().Equals("spend", StringComparison.OrdinalIgnoreCase))) return;
        if (!NextHitMatches(o.Context)) return;
        locals.Remove(NextHitScriptLocal);
        locals.Remove(NextHitKindLocal);
    }

    void HitScripts(AttackOutcome o)
    {
        if (_world.Scripts is not { } scripts || o.Dealt <= 0) return;
        var a = o.Context;
        var att = a.Attacker;
        var items = new List<Item>();
        foreach (var item in new[] { a.Weapon, a.Ammo, Creature?.WeaponItem(a) })
            if (item != null && !items.Contains(item) && item.Locals.Strings.GetValueOrDefault(OnHitScriptLocal) is { Length: > 0 }) items.Add(item);
        if (items.Count > 0)
        {
            Blow(att, o);
            // GetSpellTargetObject and GetSpellCastItem read the creature's last spell: lend it this blow's while the scripts run.
            var cast = att.LastSpell;
            foreach (var item in items)
            {
                att.LastSpell = new SpellCastInfo { CastItem = item.Id, Target = a.Target.Id, TargetLocation = a.Target.Location };
                scripts.Run(item.Locals.Strings[OnHitScriptLocal], att.Id, new EventContext()
                    .Set("SpellCastItem", item.Id).Set("SpellCaster", att.Id).Set("SpellTargetObject", a.Target.Id).Set("SpellTarget", a.Target.Id)
                    .Set("SpellTargetLocation", a.Target.Location));
            }
            att.LastSpell = cast;
        }
        // The OnHit scripts of the abilities a class put on the weapon (fork_weapability.2da), and the attacker's own.
        var chosen = KensaiRules.HitScripts(a).Distinct().ToList();
        if (att.Locals.Strings.GetValueOrDefault(OnHitScriptLocal) is { Length: > 0 } own)
        {
            foreach (var name in own.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (!chosen.Contains(name)) chosen.Add(name);
            if (att.Locals.Ints.GetValueOrDefault(OnHitOnceLocal) == 1)
            {
                att.Locals.Strings.Remove(OnHitScriptLocal);
                att.Locals.Ints.Remove(OnHitOnceLocal);
            }
        }
        if (att.Locals.Strings.GetValueOrDefault(NextHitScriptLocal) is { Length: > 0 } next
            && NextHitMatches(a))
        {
            foreach (var name in next.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (!chosen.Contains(name)) chosen.Add(name);
            att.Locals.Strings.Remove(NextHitScriptLocal);
            att.Locals.Strings.Remove(NextHitKindLocal);
        }
        if (chosen.Count > 0)
        {
            Blow(att, o);
            var cast = att.LastSpell;
            att.LastSpell = new SpellCastInfo { CastItem = a.Weapon?.Id ?? GameObject.InvalidId, Target = a.Target.Id, TargetLocation = a.Target.Location };
            foreach (var script in chosen) scripts.Run(script, att.Id);
            att.LastSpell = cast;
        }
        if (a.Target is not Creature t || t == att) return;
        var mine = new List<string>();
        if (t.Locals.Strings.GetValueOrDefault(OnHurtScriptLocal) is { Length: > 0 } hurt) mine.Add(hurt);
        var table = _world.Resources.TwoDA("fork_onhurt");
        for (int i = 0; i < table.RowCount; i++)
            if (table.GetInt(i, "Feat", -1) is >= 0 and var feat && HasFeat(t, feat) && !(a.Ranged && table.GetInt(i, "Melee", 0) == 1)
                && table.Get(i, "Script") is { Length: > 0 } script && !mine.Contains(script)) mine.Add(script);
        if (mine.Count == 0) return;
        Blow(t, o);
        foreach (var script in mine) scripts.Run(script, t.Id);
    }

    static void Blow(Creature c, AttackOutcome o)
    {
        c.Locals.Ints[HitDamageLocal] = o.Dealt;
        c.Locals.Ints[HitRangedLocal] = o.Context.Ranged ? 1 : 0;
        c.Locals.Ints[HitCriticalLocal] = o.Critical ? 1 : 0;
    }
}
