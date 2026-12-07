using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Players;

/// <summary>
/// What a client needs to draw the soulmeld panel of the engine's incarnum (<see cref="ForkIncarnum"/>). Nothing here
/// changes a rule: every press goes through the same checks a script's call does.
/// <para>
/// "incarnum-state" is answered with an "incarnum-state" notify (docs/NOTIFY.md): the creature's classes with what each
/// allows, the essentia pool, the soulmelds shaped and the list it could shape. "incarnum-shape" {melds: [{meld, class,
/// chakra, links, expanded}]} shapes (once a day, after rest) and "incarnum-invest" {essentia: [..]} moves the essentia (a swift
/// action); each is answered with "incarnum-result" {op, code, index} (the codes: 0 done, else the number of
/// <see cref="ForkIncarnum.ShapeError"/> or <see cref="ForkIncarnum.InvestError"/>) and a fresh state.
/// </para>
/// </summary>
public sealed class ForkIncarnumPanel : IWorldSystem
{
    public const string Group = "incarnum", GroupName = "Soulmelds", OpenAct = "incarnum-open";

    readonly World _world;
    bool _added;

    public ForkIncarnumPanel(World world) { _world = world; }

    public int Order => 102;

    public void Step(float dt)
    {
        if (_added) return;
        _added = true;
        var status = _world.System<ForkStatus>();
        status.Add(Rows);
        status.OnAction(OpenAct, (pc, _, _) => Open(_world, pc));
    }

    /// <summary>The class panel's one row: a button that opens the soulmeld window (only for a creature that shapes soulmelds).</summary>
    public static IEnumerable<StatusRow> Rows(World w, Creature pc)
    {
        if (!ForkIncarnum.ClassesOf(w, pc).Any() && ForkIncarnum.SoulMost(pc) == 0) return [];   // or essentia of its own (request 780)
        return [new StatusRow { Id = "incarnum/open", Group = Group, GroupName = GroupName, Kind = StatusKind.Action, Icon = "incarnum", Title = "Open the soulmelds", Act = OpenAct }];
    }

    /// <summary>Has the player's client open the soulmeld window.</summary>
    public static void Open(World w, Creature pc)
    {
        w.Output?.Notify("incarnum-panel", pc, new { }, pc);
        w.Output?.Notify("incarnum-state", pc, State(w, pc), pc);
    }

    static string Cell(World w, int row, string column) =>
        w.Resources.TwoDA(ForkIncarnum.MeldTable).Get(row, column).Trim() is { Length: > 0 } s and not "****" ? s : "";

    static string[] Names(Enum value) =>
        value.ToString().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(s => s != "None").ToArray();

    /// <summary>What the "incarnum-state" notify carries.</summary>
    public static object State(World w, Creature c)
    {
        if (!ForkIncarnum.Enabled(w)) return new { enabled = false };
        var classes = ForkIncarnum.ClassesOf(w, c).Concat(ForkIncarnum.FeatClasses(w, c).Where(k => ForkIncarnum.ShapeFeatMeld(w, c, k) >= 0)).Select(k => new
        {
            cls = k, level = CreatureRules.ClassLevel(c, k), meldshaper = ForkIncarnum.MeldshaperLevel(w, c, k),
            maxMelds = ForkIncarnum.MaxMelds(w, c, k), links = ForkIncarnum.MaxLinks(w, c, k),
            chakras = Names(ForkIncarnum.LinkableChakras(w, c, k)), capacity = ForkIncarnum.Capacity(w, c, k),
            totemCapacity = ForkIncarnum.Capacity(w, c, k, true),
        }).ToList();
        var shaped = ForkIncarnum.ShapedMelds(c).Select(s =>
        {
            var m = ForkIncarnum.MeldOf(w, s.Meld);
            return new
            {
                meld = s.Meld, label = m?.Label ?? "", name = m is { } mm ? Cell(w, mm.Row, "Name") : "", cls = s.Class,
                chakra = Names(s.Chakra), links = Names(s.Links), essentia = s.Essentia, capacity = ForkIncarnum.CapacityOf(w, c, s),
                dc = ForkIncarnum.SaveDc(w, c, s.Class, s.Essentia), save = m is { } sm && Cell(w, sm.Row, "Save") == "1",
                expanded = ForkIncarnum.IsExpanded(w, c, s),
            };
        }).ToList();
        var available = new List<object>();
        foreach (int k in classes.Select(x => x.cls))
            foreach (var m in ForkIncarnum.ShapeableMelds(w, c, k))
                available.Add(new
                {
                    meld = m.Row, label = m.Label, name = Cell(w, m.Row, "Name"), cls = k, chakras = Names(m.Chakras), align = Names(m.Align),
                    fits = ForkIncarnum.MayShape(w, c, k, m), totem = Cell(w, m.Row, "Totem") == "1",
                });
        return new
        {
            enabled = true, canShape = ForkIncarnum.CanShape(w, c), pool = ForkIncarnum.Pool(w, c), free = ForkIncarnum.Free(w, c),
            damage = ForkIncarnum.Damage(c), invested = ForkIncarnum.Invested(c), totalMelds = ForkIncarnum.TotalMelds(w, c), expandedCount = ForkIncarnum.ExpandedCount(w, c),
            deadMagic = ForkIncarnum.InDeadMagic(w, c), rapidLeft = ForkIncarnum.RapidLeft(w, c), rebindLeft = ForkIncarnum.RebindLeft(w, c), detect = ForkIncarnum.CanDetect(w, c), classes, shaped, available,
            activated = Enum.GetValues<ForkIncarnum.Activated>().Select(x => new { kind = x.ToString(), left = ForkIncarnum.Left(w, c, x), uses = ForkIncarnum.Uses(w, c, x), active = ForkIncarnum.Active(w, c, x) }).Where(x => x.uses > 0).ToList(),
            acts = ForkIncarnum.Acts(w, c).Select(a => new { label = a.Label, name = a.Name, meld = a.Meld, shape = a.Shape, aimed = a.Aimed, cooling = a.Cooling }).ToList(),
            // Shape Soulmeld waiting for its soulmeld: the feats, and for each the soulmelds it may pick (only while one waits).
            choose = ForkIncarnum.ShapeFeatsToChoose(w, c).Select(f => new { feat = f, name = FeatName(w, f) }).ToList(),
            allMelds = ForkIncarnum.ShapeFeatsToChoose(w, c).Select(f => new { feat = f, melds = AllMelds(w, c, f) }).ToList(),
            // Share Soulmeld: null without the feat, else whether the soulmelds are shared (the player's option).
            share = ForkIncarnum.CanShareMelds(w, c) ? c.Locals.Ints.GetValueOrDefault(ForkIncarnum.ShareOffLocal) == 0 : (bool?)null,
            others = ForkIncarnum.FeatContainers(w, c).Select(o => new { name = o.Container, label = o.Name, essentia = ForkIncarnum.Others(c).GetValueOrDefault(o.Container), capacity = o.Capacity }).ToList(),
        };
    }

    static string FeatName(World w, int feat)
    {
        var t = w.Resources.TwoDA(ForkIncarnum.FeatTable);
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Feat", -1) == feat) return t.Get(row, "Name") is { Length: > 0 } n and not "****" ? n : t.Get(row, "Label");
        return "Shape Soulmeld";
    }

    static List<object> AllMelds(World w, Creature c, int feat)
    {
        var list = new List<object>();
        var t = w.Resources.TwoDA(ForkIncarnum.MeldTable);
        for (int row = 0; row < t.RowCount; row++)
            if (ForkIncarnum.MayChooseForShape(w, c, feat, row) && ForkIncarnum.MeldOf(w, row) is { } m) list.Add(new { meld = m.Row, label = m.Label, name = Cell(w, m.Row, "Name") });
        return list;
    }

    /// <summary>Shape Soulmeld's soulmeld, chosen once for good: {feat, meld}; answered with "incarnum-result" op "choose", code 0 done, 1 refused.</summary>
    [ClientRequest("incarnum-choose")]
    static void Choose(Request r)
    {
        bool ok = ForkIncarnum.ChooseShapeMeld(r.World, r.Player, r.Int("feat", -1), r.Int("meld", -1));
        Result(r.World, r.Player, "choose", ok ? 0 : 1, r.Int("feat", -1));
    }

    /// <summary>Share Soulmeld on or off: {on}; answered with a fresh state.</summary>
    [ClientRequest("incarnum-share")]
    static void Share(Request r)
    {
        ForkIncarnum.SetShareMelds(r.World, r.Player, r.Bool("on"));
        r.World.Output?.Notify("incarnum-state", r.Player, State(r.World, r.Player), r.Player);
    }

    static void Result(World w, Creature pc, string op, int code, int index)
    {
        w.Output?.Notify("incarnum-result", pc, new { op, code, index }, pc);
        w.Output?.Notify("incarnum-state", pc, State(w, pc), pc);
    }

    [ClientRequest("incarnum-state")]
    static void Ask(Request r) => r.World.Output?.Notify("incarnum-state", r.Player, State(r.World, r.Player), r.Player);

    /// <summary>Shapes the soulmelds: {melds: [{meld, class, chakra, links, expanded}]}; chakra and links are names (as in the state); expanded true puts Expanded Soulmeld Capacity on it.</summary>
    [ClientRequest("incarnum-shape")]
    static void Shape(Request r)
    {
        var list = new List<ForkIncarnum.ShapeRequest>();
        if (r.Element("melds") is { ValueKind: JsonValueKind.Array } a)
            foreach (var e in a.EnumerateArray().Take(ForkIncarnum.MaxSlots))
            {
                if (e.ValueKind != JsonValueKind.Object) continue;
                list.Add(new(Int(e, "meld"), Int(e, "class"), Chakras(e, "chakra"), Chakras(e, "links"))
                    { Expanded = e.TryGetProperty("expanded", out var x) && x.ValueKind == JsonValueKind.True });
            }
        var res = ForkIncarnum.Shape(r.World, r.Player, list);
        Result(r.World, r.Player, "shape", (int)res.Error, res.Index);
    }

    /// <summary>Moves the essentia: {essentia: [amount for each shaped soulmeld, in the state's order], others: {container: amount}} (the incarnum feats, by the names of the state).</summary>
    [ClientRequest("incarnum-invest")]
    static void Invest(Request r)
    {
        var amounts = new List<int>();
        if (r.Element("essentia") is { ValueKind: JsonValueKind.Array } a)
            foreach (var e in a.EnumerateArray().Take(ForkIncarnum.MaxSlots)) amounts.Add(e.TryGetInt32(out int v) ? v : 0);
        var others = new Dictionary<string, int>(ForkIncarnum.Others(r.Player));
        var known = ForkIncarnum.FeatContainers(r.World, r.Player).Select(o => o.Container).ToHashSet();
        if (r.Element("others") is { ValueKind: JsonValueKind.Object } o)
            foreach (var p in o.EnumerateObject()) if (known.Contains(p.Name) && p.Value.TryGetInt32(out int v)) others[p.Name] = v;
        var res = ForkIncarnum.Invest(r.World, r.Player, amounts, others);
        Result(r.World, r.Player, "invest", (int)res.Error, res.Index);
    }

    /// <summary>A soulmeld's act: {label, target} (target: the creature aimed at, for a ray, a touch or a gaze; else the way to face).</summary>
    [ClientRequest("incarnum-act")]
    static void UseAct(Request r)
    {
        var res = ForkIncarnum.UseAct(r.World, r.Player, r.Str("label"), r.Obj<GameObject>("target"));
        Result(r.World, r.Player, "act", (int)res, 0);
    }

    /// <summary>Rapid Meldshaping: {index, meld, chakra} swaps the soulmeld at that place of the state's list for another (a full-round action).</summary>
    [ClientRequest("incarnum-rapid")]
    static void Rapid(Request r)
    {
        var res = ForkIncarnum.Rapid(r.World, r.Player, r.Int("index", -1), r.Int("meld", -1), Parse(r.Str("chakra")));
        Result(r.World, r.Player, "rapid", (int)res, r.Int("index", -1));
    }

    /// <summary>Rebind Totem Soulmeld: {from, to} moves the totem chakra's link between two soulmelds of the state's list (a full-round action).</summary>
    [ClientRequest("incarnum-rebind")]
    static void Rebind(Request r)
    {
        var res = ForkIncarnum.Rebind(r.World, r.Player, r.Int("from", -1), r.Int("to", -1));
        Result(r.World, r.Player, "rebind", (int)res, r.Int("to", -1));
    }

    /// <summary>
    /// A class ability turned on for a few rounds: {kind: Radiance, Perfect, Embodiment, ShareDefense or Smite, share: true to share the
    /// radiance with the allies near, target: for Smite, the creature to smite}. Share Incarnum Defense touches the nearest ally within
    /// 10 feet; Smite Opposition with no target is for the creature being fought.
    /// </summary>
    [ClientRequest("incarnum-activate")]
    static void Activate(Request r)
    {
        var res = Enum.TryParse<ForkIncarnum.Activated>(r.Str("kind"), true, out var kind)
            ? ForkIncarnum.Activate(r.World, r.Player, kind, r.Bool("share"), kind switch
            {
                ForkIncarnum.Activated.ShareDefense => ForkIncarnum.NearestAlly(r.World, r.Player, 10),
                ForkIncarnum.Activated.Smite => r.Obj<GameObject>("target") as Creature ?? r.World.Get(r.World.System<Combat.CombatSystem>().TargetOf(r.Player)) as Creature,
                _ => null,
            })
            : ForkIncarnum.AbilityError.Wrong;
        Result(r.World, r.Player, "activate", (int)res, -1);
    }

    /// <summary>Detect Opposition (an incarnate's, at will): {} lists the creatures of the opposed alignment within 60 feet in front, by message; answered with "incarnum-result" op "detect", index the number found.</summary>
    [ClientRequest("incarnum-detect")]
    static void Detect(Request r)
    {
        var res = ForkIncarnum.DetectOpposition(r.World, r.Player, out var found);
        Result(r.World, r.Player, "detect", (int)res, found.Count);
    }

    static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.TryGetInt32(out int i) ? i : -1;

    static ForkIncarnum.Chakra Chakras(JsonElement e, string name)
    {
        var r = ForkIncarnum.Chakra.None;
        if (!e.TryGetProperty(name, out var v)) return r;
        if (v.ValueKind == JsonValueKind.String) v.GetString()!.Split('|', StringSplitOptions.RemoveEmptyEntries).ToList().ForEach(s => r |= Parse(s));
        else if (v.ValueKind == JsonValueKind.Array) foreach (var x in v.EnumerateArray()) if (x.ValueKind == JsonValueKind.String) r |= Parse(x.GetString()!);
        return r;
    }

    static ForkIncarnum.Chakra Parse(string s) => Enum.TryParse<ForkIncarnum.Chakra>(s, true, out var k) ? k : ForkIncarnum.Chakra.None;
}
