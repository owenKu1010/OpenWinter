using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A spell stored on a creature that the engine lets off when a condition comes true (a fork addition under both
/// rule sets): PHB 3.5 p.213 Contingency, DMG p.196 the conjurer's contingent conjuration, and the like.
/// <para>
/// A script stores it after the spell was paid for: the spell, the class and level it was cast at, the caster level,
/// DC and metamagic of that casting, where it goes (the creature itself, or a place), a tag, how long it keeps and a
/// condition with a number. One spell per tag: a new one replaces the old. When the condition comes true the spell
/// takes effect at once as the creature's own, with what it was stored with: no action, no attack of opportunity, no
/// slot, and it is gone.
/// </para>
/// <para>
/// Conditions: 1 hit points at or below N percent; 2 attacked in melee; 3 another's spell aimed at it; 4 in combat;
/// 5 knocked down, asleep or dying; 6 grappled; 7 charmed, confused, frightened, dominated, paralysed, dazed or
/// stunned; 8 none (only let off by script). Attacks and spells are seen as they happen, the rest within a second.
/// </para>
/// It is kept in the creature's locals, so it is saved with it and goes with it between areas and servers. Rest and
/// death do not end it (the book gives it a duration and nothing else); a dead creature's does not go off.
/// </summary>
public static class ForkContingency
{
    public const int HitPointsBelow = 1, MeleeAttacked = 2, SpellAimed = 3, InCombat = 4, Down = 5, Grappled = 6, Controlled = 7, Manual = 8;
    public const string LocalTags = "OW_CONT_TAGS", LocalPrefix = "OW_CONT_";
    /// <summary>NWNX event on the creature as its stored spell is about to go off: TAG, SPELL_ID, CONDITION (0 when let off by script). Skipping it keeps the spell.</summary>
    public const string Event = "OW_ON_CONTINGENCY";
    public const string DefaultTag = "contingency";

    public sealed class Entry
    {
        public string Tag = DefaultTag;
        public int Spell = -1, Class = -1, SpellLevel = -1, CasterLevel, SaveDC = -1, MetaMagic, Condition = Manual, Value;
        /// <summary>Game time it is lost at; 0 for none.</summary>
        public int Until;
        /// <summary>It goes to a place rather than the creature: the area's object id and the point.</summary>
        public bool AtPlace;
        public uint Area = GameObject.InvalidId;
        public Vector3 Position;

        public string Text() => string.Join('|', new[]
        {
            Spell, Class, SpellLevel, CasterLevel, SaveDC, MetaMagic, Condition, Value, Until, AtPlace ? 1 : 0, (long)Area,
        }.Select(v => v.ToString(CultureInfo.InvariantCulture)).Concat(new[] { Position.X, Position.Y, Position.Z }.Select(f => f.ToString("R", CultureInfo.InvariantCulture))));

        public static Entry? Parse(string tag, string text)
        {
            var p = text.Split('|');
            if (p.Length < 14) return null;
            long I(int i) => long.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : 0;
            float F(int i) => float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;
            return new Entry
            {
                Tag = tag, Spell = (int)I(0), Class = (int)I(1), SpellLevel = (int)I(2), CasterLevel = (int)I(3), SaveDC = (int)I(4), MetaMagic = (int)I(5),
                Condition = (int)I(6), Value = (int)I(7), Until = (int)I(8), AtPlace = I(9) != 0, Area = (uint)I(10), Position = new Vector3(F(11), F(12), F(13)),
            };
        }
    }

    static string Clean(string tag) => tag.Length == 0 ? DefaultTag : tag.Replace("|", "");

    /// <summary>The tags of the spells stored on the creature.</summary>
    public static List<string> Tags(GameObject c) =>
        (c.Locals.Strings.GetValueOrDefault(LocalTags) ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();

    /// <summary>Stores the spell, in place of one of the same tag. seconds 0: it keeps until used.</summary>
    public static bool Store(World w, Creature c, Entry e, float seconds)
    {
        if (e.Spell < 0 || e.Condition is < HitPointsBelow or > Manual) return false;
        e.Tag = Clean(e.Tag);
        e.Until = seconds > 0 ? (int)Math.Ceiling(w.GameTime + seconds) : 0;
        var tags = Tags(c);
        if (!tags.Contains(e.Tag)) tags.Add(e.Tag);
        c.Locals.Strings[LocalTags] = string.Join('|', tags);
        c.Locals.Strings[LocalPrefix + e.Tag] = e.Text();
        _known.Remove(w);           // the next look counts this creature in
        return true;
    }

    /// <summary>The spell stored under the tag; null with none, or one whose time ran out (it is lost here).</summary>
    public static Entry? Get(World w, GameObject c, string tag)
    {
        tag = Clean(tag);
        if (c.Locals.Strings.GetValueOrDefault(LocalPrefix + tag) is not { } text) return null;
        var e = Entry.Parse(tag, text);
        if (e == null || e.Until > 0 && w.GameTime >= e.Until) { Remove(c, tag); return null; }
        return e;
    }

    /// <summary>Loses the stored spell of that tag, or every one with "". True when one was lost.</summary>
    public static bool Clear(GameObject c, string tag)
    {
        if (tag.Length != 0) return Remove(c, Clean(tag));
        bool any = false;
        foreach (string t in Tags(c)) any |= Remove(c, t);
        return any;
    }

    static bool Remove(GameObject c, string tag)
    {
        bool had = c.Locals.Strings.Remove(LocalPrefix + tag);
        var tags = Tags(c);
        if (tags.Remove(tag))
        {
            if (tags.Count == 0) c.Locals.Strings.Remove(LocalTags);
            else c.Locals.Strings[LocalTags] = string.Join('|', tags);
        }
        return had;
    }

    /// <summary>Lets the stored spell off now. condition 0: a script's word. False with none, a dead creature, or when a script kept it.</summary>
    public static bool Fire(World w, Creature c, string tag, int condition = 0)
    {
        if (Get(w, c, tag) is not { } e || c.IsDead || c.Area == null) return false;
        var ev = NwnxEvent.Begin(w, Event, c);
        if (ev != null && ev.Add("TAG", e.Tag).Add("SPELL_ID", e.Spell).Add("CONDITION", condition).Fire()) return false;
        Remove(c, e.Tag);
        bool place = e.AtPlace && w.Get(e.Area) is Areas.Area;
        var info = new SpellCastInfo
        {
            SpellId = e.Spell,
            CasterLevel = Math.Max(1, e.CasterLevel > 0 ? e.CasterLevel : SpellSlots.CheatCasterLevel(w, c, e.Spell)),
            MetaMagic = e.MetaMagic,
            SaveDC = e.SaveDC > 0 ? e.SaveDC : -1,
            ClassType = e.Class >= 0 ? e.Class : NwRules.ClassInvalid,
            SpellLevel = e.SpellLevel >= 0 ? e.SpellLevel : SpellTable.Innate(w, e.Spell),
            Instant = true,
            Target = place ? GameObject.InvalidId : c.Id,
            TargetLocation = place ? new Location(e.Area, e.Position, c.Location.FacingDegrees) : c.Location,
        };
        if (c.IsPC) w.Output?.SendMessage(c, "Your stored spell goes off.");
        w.System<SpellSystem>().RunImpact(c, info);
        return true;
    }

    // ------------------------------------------------------------------ what sets them off

    /// <summary>Lets off every stored spell of the creature that waits on this condition.</summary>
    static void Trip(World w, Creature c, int condition)
    {
        foreach (string tag in Tags(c))
            if (Get(w, c, tag) is { } e && e.Condition == condition && Holds(w, c, e)) Fire(w, c, tag, condition);
    }

    static bool Holds(World w, Creature c, Entry e) => e.Condition switch
    {
        HitPointsBelow => c.CurrentHitPoints * 100 <= Math.Max(1, c.MaxHitPoints) * Math.Clamp(e.Value, 0, 100),
        MeleeAttacked or SpellAimed => true,
        InCombat => c.InCombat,
        Down => c.CurrentHitPoints <= 0 || Has(c, CombatK.EffectKnockdown, CombatK.EffectSleep),
        Grappled => c.Locals.Ints.GetValueOrDefault(GrappleSystem.PrcLocal) != 0,
        Controlled => Has(c, CombatK.EffectCharmed, CombatK.EffectConfused, CombatK.EffectFrightened, CombatK.EffectDominated, CombatK.EffectParalyze,
            CombatK.EffectDazed, CombatK.EffectStunned),
        _ => false,
    };

    static bool Has(Creature c, params int[] types)
    {
        foreach (var e in c.Effects) if (Array.IndexOf(types, e.Type) >= 0) return true;
        return false;
    }

    /// <summary>A melee attack is made at the creature (hit or miss).</summary>
    public static void Attacked(World w, GameObject target)
    {
        if (target is Creature c && c.Locals.Strings.ContainsKey(LocalTags)) Trip(w, c, MeleeAttacked);
    }

    /// <summary>A spell is about to take effect on the creature it is aimed at.</summary>
    public static void Aimed(World w, GameObject caster, SpellCastInfo info)
    {
        if (info.Target != caster.Id && w.Get(info.Target) is Creature c && c.Locals.Strings.ContainsKey(LocalTags)) Trip(w, c, SpellAimed);
    }

    // The creatures that carry a stored spell, found again every so often (a load, a new arrival) and whenever one is stored.
    sealed class Known { public readonly List<uint> Ids = new(); public double Until; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, Known> _known = new();

    /// <summary>The conditions that are states rather than events: looked at once a second.</summary>
    public static void Poll(World w)
    {
        if (!_known.TryGetValue(w, out var known) || known.Until <= w.Time)
        {
            known = new Known { Until = w.Time + 10 };
            foreach (var o in w.AllObjects)
                if (o is Creature && o.Locals.Strings.ContainsKey(LocalTags)) known.Ids.Add(o.Id);
            _known.AddOrUpdate(w, known);
        }
        foreach (uint id in known.Ids)
        {
            if (w.Get(id) is not Creature { IsDead: false, Area: not null } c) continue;
            foreach (string tag in Tags(c))
                if (Get(w, c, tag) is { } e && e.Condition is HitPointsBelow or InCombat or Down or Grappled or Controlled && Holds(w, c, e))
                    Fire(w, c, tag, e.Condition);
        }
    }
}
