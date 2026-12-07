using System.Globalization;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Spell turning (PHB 3.5 p.292), a fork addition under both rule sets: a creature holds a pool of spell levels, and
/// a spell or spell-like ability aimed at it alone comes back on its caster, who is its target with the caster's own
/// caster level and DC. Touch-range spells and spells that are aimed at a place (areas) are not turned.
/// <para>
/// A spell of more levels than the pool has left is turned in part: the part that gets through is
/// (level - left) / level. Damage is shared out that way between the two; whatever else the spell does falls on one
/// of them, the target with that chance. When the caster has turning of its own the two resonate (d%): 01-70 the
/// spell is lost, 71-80 it takes full effect on both, 81-97 both turnings stop working for 1d4 minutes and the spell
/// lands as cast, 98-100 (the book's trip to another plane) both turnings end and the spell is lost.
/// </para>
/// The pool is kept in the creature's locals, so it is saved with it. One pool at a time: a new one replaces the old.
/// </summary>
public static class ForkSpellTurning
{
    public const string LocalLevels = "OW_TURN_LEVELS", LocalCasterLevel = "OW_TURN_CL", LocalOne = "OW_TURN_ONE",
        LocalUntil = "OW_TURN_UNTIL", LocalTag = "OW_TURN_TAG", LocalOff = "OW_TURN_OFF";
    /// <summary>NWNX event on the creature whose turning takes a spell: SPELL_ID, CASTER, SPELL_LEVEL, LEVELS_TURNED, PARTIAL, TAG. Skipping it lets the spell through untouched.</summary>
    public const string Event = "OW_ON_SPELL_TURNED";

    /// <summary>Gives the creature a pool: spell levels, its caster level, a tag, whether it ends with the first spell it takes, and how long it lasts (0: until used up).</summary>
    public static void Give(World w, Creature c, int levels, int casterLevel, string tag, bool oneSpell, float seconds)
    {
        Clear(c);
        if (levels <= 0) return;
        c.Locals.Ints[LocalLevels] = levels;
        c.Locals.Ints[LocalCasterLevel] = casterLevel;
        if (oneSpell) c.Locals.Ints[LocalOne] = 1;
        if (seconds > 0) c.Locals.Ints[LocalUntil] = (int)Math.Ceiling(w.GameTime + seconds);
        if (tag.Length > 0) c.Locals.Strings[LocalTag] = tag;
    }

    /// <summary>Ends the pool; with a tag, only if it is that one. True when one ended.</summary>
    public static bool Clear(Creature c, string tag = "")
    {
        if (!c.Locals.Ints.ContainsKey(LocalLevels) || tag.Length > 0 && Tag(c) != tag) return false;
        foreach (var name in new[] { LocalLevels, LocalCasterLevel, LocalOne, LocalUntil }) c.Locals.Ints.Remove(name);
        c.Locals.Strings.Remove(LocalTag);
        return true;
    }

    public static string Tag(Creature c) => c.Locals.Strings.GetValueOrDefault(LocalTag) ?? "";

    /// <summary>Spell levels the creature's turning still takes; 0 with none, or one that ran out of time.</summary>
    public static int Left(World w, Creature c)
    {
        if (!c.Locals.Ints.TryGetValue(LocalLevels, out int levels) || levels <= 0) return 0;
        if (c.Locals.Ints.TryGetValue(LocalUntil, out int until) && w.GameTime >= until) { Clear(c); return 0; }
        return levels;
    }

    /// <summary>A resonance stopped the creature's turning for a while.</summary>
    static bool Off(World w, Creature c) => c.Locals.Ints.TryGetValue(LocalOff, out int until) && w.GameTime < until;

    /// <summary>A spell aimed at one creature other than its caster, from further than touch.</summary>
    public static bool Turnable(World w, GameObject caster, SpellCastInfo info)
    {
        if (info.Turned || info.Target == GameObject.InvalidId || info.Target == caster.Id || w.Get(info.Target) is not Creature) return false;
        var table = SpellTable.Table(w);
        string range = table.Get(info.SpellId, "Range").Trim().ToUpperInvariant();
        if (range is "T" or "P" or "") return false;
        string raw = table.Get(info.SpellId, "TargetType").Trim();
        bool hex = raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        int.TryParse(hex ? raw[2..] : raw, hex ? NumberStyles.HexNumber : NumberStyles.Integer, CultureInfo.InvariantCulture, out int bits);
        return (bits & 0x04) == 0;      // it can be aimed at the ground: an area
    }

    /// <summary>One time the spell's script is to run.</summary>
    public readonly record struct Landing(SpellCastInfo Info, float DamageShare, uint Other, float OtherShare);

    /// <summary>
    /// What becomes of a spell about to take effect: the times its script runs (none: the spell is lost). An untouched
    /// spell comes back as it is.
    /// </summary>
    public static List<Landing> Divert(World w, GameObject caster, SpellCastInfo info, Combat.IDice dice)
    {
        var plain = new List<Landing> { new(info, 1f, GameObject.InvalidId, 0f) };
        if (!Turnable(w, caster, info) || w.Get(info.Target) is not Creature target || Off(w, target)) return plain;
        if (Reflects(w, target, caster, info, dice) is { } reflected) return reflected;
        if (ForkEpicShields.TurnsSpell(w, target, Math.Max(0, info.SpellLevel >= 0 ? info.SpellLevel : SpellTable.Innate(w, info.SpellId))))
        {
            Say(w, target, caster, "The spell is turned back on its caster.");
            return new() { new(Back(w, caster, info), 1f, GameObject.InvalidId, 0f) };
        }
        int left = Left(w, target);
        if (left <= 0) return plain;
        int level = Math.Max(0, info.SpellLevel >= 0 ? info.SpellLevel : SpellTable.Innate(w, info.SpellId));
        int turned = Math.Min(left, level);
        bool partial = turned < level;
        string tag = Tag(target);

        var ev = NwnxEvent.Begin(w, Event, target);
        if (ev != null && ev.Add("SPELL_ID", info.SpellId).Add("CASTER", caster).Add("SPELL_LEVEL", level).Add("LEVELS_TURNED", turned)
                .Add("PARTIAL", partial).Add("TAG", tag).Fire()) return plain;

        // Both have it: the turnings resonate.
        if (caster is Creature other && !Off(w, other) && Left(w, other) > 0)
        {
            int roll = dice.Roll(100);
            Say(w, target, other, roll <= 70 ? "The spell turnings resonate: the spell drains away."
                : roll <= 80 ? "The spell turnings resonate: the spell takes effect on both."
                : roll <= 97 ? "The spell turnings resonate: both stop working for a while."
                : "The spell turnings resonate and tear each other apart.");
            if (roll <= 70) return new();
            if (roll <= 80) return new() { new(info, 1f, GameObject.InvalidId, 0f), new(Back(w, caster, info), 1f, GameObject.InvalidId, 0f) };
            if (roll <= 97)
            {
                int until = (int)Math.Ceiling(w.GameTime + 60 * (dice.Roll(4)));
                target.Locals.Ints[LocalOff] = other.Locals.Ints[LocalOff] = until;
                return plain;
            }
            Clear(target);
            Clear(other);
            return new();
        }

        // The pool pays.
        if (target.Locals.Ints.ContainsKey(LocalOne) || left - turned <= 0) Clear(target);
        else target.Locals.Ints[LocalLevels] = left - turned;

        var back = Back(w, caster, info);
        if (!partial)
        {
            Say(w, target, caster, "The spell is turned back on its caster.");
            return new() { new(back, 1f, GameObject.InvalidId, 0f) };
        }
        // In part: damage is shared out, the rest falls on one of the two.
        float through = (level - turned) / (float)level;
        Say(w, target, caster, "The spell is turned back in part.");
        bool onTarget = dice.Roll(100) <= (int)MathF.Round(through * 100);
        return onTarget
            ? new() { new(info, through, caster.Id, 1f - through) }
            : new() { new(back, 1f - through, target.Id, through) };
    }

    /// <summary>
    /// Request 615: fork_reflect.2da (Feat, Chance): a creature with the feat (and a use of it left: fork_feat_uses gives the uses a day,
    /// as Spell Reflection's 1 + Dex modifier) sends a spell aimed at it alone back on its caster, a use spent. Chance is the percent
    /// that it works (default 100). The same spells as turning take: not touch spells, not areas. Under both rule sets.
    /// </summary>
    static List<Landing>? Reflects(World w, Creature target, GameObject caster, SpellCastInfo info, Combat.IDice dice)
    {
        var t = w.Resources.TwoDA(ReflectTable);
        for (int row = 0; row < t.RowCount; row++)
        {
            if (t.GetInt(row, "Feat", -1) is not (>= 0 and var feat) || !CreatureRules.HasFeat(w, target, feat)) continue;
            int chance = t.GetInt(row, "Chance", 100);
            CreatureRules.AdjustFeatUses(w, target, feat, -1);
            if (chance < 100 && dice.Roll(100) > chance) continue;
            Say(w, target, caster, "The spell is reflected back on its caster.");
            return new() { new(Back(w, caster, info), 1f, GameObject.InvalidId, 0f) };
        }
        return null;
    }

    public const string ReflectTable = "fork_reflect";

    /// <summary>The same cast, aimed at its caster.</summary>
    static SpellCastInfo Back(World w, GameObject caster, SpellCastInfo info)
    {
        var copy = info.Copy();
        copy.Target = caster.Id;
        copy.TargetLocation = caster.Location;
        copy.Turned = true;
        return copy;
    }

    static void Say(World w, Creature target, GameObject caster, string text)
    {
        if (target.IsPC) w.Output?.SendMessage(target, text);
        if (caster is Creature { IsPC: true } c && c != target) w.Output?.SendMessage(c, text);
    }
}
