using System.Globalization;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Spells kept up by concentration (PHB 3.5 p.69-70 "Duration: Concentration", p.170; PnP rules only: the classic rules
/// have no keeping up, and a spell lasts what its script gives it).
/// <para>
/// A spell's script registers it on the creature keeping it up: a tag (the effects and areas of effect the spell made
/// carry it), the spell and its level, a script to run on the creature each round (optional) and how many rounds the
/// spell lingers after concentration stops. One at a time: a new one ends the old.
/// </para>
/// <para>
/// Each round (six seconds) costs the creature its standard action and runs the script with OW_CONC_ROUND set to the
/// round (1 the first round after it began). Every hit taken asks for a Concentration check against DC 10 + damage +
/// the spell's level; failing, being held, stunned, asleep, petrified or dead, or a script's word ends it. When it ends,
/// OW_ON_CONCENTRATION_END is sent, then (after the lingering rounds) every effect of that tag the spell's caster made
/// is removed from every object and the caster's areas of effect of that tag go.
/// </para>
/// It is kept in the creature's locals (saved with it); the round count starts again after a load.
/// </summary>
public static class ForkConcentration
{
    public const string Local = "OW_CONC", RoundLocal = "OW_CONC_ROUND";
    /// <summary>NWNX event on the creature as its concentration ends: TAG, SPELL_ID, REASON (see the Reason constants).</summary>
    public const string EndEvent = "OW_ON_CONCENTRATION_END";
    public const int ReasonWord = 1, ReasonCheck = 2, ReasonHelpless = 3, ReasonReplaced = 4, ReasonDead = 5;
    internal const int SkillConcentration = 1;
    const float Round = 6f;
    const int ReassertBaseDc = 15;

    public sealed class Entry
    {
        public string Tag = "";
        public int Spell = -1, Level, Linger;
        public string Script = "";
        /// <summary>The creature that cast the spell: its effects and areas of effect are the ones the spell made.</summary>
        public uint Caster = GameObject.InvalidId;
        /// <summary>Request 724: the one it was wrested from, who may take it back when the new keeper lets it drop.</summary>
        public uint Owner = GameObject.InvalidId;

        public string Text() => string.Join('|', Tag, Spell.ToString(CultureInfo.InvariantCulture), Level.ToString(CultureInfo.InvariantCulture),
            Script, Linger.ToString(CultureInfo.InvariantCulture), ((long)Caster).ToString(CultureInfo.InvariantCulture),
            ((long)Owner).ToString(CultureInfo.InvariantCulture));

        public static Entry? Parse(string? text)
        {
            var p = (text ?? "").Split('|');
            if (p.Length < 6) return null;
            long I(int i) => long.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : 0;
            return new Entry { Tag = p[0], Spell = (int)I(1), Level = (int)I(2), Script = p[3], Linger = (int)I(4), Caster = (uint)I(5),
                Owner = p.Length > 6 ? (uint)I(6) : GameObject.InvalidId };
        }
    }

    sealed class State { public readonly Dictionary<uint, (double Next, int Round)> Rounds = new(); public double Look; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, State> _state = new();
    static State Of(World w) => _state.GetValue(w, _ => new State());

    /// <summary>What the creature keeps up, or null.</summary>
    public static Entry? Current(GameObject c) => Entry.Parse(c.Locals.Strings.GetValueOrDefault(Local));

    /// <summary>
    /// Starts keeping the spell up (ending one kept before). spellLevel below 0: the spell's innate level. False under the
    /// classic rules (nothing is kept up there), with an empty tag, or on a dead creature.
    /// </summary>
    public static bool Begin(World w, Creature c, string tag, int spell, int spellLevel = -1, string script = "", int lingerRounds = 0)
    {
        tag = tag.Replace("|", "");
        if (!ForkClassRules.Pnp(w) || tag.Length == 0 || c.IsDead) return false;
        if (Current(c) != null) End(w, c, ReasonReplaced);
        var e = new Entry
        {
            Tag = tag, Spell = spell, Level = spellLevel >= 0 ? spellLevel : spell >= 0 ? SpellTable.Innate(w, spell) : 0,
            Script = script.Replace("|", ""), Linger = Math.Max(0, lingerRounds), Caster = c.Id,
        };
        c.Locals.Strings[Local] = e.Text();
        Of(w).Rounds[c.Id] = (w.Time + Round, 0);
        return true;
    }

    /// <summary>
    /// Ends what the creature keeps up. False when it keeps nothing up. One wrested from another (<see cref="TakeOver"/>
    /// with reclaimable) goes back to that one on a successful caster level check, and then nothing ends.
    /// </summary>
    public static bool End(World w, Creature c, int reason = ReasonWord)
    {
        if (Current(c) is not { } e) return false;
        Drop(w, c);
        w.System<CombatSystem>().ReleaseConcentrationHolds(c);   // request 748: a hold by force kept up by it
        if (Reassert(w, c, e)) return true;
        if (c.IsPC && reason is ReasonCheck or ReasonHelpless) w.Output?.SendMessage(c, "Your concentration is broken.");
        NwnxEvent.Begin(w, EndEvent, c)?.Add("TAG", e.Tag).Add("SPELL_ID", e.Spell).Add("REASON", reason).Fire();
        if (e.Linger > 0) w.After(e.Linger * Round, () => ForkTaggedEffects.RemoveEverywhere(w, e.Caster, e.Tag));
        else ForkTaggedEffects.RemoveEverywhere(w, e.Caster, e.Tag);
        return true;
    }

    static void Drop(World w, Creature c)
    {
        c.Locals.Strings.Remove(Local);
        c.Locals.Ints.Remove(RoundLocal);
        Of(w).Rounds.Remove(c.Id);
    }

    static void Keep(World w, Creature c, Entry e)
    {
        c.Locals.Strings[Local] = e.Text();
        Of(w).Rounds[c.Id] = (w.Time + Round, 0);
    }

    static bool Helpless(Creature c) =>
        c.Effects.Any(e => e.Type is NwRules.EffectParalyze or NwRules.EffectStunned or NwRules.EffectSleep or NwRules.EffectPetrify);

    /// <summary>
    /// Request 724 (Player's Guide to Faerûn, Seize Concentration): the one who took the spell over lets it drop, and the
    /// one it was taken from regains it on a caster level check against DC 15 + spell level (no distance is asked for). No
    /// check while dead, helpless or keeping something else up.
    /// </summary>
    static bool Reassert(World w, Creature dropped, Entry e)
    {
        if (e.Owner == GameObject.InvalidId || e.Owner == dropped.Id || !ForkClassRules.Pnp(w)) return false;
        if (w.Get(e.Owner) is not Creature owner || owner.IsDead || Helpless(owner) || Current(owner) != null) return false;
        int cl = 0;
        foreach (var cc in owner.Classes)
            if (CreatureRules.IsSpellCaster(w, cc.Class)) cl = Math.Max(cl, SpellSlots.ClassCasterLevel(w, owner, cc.Class));
        if (cl == 0) cl = Math.Max(1, ForkSpellLikeAbility.HighestLevel(w, owner));
        cl += ForkLevelBoost.Caster(owner);
        int roll = Random.Shared.Next(1, 21), dc = ReassertBaseDc + e.Level;
        bool won = roll + cl >= dc;
        if (owner.IsPC) w.Output?.SendMessage(owner, $"取回法术控制：{roll} + {cl} = {roll + cl}，DC {dc}，{(won ? "成功" : "失败")}。");
        if (!won) return false;
        e.Owner = GameObject.InvalidId;
        Keep(w, owner, e);
        return true;
    }

    /// <summary>
    /// The new creature keeps up what the old one kept up (the Take Over Concentration feat and the like); the spell's
    /// effects stay as they are. False when the old one keeps nothing up or the new one is dead. The new creature's own
    /// kept-up spell ends. <paramref name="reclaimable"/>: it was wrested (or lent) from its keeper, who may take it back
    /// when the new one lets it drop (<see cref="Reassert"/>).
    /// </summary>
    public static bool TakeOver(World w, Creature taker, Creature from, bool reclaimable = false)
    {
        if (taker == from || taker.IsDead || Current(from) is not { } e) return false;
        if (Current(taker) != null) End(w, taker, ReasonReplaced);
        Drop(w, from);
        if (reclaimable && e.Owner == GameObject.InvalidId) e.Owner = from.Id;
        if (e.Owner == taker.Id) e.Owner = GameObject.InvalidId;
        Keep(w, taker, e);
        return true;
    }

    /// <summary>A hit landed on the creature (HitPoints.Damage): a Concentration check keeps the spell up.</summary>
    public static void TookDamage(World w, Creature c, int damage)
    {
        if (damage <= 0 || Current(c) is not { } e) return;
        if (!ForkClassRules.Pnp(w)) return;
        int dc = Math.Max(1, Ruleset.Int(w, "CONCENTRATION_BASE_DC", 10) + damage + e.Level);
        if (!CreatureRules.SkillCheck(w, c, SkillConcentration, dc)) End(w, c, ReasonCheck);
    }

    /// <summary>Once a second (SpellSystem): ends what a helpless or dead creature kept up, and takes each round's action.</summary>
    public static void Poll(World w)
    {
        var s = Of(w);
        if (s.Look <= w.Time)
        {
            s.Look = w.Time + 10;
            foreach (var o in w.AllObjects)
                if (o is Creature && o.Locals.Strings.ContainsKey(Local) && !s.Rounds.ContainsKey(o.Id)) s.Rounds[o.Id] = (w.Time + Round, 0);
        }
        foreach (var (id, (next, round)) in s.Rounds.ToList())
        {
            if (w.Get(id) is not Creature c || Current(c) is null) { s.Rounds.Remove(id); continue; }
            if (!ForkClassRules.Pnp(w)) continue;
            if (c.IsDead) { End(w, c, ReasonDead); continue; }
            if (Helpless(c))
            { End(w, c, ReasonHelpless); continue; }
            if (w.Time < next) continue;
            s.Rounds[id] = (next + Round, round + 1);
            TurnEconomy.Note(w, c, TurnEconomy.Standard);
            c.Locals.Ints[RoundLocal] = round + 1;
            if (Current(c) is { Script.Length: > 0 } e) w.Scripts?.Run(e.Script.ToLowerInvariant(), c.Id, new Scripting.EventContext());
        }
    }
}
