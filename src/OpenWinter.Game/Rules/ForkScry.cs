using System.Numerics;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 312: someone looks from afar, and whoever is looked at hears of it (XPH Detect Remote Viewing, Remote View
/// Trap). Both rule sets; nothing is saved.
/// <list type="bullet">
/// <item>A view begun with OW_ViewFrom raises <see cref="Event"/> by itself; a script's own scrying (anything that
/// doesn't go through a sensor) raises it with OW_NotifyScry.</item>
/// <item>The NWNX event runs on what is looked at (the creature or other object; the area when only a spot is) and on
/// every creature whose int local <see cref="WatchLocal"/> (feet) reaches the spot: VIEWER, TARGET, SENSOR, SPELL_ID
/// (-1 unknown), KIND (view or script), AREA, POS_X, POS_Y, POS_Z.</item>
/// <item>A handler that skips the event stops the scrying: OW_ViewFrom gives no sensor, OW_NotifyScry says so.</item>
/// </list>
/// </summary>
public static class ForkScry
{
    public const string Event = "OW_ON_SCRY";
    public const string WatchLocal = "OW_SCRY_WATCH";
    public const string KindView = "view", KindScript = "script";
    const float Foot = 0.3048f;

    /// <summary>Tells those concerned that <paramref name="viewer"/> looks at <paramref name="target"/> or, when that is
    /// null, at <paramref name="at"/>. True when a handler stopped it.</summary>
    public static bool Notify(World w, Creature viewer, GameObject? target, Location at, int spell, Creature? sensor, string kind = KindScript)
    {
        var where = target is { Area: not null } ? target.Location : at;
        var area = target as Areas.Area ?? w.Get(where.Area) as Areas.Area;
        // Sigil can't be looked into from outside (Planescape: no spell or power can enter, leave or even observe the city): scrying at it fails.
        if (ForkSigil.InSigil(area) && !ForkSigil.InSigil(viewer.Area)) return true;
        var told = new List<GameObject>();
        if ((target ?? area) is { } first) told.Add(first);
        if (area != null && target is not Areas.Area)
            told.AddRange(area.Objects.OfType<Creature>().Where(c => c != viewer && c != sensor && c != target && !c.IsDead
                && c.Locals.Ints.GetValueOrDefault(WatchLocal) is > 0 and var feet
                && Vector3.Distance(c.Position, where.Position) <= feet * Foot));
        bool stopped = false;
        foreach (var o in told)
            stopped |= NwnxEvent.Begin(w, Event, o)?.Add("VIEWER", viewer).Add("TARGET", target).Add("SENSOR", sensor)
                .Add("SPELL_ID", spell).Add("KIND", kind).Add("AREA", area).Position("POS_", where.Position).Fire() == true;
        return stopped;
    }

    /// <summary>fork_scryspell.2da (request 564 item 6): one column Spell, the old spells (PRC8's scrying, clairvoyance and the like) that count as looking from afar.</summary>
    public const string SpellTable = "fork_scryspell";

    /// <summary>Whether the spell is on the <see cref="SpellTable"/> list.</summary>
    public static bool IsScrySpell(World w, int spell)
    {
        var t = w.Resources.TwoDA(SpellTable);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -1) == spell) return true;
        return false;
    }

    /// <summary>
    /// Called as a spell is let go: an old scrying spell raises <see cref="Event"/> as OW_ViewFrom does (SPELL_ID the spell, KIND script,
    /// SENSOR none). True when a handler stopped it, so the spell has no impact.
    /// </summary>
    public static bool OldSpell(World w, Creature? caster, int spell, GameObject? target, Location at) =>
        caster != null && IsScrySpell(w, spell) && Notify(w, caster, target, at, spell, null);

    /// <summary>NotifyScry (push the viewer, the object looked at or OBJECT_INVALID, the spot, the spell or -1; pops 1 when a handler stopped it).</summary>
    [NwnxFunc("OpenWinter", "NotifyScry")]
    static void NotifyScryCall(NwnxCall n)
    {
        int spell = n.PopInt();
        var at = n.PopLocation();
        var target = n.PopObject();
        var viewer = n.PopObject<Creature>();
        n.Push(viewer != null && Notify(n.World, viewer, target, at, spell, null) ? 1 : 0);
    }
}
