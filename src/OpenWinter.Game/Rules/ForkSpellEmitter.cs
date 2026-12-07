using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A spell that comes out of another creature or object than its caster (a fork addition under both rule sets):
/// Races of the Wild p.109 animal and plant conduits, a familiar delivering touch spells (PHB 3.5 p.53), and the like.
/// <para>
/// A script names the caster's emitter: the object, how many spells it carries, how long it lasts, whose senses
/// find the target and a tag. The caster still pays the action, the slot, concentration and spell failure, and the
/// caster level, DC and metamagic are the caster's. The caster needs a clear line to the emitter; range and the line
/// to the target are measured from the emitter, the projectile leaves from it and cones and lines start at it. A
/// spell of personal range, one aimed at the caster, an item's spell and a faked cast are cast as ever and use nothing.
/// </para>
/// <para>
/// A touch-range spell is held by the emitter (PHB p.176 holding the charge) unless its target is within its reach
/// already: a creature delivers it to the first creature it hits in melee, an object to the first creature that
/// comes up against it. One charge per holder; a new one replaces the old.
/// </para>
/// Emitters and held charges are short-lived and are not saved.
/// </summary>
public static class ForkSpellEmitter
{
    /// <summary>NWNX event on the caster as a spell is about to go through its emitter: EMITTER, SPELL_ID, TARGET, TOUCH, TAG. Skipping it casts the spell from the caster and uses nothing.</summary>
    public const string Event = "OW_ON_SPELL_EMITTER";
    /// <summary>NWNX event on the caster as its emitter ends: EMITTER, TAG, REASON (used, expired, gone, cleared, replaced, far).</summary>
    public const string EndEvent = "OW_ON_SPELL_EMITTER_END";
    /// <summary>NWNX event on the holder as a held charge goes off: CASTER, SPELL_ID, TARGET, TAG. Skipping it keeps the charge.</summary>
    public const string ChargeEvent = "OW_ON_HELD_CHARGE";

    /// <summary>How close a creature comes to an object to touch it, and how far a holder reaches without moving.</summary>
    public const float Reach = 2.5f;

    /// <summary>
    /// Request 518: an emitter creature that stays the caster's link only within a range: its own int <see cref="LinkRangeLocal"/> (metres; the
    /// range a psicrystal's master reaches through it, a mile, when unset: XPH p.22), beyond which the emitter ends (reason "far").
    /// </summary>
    public const string LinkRangeLocal = "OW_LINK_RANGE";
    public const int Mile = 1609;

    /// <summary>The distance in metres the caster can reach its emitter at; null for any emitter with no such limit.</summary>
    public static int? LinkRange(World w, GameObject emitter, GameObject caster)
    {
        if (emitter is not Creature c) return null;
        if (c.Locals.Ints.GetValueOrDefault(LinkRangeLocal) is > 0 and var said) return said;
        return ForkPsicrystal.MasterOf(w, c) == caster ? Mile : null;
    }

    public sealed class Channel
    {
        public uint Emitter;
        public int Uses;
        /// <summary>Game time it ends at; 0 for none.</summary>
        public double Until;
        /// <summary>The emitter finds the target with its own senses (an animal); otherwise the caster must see it (a plant).</summary>
        public bool EmitterSenses;
        public string Tag = "";
    }

    public sealed class Charge
    {
        public uint Caster;
        public SpellCastInfo Info = null!;
        public string? Script;
        public string Tag = "";
        /// <summary>A power's charge: its script is run as a power's.</summary>
        public bool Power;
    }

    sealed class State
    {
        public readonly Dictionary<uint, Channel> Channels = new();
        public readonly Dictionary<uint, Charge> Charges = new();
        public bool Watching;
    }

    static readonly ConditionalWeakTable<World, State> _states = new();
    static State Of(World w) => _states.GetValue(w, static _ => new State());

    // ------------------------------------------------------------------ the emitter

    /// <summary>Names the caster's emitter, in place of any it had. uses below 1 count as 1; seconds 0: no time limit.</summary>
    public static bool Set(World w, GameObject caster, GameObject emitter, int uses, float seconds, bool emitterSenses, string tag)
    {
        if (emitter == caster || emitter is not (Creature or Placeable) || emitter.IsDestroyed) return false;
        End(w, caster, "replaced");
        Of(w).Channels[caster.Id] = new Channel
        {
            Emitter = emitter.Id, Uses = Math.Max(1, uses), Until = seconds > 0 ? w.GameTime + seconds : 0, EmitterSenses = emitterSenses, Tag = tag,
        };
        return true;
    }

    /// <summary>The caster's emitter, or null: one whose time ran out, or whose object is gone, dead or in another area, ends here.</summary>
    public static Channel? Get(World w, GameObject caster)
    {
        if (!Of(w).Channels.TryGetValue(caster.Id, out var ch)) return null;
        if (ch.Until > 0 && w.GameTime >= ch.Until) { End(w, caster, "expired"); return null; }
        if (w.Get(ch.Emitter) is not { IsDestroyed: false } e || e is Creature { IsDead: true } || e.Area == null || e.Area != caster.Area)
        {
            End(w, caster, "gone");
            return null;
        }
        if (LinkRange(w, e, caster) is { } range && Vector2.Distance(new(e.Position.X, e.Position.Y), new(caster.Position.X, caster.Position.Y)) > range)
        {
            End(w, caster, "far");
            return null;
        }
        return ch;
    }

    /// <summary>Ends the caster's emitter; with a tag, only that one. True when one ended.</summary>
    public static bool Clear(World w, GameObject caster, string tag = "") =>
        Of(w).Channels.TryGetValue(caster.Id, out var ch) && (tag.Length == 0 || ch.Tag == tag) && End(w, caster, "cleared");

    static bool End(World w, GameObject caster, string reason)
    {
        if (!Of(w).Channels.Remove(caster.Id, out var ch)) return false;
        NwnxEvent.Begin(w, EndEvent, caster)?.Add("EMITTER", w.Get(ch.Emitter)).Add("TAG", ch.Tag).Add("REASON", reason).Fire();
        return true;
    }

    /// <summary>
    /// A cast is starting. Null emitter and null refusal: cast as ever. An emitter: the spell goes through it. A
    /// refusal: the cast cannot be made through the emitter the caster has (nothing is spent).
    /// </summary>
    public static (GameObject? Emitter, string? Refusal) Begin(World w, GameObject caster, int spell, GameObject? target, Vector3 aim, float range)
    {
        if (Get(w, caster) is not { } ch || w.Get(ch.Emitter) is not { } emitter) return default;
        string code = SpellTable.Table(w).Get(spell, "Range").Trim().ToUpperInvariant();
        if (code is "P" or "" || target == caster) return default;
        bool touch = code == "T";
        var ev = NwnxEvent.Begin(w, Event, caster);
        if (ev != null && ev.Add("EMITTER", emitter).Add("SPELL_ID", spell).Add("TARGET", target).Add("TOUCH", touch).Add("TAG", ch.Tag).Fire()) return default;

        bool channel = ch.Tag == ForkPsicrystal.ChannelTag && emitter is Creature own && ForkPsicrystal.MasterOf(w, own) == caster;
        if (!channel && !LineOfSight.Between(w, caster, emitter)) return (null, "You have no clear line to the one your spell is to come from.");
        if (target == emitter || touch) return (emitter, null);      // a touch spell is held: no range to keep
        var from = emitter.Position;
        if (Vector2.Distance(new(from.X, from.Y), new(aim.X, aim.Y)) > range + 0.5f) return (null, "The target is out of range of the one your spell is to come from.");
        if (emitter.Area is { } area && !LineOfSight.Clear(w, area, from, aim)) return (null, "Nothing leads from the one your spell is to come from to the target.");
        if (target != null)
        {
            var eyes = ch.EmitterSenses && emitter is Creature beast ? beast : caster as Creature;
            if (eyes != null && !Combat.CombatVision.CanSee(w, eyes, target)) return (null, "The target cannot be seen.");
        }
        return (emitter, null);
    }

    /// <summary>A spell went out through the emitter: one use the fewer.</summary>
    public static void Used(World w, GameObject caster)
    {
        if (Of(w).Channels.TryGetValue(caster.Id, out var ch) && --ch.Uses <= 0) End(w, caster, "used");
    }

    // ------------------------------------------------------------------ held charges

    /// <summary>The holder takes the charge of a touch spell, in place of any it held.</summary>
    public static void Hold(World w, GameObject holder, GameObject caster, SpellCastInfo info, string? script, string tag, bool power = false)
    {
        var s = Of(w);
        s.Charges[holder.Id] = new Charge { Caster = caster.Id, Info = info, Script = script, Tag = tag, Power = power };
        if (holder is Creature { IsPC: true } pc) w.Output?.SendMessage(pc, "You hold the charge of a spell.");
        if (!s.Watching) { s.Watching = true; w.After(0.5, () => Watch(w), persist: false); }
    }

    public static Charge? Held(World w, GameObject holder)
    {
        var s = Of(w);
        if (!s.Charges.TryGetValue(holder.Id, out var c)) return null;
        if (w.Get(c.Caster) is { IsDestroyed: false }) return c;
        s.Charges.Remove(holder.Id);
        return null;
    }

    /// <summary>The charge is lost. True when there was one.</summary>
    public static bool Drop(World w, GameObject holder) => Of(w).Charges.Remove(holder.Id);

    /// <summary>The holder touches the target: the spell takes effect on it, as its caster's. False with no charge, or when a script kept it.</summary>
    public static bool Deliver(World w, GameObject holder, GameObject target)
    {
        if (Held(w, holder) is not { } c || w.Get(c.Caster) is not { } caster) return false;
        var ev = NwnxEvent.Begin(w, ChargeEvent, holder);
        if (ev != null && ev.Add("CASTER", caster).Add("SPELL_ID", c.Info.SpellId).Add("TARGET", target).Add("TAG", c.Tag).Fire()) return false;
        Of(w).Charges.Remove(holder.Id);
        var info = c.Info.Copy();
        info.Target = target.Id;
        info.TargetLocation = target.Location;
        info.Emitter = holder.Id;
        w.System<SpellSystem>().RunImpact(caster, info, impactScript: c.Script, power: c.Power);
        return true;
    }

    /// <summary>Request 735-3: the tag of a charge a caster holds itself; creature int local that makes its next touch spell one.</summary>
    public const string SelfTag = "channel", HoldLocal = "OW_HOLD_TOUCH";

    /// <summary>
    /// Whether the caster keeps this touch spell instead of delivering it (PHB p.141, holding the charge; tabletop rules): it has
    /// OW_HOLD_TOUCH, or it aimed a harmful touch spell at itself.
    /// </summary>
    public static bool Keeps(World w, Creature caster, int spell, uint target)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return false;
        var table = Spells.SpellTable.Table(w);
        if (!table.Get(spell, "Range").Trim().Equals("T", StringComparison.OrdinalIgnoreCase)) return false;
        if (caster.Locals.Ints.GetValueOrDefault(HoldLocal) > 0)
        {
            caster.Locals.Ints.Remove(HoldLocal);
            return true;
        }
        return target == caster.Id && table.GetInt(spell, "HostileSetting", 0) == 1;
    }

    /// <summary>
    /// A melee hit: the attacker delivers the charge it holds. One it holds itself goes only with a bare hand, a natural weapon or a
    /// weapon that counts as one (a grafted weapon).
    /// </summary>
    public static void Hit(World w, GameObject attacker, GameObject target, bool natural = true)
    {
        if (!_states.TryGetValue(w, out var s) || s.Charges.Count == 0 || target is not Creature { IsDead: false }) return;
        if (!natural && Held(w, attacker) is { Tag: SelfTag }) return;
        Deliver(w, attacker, target);
    }

    /// <summary>Objects holding a charge give it to the first creature that comes up against them.</summary>
    static void Watch(World w)
    {
        var s = Of(w);
        foreach (var (id, _) in s.Charges.ToList())
        {
            if (w.Get(id) is not { IsDestroyed: false, Area: { } area } holder || holder is Creature { IsDead: true } || Held(w, holder) == null) { s.Charges.Remove(id); continue; }
            if (holder is Creature) continue;
            var near = area.Objects.OfType<Creature>().Where(c => !c.IsDead && Vector3.Distance(c.Position, holder.Position) <= Reach)
                .OrderBy(c => Vector3.Distance(c.Position, holder.Position)).FirstOrDefault();
            if (near != null) Deliver(w, holder, near);
        }
        if (s.Charges.Count == 0) { s.Watching = false; return; }
        w.After(0.5, () => Watch(w), persist: false);
    }
}
