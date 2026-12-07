using System.Globalization;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The 3.5 conditions fascinated and sickened (PHB 3.5 glossary; DMG p.301), as effects made of the game's own:
/// <list type="bullet">
/// <item>Sickened: -2 on attack rolls, weapon damage rolls, saving throws, skill checks (ow_inc OW_EffectSickened links
/// EffectAttackDecrease, EffectDamageDecrease of DAMAGE_TYPE_BASE_WEAPON, EffectSavingThrowDecrease and
/// EffectSkillDecrease of every skill) and, under the PnP rules, ability checks (opposed Strength, grapple, initiative,
/// swimming, drowning: <see cref="AbilityCheckPenalty"/>).</item>
/// <item>Fascinated: takes no actions (EffectDazed), -4 on Listen and Spot. Under the PnP rules an obvious threat ends
/// it at once — it is attacked, it takes damage, or a hostile spell other than the fascinating one is aimed at it — and
/// each second a hostile creature newly within <see cref="ThreatFeet"/> ft. (a potential threat) gives it a new saving
/// throw against the effect's DC, when the effect was given one. An ally shaking it free: a script's
/// OW_EndCondition. Under the classic rules only the game's own effects work (dazed, the penalties).</item>
/// <item>Calmed (calm emotions, aura of calm; 接口 156): can't attack (it still parries and deflects arrows) or cast
/// a hostile spell (spells.2da HostileSetting 1), but moves, talks and does anything else. Being attacked, taking
/// damage or a hostile spell aimed at it ends it at once (NWNX event <see cref="CalmEndEvent"/>). The same under both
/// rules; ow_inc links it to a harmless visual effect.</item>
/// <item>Nauseated (request 647; PHB glossary): can't attack, cast, concentrate or make attacks of opportunity, only a
/// single move action a round, and it still moves. Under the classic rules ow_inc makes it a daze.</item>
/// </list>
/// ow_inc builds the link (so spell, caster level and creator come from the spell's script as usual) and the engine
/// marks every linked effect: its fourth string is <see cref="Mark"/>KIND|DC|SAVE. The whole link goes when it ends.
/// </summary>
public static class ForkConditions
{
    public const string Fascinated = "FASCINATED", Sickened = "SICKENED", Shaken = "SHAKEN", Calmed = "CALMED", Nauseated = "NAUSEATED", Mark = "OW_COND:";
    /// <summary>NWNX event on the creature whose calm ended: REASON (DAMAGE, ATTACK, SPELL, SCRIPT), BY.</summary>
    public const string CalmEndEvent = "OW_ON_CALM_END";
    /// <summary>NWNX event on the creature whose fascination ended: REASON (DAMAGE, ATTACK, SPELL, THREAT, SCRIPT), BY.</summary>
    public const string EndEvent = "OW_ON_FASCINATION_END";
    public const float ThreatFeet = 30;
    const float Foot = 0.3048f;

    /// <summary>For tests: the d20. Null: the world's.</summary>
    public static Func<int>? D20;

    static string Clean(string kind) => kind.Trim().ToUpperInvariant().Replace("|", "");

    /// <summary>The effect with every linked effect marked as the condition (DC and save for a fascination's new saves; 0: none).</summary>
    public static Effect MarkEffect(Effect e, string kind, int dc, int save)
    {
        string text = Mark + Clean(kind) + "|" + dc.ToString(CultureInfo.InvariantCulture) + "|" + save.ToString(CultureInfo.InvariantCulture);
        return e.With(x => x.Strings[3] = text);
    }

    static bool Is(Effect e, string kind) => e.Strings.Length > 3 && e.Strings[3] is { } s && s.StartsWith(Mark + kind + "|", StringComparison.Ordinal);

    static (int Dc, int Save) Data(Effect e)
    {
        var p = e.Strings[3][Mark.Length..].Split('|');
        int I(int i) => p.Length > i && int.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
        return (I(1), I(2));
    }

    /// <summary>Whether the creature has the condition (FASCINATED, SICKENED, or another a script marked).</summary>
    public static bool Has(GameObject c, string kind)
    {
        kind = Clean(kind);
        return c.Effects.Any(e => Is(e, kind));
    }

    /// <summary>Whether the creature is shaken: the SHAKEN condition (<see cref="Shaken"/>), or an effect tagged ZH_Shaken as older scripts made it.</summary>
    public static bool IsShaken(GameObject c) => Has(c, Shaken) || c.Effects.Any(e => e.Tag == Combat.ForkClassRules.ShakenTag);

    /// <summary>Sickened: -2 on ability checks (PnP only; the callers check the rules).</summary>
    public static int AbilityCheckPenalty(Creature c) => Has(c, Sickened) ? -2 : 0;

    /// <summary>Takes the condition away (every link that carries it). True when one went.</summary>
    public static bool End(World w, GameObject c, string kind, string reason = "SCRIPT", GameObject? by = null)
    {
        kind = Clean(kind);
        var marked = c.Effects.Where(e => Is(e, kind)).ToList();
        if (marked.Count == 0) return false;
        var links = marked.Select(e => e.LinkId).Where(l => l.Length > 0).ToHashSet();
        w.System<EffectSystem>().RemoveWhere(c, e => Is(e, kind) || links.Contains(e.LinkId));
        if (kind is Fascinated or Calmed) NwnxEvent.Begin(w, kind == Calmed ? CalmEndEvent : EndEvent, c)?.Add("REASON", reason).Add("BY", by).Fire();
        return true;
    }

    static bool Fascinatable(World w, GameObject? c) => c is Creature { IsDead: false } && Combat.ForkClassRules.Pnp(w) && Has(c, Fascinated);

    /// <summary>The creature took damage (EffectHitPoints).</summary>
    public static void TookDamage(World w, GameObject c, GameObject? by)
    {
        if (Fascinatable(w, c)) End(w, c, Fascinated, "DAMAGE", by);
        if (Calm(c)) End(w, c, Calmed, "DAMAGE", by);
    }

    static bool Calm(GameObject? c) => c is Creature { IsDead: false } && Has(c, Calmed);

    /// <summary>A calmed creature can't attack (CombatSystem.CanAttack) or cast a hostile spell (CastSpellAction).</summary>
    public static bool Pacified(GameObject c) => Calm(c);

    /// <summary>Someone attacked the object (CombatSystem).</summary>
    public static void Attacked(World w, Creature attacker, GameObject target)
    {
        if (Fascinatable(w, target)) End(w, target, Fascinated, "ATTACK", attacker);
        if (Calm(target)) End(w, target, Calmed, "ATTACK", attacker);
    }

    /// <summary>A spell's EventSpellCastAt reached the object (SpellSystem.Landed): a hostile one not of the fascinating spell ends it.</summary>
    public static void SpellLanded(World w, GameObject target, uint caster, int spell, bool harmful)
    {
        if (harmful && Calm(target) && !target.Effects.Any(e => Is(e, Calmed) && e.SpellId == spell && spell >= 0))
            End(w, target, Calmed, "SPELL", w.Get(caster));
        if (!harmful || !Fascinatable(w, target)) return;
        if (target.Effects.Any(e => Is(e, Fascinated) && e.SpellId == spell && spell >= 0)) return;
        End(w, target, Fascinated, "SPELL", w.Get(caster));
    }

    sealed class State { public readonly Dictionary<uint, HashSet<uint>> Near = new(); }
    static readonly ConditionalWeakTable<World, State> States = new();

    /// <summary>Once a second: a hostile creature newly near a fascinated one gives it a new save.</summary>
    public static void Poll(World w)
    {
        var s = States.GetValue(w, _ => new State());
        if (!Combat.ForkClassRules.Pnp(w)) { s.Near.Clear(); return; }
        var seen = new HashSet<uint>();
        foreach (var area in w.Areas)
            foreach (var c in area.Objects.OfType<Creature>().ToList())
            {
                if (c.IsDead || !Has(c, Fascinated)) continue;
                seen.Add(c.Id);
                var now = area.Objects.OfType<Creature>()
                    .Where(t => t != c && !t.IsDead && System.Numerics.Vector3.Distance(t.Position, c.Position) <= ThreatFeet * Foot
                        && w.Factions.ReputationOf(c, t) is >= 0 and <= FactionTable.HostileTo)
                    .ToList();
                var before = s.Near.GetValueOrDefault(c.Id);
                s.Near[c.Id] = now.Select(t => t.Id).ToHashSet();
                if (before == null) continue;
                var threat = now.FirstOrDefault(t => !before.Contains(t.Id));
                if (threat == null) continue;
                var (dc, save) = c.Effects.Where(e => Is(e, Fascinated)).Select(Data).MaxBy(d => d.Dc);
                if (dc <= 0) continue;
                int roll = D20?.Invoke() ?? Random.Shared.Next(1, 21);
                if (roll == 20 || roll != 1 && roll + CreatureRules.SavingThrow(w, c, save is >= 1 and <= 3 ? save : NwRules.SaveWill, NwRules.SaveTypeMind, threat) >= dc)
                    End(w, c, Fascinated, "THREAT", threat);
            }
        foreach (uint id in s.Near.Keys.Where(k => !seen.Contains(k)).ToList()) s.Near.Remove(id);
    }
}
