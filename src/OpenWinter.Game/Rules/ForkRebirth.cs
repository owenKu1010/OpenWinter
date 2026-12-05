using System.Numerics;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 354 ①: a creature bound to a phylactery that is destroyed rises again in a new body after some days (the lich's
/// phylactery: MM p.167, Libris Mortis). The book rules only (<see cref="ForkRaceGaps.Tabletop"/>); under the classic
/// rules nothing happens and a script keeps doing it its own way. Creatures only, never a player's character: a player's
/// lich rises again by the module's own script (the engine doesn't swap a player's body).
/// <list type="bullet">
/// <item>Bound by <see cref="Bind"/> (OW_SetRebirth): the creature's string local <see cref="AnchorLocal"/> = the tag of the
/// object that holds its life (a placeable, an item lying in an area or carried, anything with a tag), and
/// <see cref="DaysLocal"/> = the dice of the days (default 1d10).</item>
/// <item>When it dies with that object in the world, its corpse stays (it never decays) and <see cref="AtLocal"/> = the
/// calendar time (ms, as text) it comes back at. Its things stay on the corpse.</item>
/// <item>When the time is up, with the object still there, a copy of the corpse as it was stands up by the object (or by
/// whoever carries it): a new body, full hit points, nothing carried, the same variables (still bound), and raises
/// <see cref="Event"/> (OW_ON_REBIRTH on the new body: CORPSE, ANCHOR) for the script's looks and words. The corpse is
/// no longer bound.</item>
/// <item>With the object destroyed first (or none left), or the corpse raised or gone, nothing comes back; the object's
/// destruction is its own business (a placeable's hit points, a script's DestroyObject).</item>
/// </list>
/// </summary>
public sealed class ForkRebirth : IWorldSystem
{
    public const string AnchorLocal = "OW_REBIRTH_ANCHOR", DaysLocal = "OW_REBIRTH_DAYS", AtLocal = "OW_REBIRTH_AT", Event = "OW_ON_REBIRTH";
    public const string DefaultDays = "1d10";
    public const int Done = 1, Classic = 2, Refused = 3;
    const float Every = 1f, FindEvery = 5f;

    readonly World _w;
    readonly HashSet<uint> _pending = [];
    float _wait, _find;

    public ForkRebirth(World w) => _w = w;

    /// <summary>Binds <paramref name="c"/> to the object tagged <paramref name="anchorTag"/>; empty clears it. Done, Classic (the book rules are off: bound all the same, nothing rises) or Refused (a player's character).</summary>
    public static int Bind(World w, Creature c, string anchorTag, string days = DefaultDays)
    {
        if (c.IsPC || c.Player != null) return Refused;
        if (anchorTag.Length == 0) { c.Locals.Strings.Remove(AnchorLocal); c.Locals.Strings.Remove(DaysLocal); }
        else
        {
            c.Locals.Strings[AnchorLocal] = anchorTag;
            c.Locals.Strings[DaysLocal] = days.Length == 0 ? DefaultDays : days;
        }
        c.Locals.Touch(AnchorLocal);
        c.Locals.Touch(DaysLocal);
        return ForkRaceGaps.Tabletop(w) ? Done : Classic;
    }

    /// <summary>The object that holds the life of a creature bound to <paramref name="tag"/> (the first alive one), or null.</summary>
    public static GameObject? Anchor(World w, string tag) =>
        tag.Length == 0 ? null : w.ByTag(tag).FirstOrDefault(o => !o.IsDestroyed && o is not Creature { IsDead: true } && Where(w, o) != null);

    /// <summary>Where an object is for this: its own place, or its carrier's.</summary>
    static GameObject? Where(World w, GameObject o)
    {
        for (int hops = 0; hops < 4 && o != null; hops++)
        {
            if (o.Area != null) return o;
            o = o is Item { Possessor: not GameObject.InvalidId } item ? w.Get(item.Possessor)! : null!;
        }
        return null;
    }

    /// <summary>A bound creature has died: its corpse stays, and the day it comes back is noted.</summary>
    public static void Died(World w, Creature c)
    {
        if (c.IsPC || c.Player != null || !ForkRaceGaps.Tabletop(w)) return;
        if (!c.Locals.Strings.TryGetValue(AnchorLocal, out var tag) || Anchor(w, tag) == null) return;
        c.Locals.Strings.TryGetValue(DaysLocal, out var dice);
        int days = Math.Max(1, ForkGraft.Roll(string.IsNullOrWhiteSpace(dice) ? DefaultDays : dice));
        c.IsDestroyable = false;                                   // the corpse stays: it is what the new body is made from
        c.Locals.Strings[AtLocal] = (w.Clock.TotalMs + days * 24L * w.Clock.HourMs).ToString();
        c.Locals.Touch(AtLocal);
        w.System<ForkRebirth>()._pending.Add(c.Id);
    }

    static long Due(Creature c) => c.Locals.Strings.TryGetValue(AtLocal, out var s) && long.TryParse(s, out long due) ? due : 0;

    /// <summary>Hours until the corpse's creature comes back (rounded up); 0 for one that isn't waiting.</summary>
    public static int Hours(World w, Creature corpse) =>
        Due(corpse) is > 0 and var due ? (int)Math.Max(1, (due - w.Clock.TotalMs + w.Clock.HourMs - 1) / w.Clock.HourMs) : 0;

    /// <summary>Ends the waiting (a ritual that breaks the bond, a script's own turn): the corpse is no longer bound. False: it wasn't waiting.</summary>
    public static bool Cancel(World w, Creature corpse)
    {
        bool was = corpse.Locals.Strings.Remove(AtLocal);
        corpse.Locals.Strings.Remove(AnchorLocal);
        w.System<ForkRebirth>()._pending.Remove(corpse.Id);
        return was;
    }

    public void Step(float dt)
    {
        if ((_find -= dt) <= 0)
        {
            _find = FindEvery;
            foreach (var c in _w.AllObjects.OfType<Creature>())
                if (c.IsDead && c.Locals.Strings.ContainsKey(AtLocal)) _pending.Add(c.Id);
        }
        if (_pending.Count == 0 || (_wait -= dt) > 0) return;
        _wait = Every;
        foreach (uint id in _pending.ToList())
        {
            if (_w.Get<Creature>(id) is not { IsDead: true } corpse || !corpse.Locals.Strings.ContainsKey(AtLocal)) { _pending.Remove(id); continue; }
            if (_w.Clock.TotalMs < Due(corpse)) continue;
            _pending.Remove(id);
            Rise(corpse);
        }
    }

    void Rise(Creature corpse)
    {
        corpse.Locals.Strings.TryGetValue(AnchorLocal, out var tag);
        var anchor = Anchor(_w, tag ?? "");
        corpse.Locals.Strings.Remove(AtLocal);
        if (anchor == null || Where(_w, anchor) is not { Area: { } area } at) { corpse.Locals.Strings.Remove(AnchorLocal); return; }   // the phylactery is gone: it stays dead
        var spot = new Location(area.Id, at.Position + new Vector3(0.8f, 0, 0), at.FacingDegrees);
        if (_w.Inventory.CopyObject(corpse, spot, null, corpse.Tag, copyLocalState: true) is not Creature body) return;
        corpse.Locals.Strings.Remove(AnchorLocal);                // the old one is no longer bound; the new one is
        body.Locals.Strings.Remove(AtLocal);
        body.IsDead = false;
        foreach (var item in body.Equipment.Where(kv => EquipSlot.Index(kv.Key) < 14).Select(kv => kv.Value).Concat(body.Inventory).ToList())
            _w.Destroy(item);
        foreach (var slot in body.Equipment.Keys.Where(s => EquipSlot.Index(s) < 14).ToList()) body.Equipment.Remove(slot);
        body.Inventory.Clear();
        body.Gold = 0;
        body.CurrentHitPoints = body.MaxHitPoints;
        _w.MarkChanged(body);
        NwnxEvent.Begin(_w, Event, body)?.Add("CORPSE", corpse).Add("ANCHOR", anchor).Fire();
    }
}
