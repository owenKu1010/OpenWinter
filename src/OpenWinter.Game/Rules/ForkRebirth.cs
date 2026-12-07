using System.Numerics;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 354 ①: a creature bound to a phylactery that is destroyed rises again in a new body after some days (the lich's
/// phylactery: MM p.167, Libris Mortis). The book rules only (<see cref="ForkRaceGaps.Tabletop"/>); under the classic
/// rules nothing happens and a script keeps doing it its own way. A player's character (request 672) keeps its own body and
/// things: it stays dead until the time is up, then is raised where the binding says, with full hit points (one hit point for a
/// coffin's Hours, MM p.253). Respawned or raised before that, nothing more happens. with the rule PlayerQuickRebirth chosen its optional PCShortHours is the wait instead. fork_rebirth's optional PCHours is the
/// game hours a player's character waits instead of the days or Hours.
/// <list type="bullet">
/// <item>Bound by <see cref="Bind"/> (OW_SetRebirth): the creature's string local <see cref="AnchorLocal"/> = the tag of the
/// object that holds its life (a placeable, an item lying in an area or carried, anything with a tag), and
/// <see cref="DaysLocal"/> = the dice of the days (default 1d10; a "w" on the end counts weeks). Several objects may share the
/// tag (a dry lich's five canopic jars): one left is enough.</item>
/// <item>When it dies with that object in the world, its corpse stays (it never decays) and <see cref="AtLocal"/> = the
/// calendar time (ms, as text) it comes back at. Its things stay on the corpse.</item>
/// <item>When the time is up, with the object still there, a copy of the corpse as it was stands up by the object (or by
/// whoever carries it): a new body, full hit points, nothing carried, the same variables (still bound), and raises
/// <see cref="Event"/> (OW_ON_REBIRTH on the new body: CORPSE, ANCHOR) for the script's looks and words. The corpse is
/// no longer bound.</item>
/// <item>With the object destroyed first (or none left), or the corpse raised or gone, nothing comes back; the object's
/// destruction is its own business (a placeable's hit points, a script's DestroyObject).</item>
/// </list>
/// <para>
/// Request 533c, the same rule without an object (a ghost, MM p.147: "Rejuvenation": a destroyed ghost returns 2d4 days later
/// unless it fails a level check, 1d20 + its Hit Dice against DC 16, back at the place it haunts). A creature is bound this way by
/// its own integer local <see cref="FreeLocal"/> = 1 (<see cref="BindFree"/>, OW_SetRevenant), or by a template it carries that a
/// row of <c>fork_rebirth.2da</c> names. Then, when it dies, the check is rolled (a failed one: it simply dies, nothing waits);
/// the corpse stays and the day is noted as before; the new body stands where its <see cref="HomeLocal"/> (the tag of any object:
/// a waypoint, a grave) is, or else where the corpse lies. <c>fork_rebirth.2da</c> columns: Template (a fork_template Label), Days
/// (dice; empty = 1d10), DC (the level check; empty or 0 = none), Anchor (the tag of the object that holds its life, "{tag}" is the
/// creature's own tag: "{tag}_phylactery"; empty = no object, the ghost's way), Home (as <see cref="HomeLocal"/>). A creature's own
/// locals (<see cref="DaysLocal"/>, <see cref="DcLocal"/>, <see cref="HomeLocal"/>, <see cref="AnchorLocal"/>) win over its row.
/// </para>
/// </summary>
public sealed partial class ForkRebirth : IWorldSystem
{
    public const string AnchorLocal = "OW_REBIRTH_ANCHOR", DaysLocal = "OW_REBIRTH_DAYS", AtLocal = "OW_REBIRTH_AT", Event = "OW_ON_REBIRTH";
    public const string FreeLocal = "OW_REBIRTH_FREE", NoRebirthLocal = "OW_REBIRTH_NEVER", DcLocal = "OW_REBIRTH_DC", HomeLocal = "OW_REBIRTH_HOME", Table = "fork_rebirth";
    public const string DefaultDays = "1d10";
    public const int Done = 1, Classic = 2, Refused = 3;
    const float Every = 1f, FindEvery = 5f;

    readonly World _w;
    readonly HashSet<uint> _pending = [];
    float _wait, _find;

    public ForkRebirth(World w) => _w = w;

    /// <summary>Binds <paramref name="c"/> to the object tagged <paramref name="anchorTag"/>; empty clears it. Done or Classic (the book rules are off: bound all the same, nothing rises).</summary>
    public static int Bind(World w, Creature c, string anchorTag, string days = DefaultDays)
    {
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

    /// <summary>Binds <paramref name="c"/> without an object (the ghost's way): it comes back <paramref name="days"/> after dying if 1d20 + its Hit Dice reaches <paramref name="dc"/> (0 none), at <paramref name="homeTag"/>'s object or where it lay. <paramref name="days"/> empty clears the binding. Done or Classic as <see cref="Bind"/>.</summary>
    public static int BindFree(World w, Creature c, string days, int dc = 16, string homeTag = "")
    {
        if (days.Length == 0) { c.Locals.Ints.Remove(FreeLocal); c.Locals.Strings.Remove(DaysLocal); c.Locals.Ints.Remove(DcLocal); c.Locals.Strings.Remove(HomeLocal); }
        else
        {
            c.Locals.Ints[FreeLocal] = 1;
            c.Locals.Strings[DaysLocal] = days;
            c.Locals.Ints[DcLocal] = Math.Max(0, dc);
            if (homeTag.Length == 0) c.Locals.Strings.Remove(HomeLocal); else c.Locals.Strings[HomeLocal] = homeTag;
        }
        foreach (var local in new[] { FreeLocal, DaysLocal, DcLocal, HomeLocal }) c.Locals.Touch(local);
        return ForkRaceGaps.Tabletop(w) ? Done : Classic;
    }

    /// <summary>What a creature's death is to bring back: where from (an object's tag, or "" none), the dice of days, the level check, the home tag.</summary>
    sealed record Plan(string Anchor, string Days, int Dc, string Home, int Hours = 0, int PlayerHours = 0, bool Possesses = false);

    static Plan? PlanOf(World w, Creature c)
    {
        string anchor = c.Locals.Strings.GetValueOrDefault(AnchorLocal) ?? "", days = c.Locals.Strings.GetValueOrDefault(DaysLocal) ?? "";
        string home = c.Locals.Strings.GetValueOrDefault(HomeLocal) ?? "";
        bool free = c.Locals.Ints.GetValueOrDefault(FreeLocal) == 1;
        int dc = c.Locals.Ints.GetValueOrDefault(DcLocal), hours = 0, playerHours = 0;
        bool possesses = false;
        if (w.Resources.TwoDA(Table) is { RowCount: > 0 } ways && Array.IndexOf(ways.Columns, "Possess") >= 0)   // request 731 (3), whoever bound it
        {
            var taken = ForkTemplates.Of(c);
            for (int r = 0; r < ways.RowCount; r++)
                if (Cell(ways, r, "Possess") == "1" && taken.Contains(ways.Get(r, "Template").Trim(), StringComparer.OrdinalIgnoreCase)) possesses = true;
        }
        if (anchor.Length == 0 && !free && w.Resources.TwoDA(Table) is { RowCount: > 0 } rows)
        {
            var mine = ForkTemplates.Of(c);
            for (int r = 0; r < rows.RowCount; r++)
            {
                if (!mine.Contains(rows.Get(r, "Template").Trim(), StringComparer.OrdinalIgnoreCase)) continue;
                string a = Cell(rows, r, "Anchor").Replace("{tag}", c.Tag);
                if (days.Length == 0) days = Cell(rows, r, "Days");
                if (dc == 0 && int.TryParse(Cell(rows, r, "DC"), out int rowDc)) dc = Math.Max(0, rowDc);
                if (home.Length == 0) home = Cell(rows, r, "Home");
                if (int.TryParse(Cell(rows, r, "Hours"), out int rowHours)) hours = Math.Max(0, rowHours);   // 672: a vampire at its coffin
                if (int.TryParse(Cell(rows, r, "PCHours"), out int rowPc)) playerHours = Math.Max(0, rowPc);
                if (w.Pnp(PnpRule.PlayerQuickRebirth) && int.TryParse(Cell(rows, r, "PCShortHours"), out int rowShort) && rowShort > 0) playerHours = rowShort;   // request 701
                anchor = a;
                free = a.Length == 0;
                if (a.Length > 0 || free) break;
            }
            if (anchor.Length == 0 && !free) return null;
        }
        else if (anchor.Length == 0 && !free) return null;
        return new Plan(anchor, days.Length == 0 ? DefaultDays : days, dc, home, hours, playerHours, possesses && anchor.Length > 0);
    }

    static string Cell(Aurora.Formats.TwoDA t, int row, string column) =>
        Array.IndexOf(t.Columns, column) < 0 || t.Get(row, column).Trim() is var v && v == "****" ? "" : t.Get(row, column).Trim();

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
        bool player = c.IsPC || c.Player != null;
        EndProto(w, c);   // request 731 (3): it dies as itself
        if (player && c.Locals.Strings.Remove(AtLocal)) c.Locals.Touch(AtLocal);   // an earlier death's wait is over
        if (!ForkRaceGaps.Tabletop(w) || c.Locals.Ints.GetValueOrDefault(NoRebirthLocal) != 0)
        {
            if (player && c.Locals.Ints.Remove(NoRebirthLocal)) c.Locals.Touch(NoRebirthLocal);   // destroyed for good that time only; the player's character may yet be raised
            return;
        }
        if (PlanOf(w, c) is not { } plan) return;
        if (plan.Anchor.Length > 0)
        {
            if (Anchor(w, plan.Anchor) == null) return;
            c.Locals.Strings[AnchorLocal] = plan.Anchor;           // a row's "{tag}_phylactery" is the creature's from now on
        }
        else if (plan.Dc > 0 && ForkGraft.Roll("1d20") + ForkMonsterClass.HitDice(w, c) < plan.Dc) return;   // the level check failed: it is gone for good
        if (plan.Possesses)   // the spirit looks for a body from the next round on
        {
            if (!player) c.IsDestroyable = false;
            c.Locals.Strings[AtLocal] = (w.Clock.TotalMs + RoundMs).ToString();
            c.Locals.Touch(AtLocal);
            if (player) w.Output?.SendMessage(c, "Your spirit is in your phylactery, looking for a body.");
            w.System<ForkRebirth>()._pending.Add(c.Id);
            return;
        }
        string dice = plan.Days.Trim();
        bool weeks = dice.EndsWith('w') || dice.EndsWith('W');        // "1d6w": weeks (request 731 item 9, the dry lich's jars)
        int days = Math.Max(1, ForkGraft.Roll(weeks ? dice[..^1] : dice)) * (weeks ? 7 : 1);
        if (!player) c.IsDestroyable = false;                      // the corpse stays: it is what the new body is made from
        long wait = player && plan.PlayerHours > 0 ? plan.PlayerHours : plan.Hours > 0 ? plan.Hours : days * 24L;
        c.Locals.Strings[AtLocal] = (w.Clock.TotalMs + wait * w.Clock.HourMs).ToString();
        if (player) w.Output?.SendMessage(c, $"Your body will be restored in {wait} hours.");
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
        Unbind(corpse);
        w.System<ForkRebirth>()._pending.Remove(corpse.Id);
        return was;
    }

    public void Step(float dt)
    {
        if ((_find -= dt) <= 0)
        {
            _find = FindEvery;
            foreach (var c in _w.AllObjects.OfType<Creature>())
            {
                if (c.IsDead && c.Locals.Strings.ContainsKey(AtLocal)) _pending.Add(c.Id);
                if (c.Locals.Ints.ContainsKey(ProtoLocal)) _proto.Add(c.Id);
            }
            StepProto();
        }
        if (_pending.Count == 0 || (_wait -= dt) > 0) return;
        _wait = Every;
        foreach (uint id in _pending.ToList())
        {
            if (_w.Get<Creature>(id) is not { IsDead: true } corpse || !corpse.Locals.Strings.ContainsKey(AtLocal)) { _pending.Remove(id); continue; }
            if (_w.Clock.TotalMs < Due(corpse)) continue;
            _pending.Remove(id);
            if (PlanOf(_w, corpse) is { Possesses: true } spirit) { corpse.Locals.Strings.Remove(AtLocal); Seek(corpse, spirit); }
            else Rise(corpse);
        }
    }

    void Rise(Creature corpse)
    {
        var plan = PlanOf(_w, corpse);
        corpse.Locals.Strings.Remove(AtLocal);
        if (ForkSoulBind.IsBound(_w, corpse)) { corpse.Locals.Touch(AtLocal); return; }   // request 731 item 4: a destroyed or held soul comes back by no means
        GameObject? anchor = null, at;
        if (plan is { Anchor.Length: > 0 })
        {
            anchor = Anchor(_w, plan.Anchor);
            if (anchor == null || Where(_w, anchor) is not { Area: not null } place) { Unbind(corpse); return; }   // the phylactery is gone: it stays dead
            at = place;
        }
        else
        {
            at = plan is { Home.Length: > 0 } && Anchor(_w, plan.Home) is { } home && Where(_w, home) is { Area: not null } homePlace ? homePlace : corpse;
            if (at.Area == null) { Unbind(corpse); return; }
        }
        var spot = new Location(at.Area!.Id, at.Position + (at == corpse ? new Vector3(0.8f, 0, 0) : Vector3.Zero), at.FacingDegrees);
        Stand(corpse, spot, anchor);
    }

    /// <summary>The creature stands up at the spot: a player in its own body, another as a fresh copy of the corpse with nothing carried.</summary>
    Creature? Stand(Creature corpse, Location spot, GameObject? anchor, bool proto = false)
    {
        if (corpse.IsPC || corpse.Player != null)
        {
            HitPoints.Resurrect(_w, corpse);
            if (corpse.IsDead) return null;
            if (PlanOf(_w, corpse) is not { Hours: > 0 }) corpse.CurrentHitPoints = corpse.MaxHitPoints;
            if (spot.Position != corpse.Position || spot.Area != corpse.Area?.Id) _w.Jump(corpse, spot);
            _w.MarkChanged(corpse);
            var back = proto ? null : NwnxEvent.Begin(_w, Event, corpse)?.Add("CORPSE", corpse);
            if (anchor != null) back?.Add("ANCHOR", anchor);
            back?.Fire();
            return corpse;
        }
        if (_w.Inventory.CopyObject(corpse, spot, null, corpse.Tag, copyLocalState: true) is not Creature body) return null;
        Unbind(corpse);                                            // the old one is no longer bound; the new one is
        body.Locals.Strings.Remove(AtLocal);
        body.IsDead = false;
        foreach (var item in body.Equipment.Where(kv => EquipSlot.Worn(kv.Key)).Select(kv => kv.Value).Concat(body.Inventory).ToList())
            _w.Destroy(item);
        foreach (var slot in body.Equipment.Keys.Where(s => EquipSlot.Worn(s)).ToList()) body.Equipment.Remove(slot);
        body.Inventory.Clear();
        body.Gold = 0;
        body.CurrentHitPoints = body.MaxHitPoints;
        _w.MarkChanged(body);
        var ev = proto ? null : NwnxEvent.Begin(_w, Event, body)?.Add("CORPSE", corpse);
        if (anchor != null) ev?.Add("ANCHOR", anchor);
        ev?.Fire();
        return body;
    }

    static void Unbind(Creature corpse)
    {
        corpse.Locals.Strings.Remove(AnchorLocal);
        corpse.Locals.Ints.Remove(FreeLocal);
    }
}
