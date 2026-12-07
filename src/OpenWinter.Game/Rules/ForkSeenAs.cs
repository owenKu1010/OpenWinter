using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Net;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 263: what one creature takes a thing for (XPH false sensory input: the details of one of its senses are
/// replaced, changed again each round if the manifester likes; size up to half again or half as big). For one
/// observer a creature, placeable or door can be shown with another appearance, another name, another size (50–150
/// percent) and, for a door or placeable, open or shut. The thing itself is unchanged and everyone else sees it as
/// it is. A player observer is sent the false look (and the name through the same channel as
/// NWNX_Player_SetCreatureNameOverride); for any observer the scripts can ask what it sees. Not saved: it goes with
/// the session, like the NWNX per-player looks. Both rule sets alike.
/// </summary>
public static class ForkSeenAs
{
    public sealed class Seen
    {
        public int Appearance = -1, ScalePercent, Open = -1;
        public string Name = "";
        public bool Empty => Appearance < 0 && ScalePercent == 0 && Open < 0 && Name.Length == 0;
    }

    public const int MinScale = 50, MaxScale = 150;
    /// <summary>The senses besides sight a creature can be misled in (追加五, 接口 263): what it hears, smells, feels, tastes. Only asked for; the engine has nothing of its own to change.</summary>
    public const int Hearing = 1, Smell = 2, Touch = 3, Taste = 4;

    static readonly ConditionalWeakTable<World, Dictionary<(uint Observer, uint Thing, int Sense), string>> _senses = new();

    static Dictionary<(uint Observer, uint Thing, int Sense), string> Senses(World w) => _senses.GetValue(w, world =>
    {
        var all = new Dictionary<(uint Observer, uint Thing, int Sense), string>();
        world.ObjectRemoved += o =>
        {
            if (!o.IsDestroyed || all.Count == 0) return;
            foreach (var key in all.Keys.Where(k => k.Observer == o.Id || k.Thing == o.Id).ToList()) all.Remove(key);
        };
        return all;
    });

    /// <summary>Sets what the observer hears, smells or feels the thing to be ("" takes it away). False for a sense other than 1–4, the observer itself, or an object that is not a creature, placeable or door.</summary>
    public static bool SetSense(World w, Creature observer, GameObject thing, int sense, string text)
    {
        if (sense is < Hearing or > Taste || thing == observer || thing is not (Creature or Placeable or Door)) return false;
        var all = Senses(w);
        if (text.Length == 0) all.Remove((observer.Id, thing.Id, sense)); else all[(observer.Id, thing.Id, sense)] = text;
        return true;
    }

    /// <summary>What the observer takes the thing to sound, smell or feel like, or "" when it senses it truly.</summary>
    public static string Sense(World w, uint observer, uint thing, int sense) =>
        _senses.TryGetValue(w, out var all) && all.Count > 0 && all.TryGetValue((observer, thing, sense), out var text) ? text : "";

    static readonly ConditionalWeakTable<World, Dictionary<(uint Observer, uint Thing), Seen>> _all = new();

    static Dictionary<(uint Observer, uint Thing), Seen> All(World w) => _all.GetValue(w, world =>
    {
        var all = new Dictionary<(uint Observer, uint Thing), Seen>();
        world.ObjectRemoved += o =>
        {
            if (!o.IsDestroyed || all.Count == 0) return;
            foreach (var key in all.Keys.Where(k => k.Observer == o.Id || k.Thing == o.Id).ToList()) all.Remove(key);
        };
        return all;
    });

    /// <summary>What the observer takes the thing for, or null when it sees it as it is.</summary>
    public static Seen? Of(World w, uint observer, uint thing) =>
        _all.TryGetValue(w, out var all) && all.Count > 0 && all.TryGetValue((observer, thing), out var seen) ? seen : null;

    /// <summary>
    /// Sets what the observer takes the thing for: an appearance row (-1 its own), a name ("" its own), a size in
    /// percent (0 its own, else 50–150), open 1 or shut 0 (-1 as it is; doors and placeables). False for a thing that
    /// has no look (not a creature, placeable or door), the observer itself, or a value out of range.
    /// </summary>
    public static bool Set(World w, Creature observer, GameObject thing, int appearance, string name, int scale, int open)
    {
        if (thing is not (Creature or Placeable or Door) || thing == observer || appearance < -1 || open is < -1 or > 1
            || (scale != 0 && scale is < MinScale or > MaxScale)) return false;
        if (appearance >= 0 && thing is not Door
            && appearance >= w.Resources.TwoDA(thing is Creature ? "appearance" : "placeables").RowCount) return false;
        if (thing is Creature) open = -1;
        if (thing is not Creature) scale = 0;
        var seen = new Seen { Appearance = appearance, Name = name, ScalePercent = scale, Open = open };
        var all = All(w);
        if (seen.Empty) all.Remove((observer.Id, thing.Id)); else all[(observer.Id, thing.Id)] = seen;
        Show(w, observer, thing, name);
        return true;
    }

    /// <summary>The observer sees the thing as it is again; with no thing, everything. Returns how many were cleared.</summary>
    public static int Clear(World w, Creature observer, GameObject? thing)
    {
        if (_senses.TryGetValue(w, out var senses))
            foreach (var key in senses.Keys.Where(k => k.Observer == observer.Id && (thing == null || k.Thing == thing.Id)).ToList()) senses.Remove(key);
        if (!_all.TryGetValue(w, out var all)) return 0;
        var keys = all.Keys.Where(k => k.Observer == observer.Id && (thing == null || k.Thing == thing.Id)).ToList();
        foreach (var key in keys)
        {
            all.Remove(key);
            if (w.Get(key.Thing) is { } o) Show(w, observer, o, "");
        }
        return keys.Count;
    }

    /// <summary>Sends a player observer the thing again, with the name it now has for it.</summary>
    static void Show(World w, Creature observer, GameObject thing, string name)
    {
        if (!observer.IsPC) return;
        var state = w.System<Nwnx.NwnxRegistry>().ObjectState(observer.Id);
        string key = "name:" + thing.Id;
        bool had = state.ContainsKey(key);
        if (name.Length == 0) state.Remove(key); else state[key] = Nwnx.NwnxValue.String(name);
        if (had || name.Length > 0) w.Output?.Notify("nwnx-player", observer, new { op = "name-override", target = thing.Id, name }, observer);
        if (w.Output is GameServer server) server.Reshow(observer, thing);
    }

    /// <summary>Changes the spawn a viewer is sent to what it takes the thing for.</summary>
    public static void Apply(World w, Creature? viewer, GameObject o, SpawnMessage spawn)
    {
        if (viewer == null || Of(w, viewer.Id, o.Id) is not { } seen) return;
        if (seen.Appearance >= 0 || seen.ScalePercent > 0) spawn.Appearance = Look(spawn.Appearance, seen);
        if (seen.Name.Length > 0) spawn.Name = seen.Name;
        spawn.Flags = Flags(seen, spawn.Flags);
    }

    /// <summary>The look with the false appearance and size put in (a copy; the equipment is shared).</summary>
    public static Appearance Look(Appearance look, Seen seen) => new()
    {
        Type = seen.Appearance >= 0 ? seen.Appearance : look.Type, GenericDoorType = look.GenericDoorType, Gender = look.Gender,
        Phenotype = look.Phenotype, BodyParts = look.BodyParts, Colors = look.Colors, Tail = look.Tail, Wings = look.Wings,
        Scale = seen.ScalePercent > 0 ? look.Scale * seen.ScalePercent / 100f : look.Scale, MonkeyGrip = look.MonkeyGrip,
        Motion = look.Motion, Equipment = look.Equipment, GlowBright = look.GlowBright, GlowShadowy = look.GlowShadowy, GlowRgb = look.GlowRgb,
    };

    /// <summary>The object flags with open or shut as the observer takes it.</summary>
    public static ObjectFlags Flags(Seen seen, ObjectFlags flags) =>
        seen.Open < 0 ? flags : seen.Open == 1 ? flags | ObjectFlags.Open : flags & ~ObjectFlags.Open;
}
