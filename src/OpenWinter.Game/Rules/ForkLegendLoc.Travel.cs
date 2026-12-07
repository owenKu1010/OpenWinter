using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Skills;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 763: every module has a way to the legendary locations. A player chooses one (request "legend-travel" {id}); the engine
/// takes them and their followers into a scene of its own (the area the Scene column or <see cref="Defaults"/> names when it
/// exists, else open ground it paints) and "legend-return" brings them back. In such a scene the places that otherwise wait for a
/// module's script run a fixed trial (column Trial), and the week in the pit can be sat through at once.
/// </summary>
public sealed partial class ForkLegendLoc
{
    public const string TravelKind = "legend-travel", ReturnKind = "legend-return", TravelStateKind = "legend-travel-state";
    /// <summary>The player: where they came from; the trial they are in ("id|step|champion").</summary>
    public const string BackLocal = "OW_LEGEND_BACK", TrialLocal = "OW_LEGEND_TRIAL";
    /// <summary>The scene's tag (then the location's Id), the waypoint arrivals stand at, a module int that closes travel (-1).</summary>
    public const string SceneTag = "OW_LEGEND_SCENE_", EntryTag = "OW_LEGEND_ENTRY", TravelLocal = "OW_LEGEND_TRAVEL";
    public const string ChampionTag = "OW_LEGEND_CHAMPION";
    const string TrialDayPrefix = "OW_LEGEND_TRIAL_DAY_", DefaultTileset = "ttr01";

    /// <summary>The scene area and trial of the book's nine, for a table without the columns. DCs by HoH/CS difficulty: 20 is "tough", 25 "formidable".</summary>
    static readonly Dictionary<string, (string Scene, string Trial)> Defaults = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bussengeist"] = ("ow_leg_buss", ""),
        ["champions_crown"] = ("ow_leg_crown", "fight:champion|skill:Climb:12"),
        ["court_of_thieves"] = ("ow_leg_thief", "skill:Search:20|skill:DisableTrap:20|skill:Hide:20|item:ow_thieftoken"),
        ["frog_gods_fane"] = ("ow_leg_frog", ""),
        ["heward_hall"] = ("ow_leg_heward", ""),
        ["highest_spire"] = ("ow_leg_spire", "skill:Climb:15|skill:Climb:15|skill:Climb:25"),
        ["iron_wyrm"] = ("ow_leg_wyrm", "skill:Hide:20|skill:OpenLock:25|skill:DisableTrap:25"),
        ["olidammara_shell"] = ("ow_leg_shell", "chance:6:1"),
        ["otyugh_hole"] = ("ow_leg_otyugh", ""),
    };

    string Column(Row row, string name) => Clean(_world.Resources.TwoDA(Table).Get(row.Index, name) ?? "");

    string TrialOf(Row row) => Column(row, "Trial") is { Length: > 0 } own ? own : Defaults.GetValueOrDefault(row.Id).Trial ?? "";

    /// <summary>The location whose scene the creature is in, "" outside one.</summary>
    public static string Inside(Creature c) => c.Area is { } a && a.Tag.StartsWith(SceneTag, StringComparison.Ordinal) ? a.Tag[SceneTag.Length..] : "";

    /// <summary>Why the creature can't set out for the location now ("" it can): classic, unknown, dead, inside, combat, enemies, forbidden.</summary>
    public string TravelWhy(Creature c, string id)
    {
        if (Classic_(_world)) return "classic";
        if (Find(_world, id) is null || _world.Module.Locals.Ints.GetValueOrDefault(TravelLocal) < 0) return _world.Module.Locals.Ints.GetValueOrDefault(TravelLocal) < 0 ? "forbidden" : "unknown";
        if (c.IsDead || c.Area == null) return "dead";
        if (Inside(c).Length > 0) return "inside";
        if (_world.System<Combat.CombatSystem>().IsInCombat(c)) return "combat";
        if (ForkHomes.EnemyNear(_world, c)) return "enemies";
        if (ForkPlanes.Anchored(c) || (c.Area.Locals.Ints.GetValueOrDefault(ForkPlanes.AreaBarLocal) & ForkPlanes.BarOut) != 0) return "forbidden";
        return "";
    }

    /// <summary>
    /// The engine's own nine scenes (K's, original tiles and static placeables), at the bottom of the resource stack as the home
    /// template is: a module with an area of the same name keeps its own.
    /// </summary>
    public static void EnsureScenes(World w)
    {
        const string Name = "engine legendary location scenes";
        if (w.Resources.Sources.Any(s => s.Description == Name)) return;
        var src = new MemorySource(Name);
        var asm = typeof(ForkLegendLoc).Assembly;
        foreach (var file in asm.GetManifestResourceNames().Where(n => n.StartsWith("ow_legend/", StringComparison.Ordinal)))
        {
            ushort? type = Path.GetExtension(file) switch { ".are" => ResType.Are, ".git" => ResType.Git, ".gic" => ResType.Gic, _ => null };
            if (type is not { } t) continue;
            using var stream = asm.GetManifestResourceStream(file)!;
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            src.Set(ResKey.Of(Path.GetFileNameWithoutExtension(file), t), copy.ToArray());
        }
        w.Resources.Add(src);
        w.Resources.ClearCaches();
    }

    Area? Scene(Row row)
    {
        string tag = SceneTag + row.Id;
        if (_world.Areas.FirstOrDefault(a => !a.IsDestroyed && a.Tag == tag) is { } standing) return standing;
        EnsureScenes(_world);
        string resref = Column(row, "Scene") is { Length: > 0 } own ? own : Defaults.GetValueOrDefault(row.Id).Scene ?? "";
        var area = resref.Length > 0 && _world.Resources.Contains(resref, ResType.Are) ? AreaInstancing.Create(_world, resref, tag, NameOf(row)) : null;
        area ??= AreaInstancing.CreateTerrain(_world, DefaultTileset, 6, 6, "", tag, NameOf(row));
        if (area == null) return null;
        area.Locals.Strings[PlaceLocal] = row.Id;
        area.Locals.Touch(PlaceLocal);
        return area;
    }

    static Location SpotIn(Area scene)
    {
        var mark = scene.Objects.OfType<Waypoint>().FirstOrDefault(o => !o.IsDestroyed && o.Tag.Equals(EntryTag, StringComparison.OrdinalIgnoreCase))
                   ?? scene.Objects.OfType<Waypoint>().FirstOrDefault(o => !o.IsDestroyed);
        return new Location(scene.Id, mark?.Position ?? new Vector3(scene.Width * 5f, scene.Height * 5f, 0), mark?.FacingDegrees ?? 0);
    }

    void Move(Creature c, Location to)
    {
        ActionQueues.Clear(_world, c);
        Movement.Stop(c);
        _world.Jump(c, to);
    }

    /// <summary>Sets out for the location. Returns why not, "" when on the way.</summary>
    public string Travel(Creature c, string id)
    {
        if (TravelWhy(c, id) is { Length: > 0 } why) return why;
        var row = Find(_world, id)!;
        if (Scene(row) is not { } scene) return "unknown";
        c.Locals.Locations[BackLocal] = c.Location;
        c.Locals.Touch(BackLocal);
        Move(c, SpotIn(scene));
        // what the place still asks of them (a curse for the haunt, ranks for the hall...)
        foreach (var k in Checks(c, row).Where(k => !k.Ok && k.Code != "choice")) _world.Output?.SendMessage(c, k.Need);
        if (row.Method == "script") _world.After(1, () => { if (!c.IsDestroyed && Inside(c) == row.Id) Trial(c); });
        return "";
    }

    /// <summary>Back to where they set out from (a trial left is given up). Returns why not, "" when on the way.</summary>
    public string Return(Creature c)
    {
        if (Inside(c).Length == 0) return "not-inside";
        if (c.IsDead) return "dead";
        var scene = c.Area!;
        EndTrial(c);
        Location? back = c.Locals.Locations.TryGetValue(BackLocal, out var saved) && _world.Get(saved.Area) is Area { IsDestroyed: false } from && !from.Tag.StartsWith(SceneTag, StringComparison.Ordinal)
            ? saved : _world.Areas.FirstOrDefault(a => a.ResRef.Equals(_world.Module.EntryArea, StringComparison.OrdinalIgnoreCase)) is { } start
                ? new Location(start.Id, _world.Module.EntryPosition, 0) : null;
        if (back is not { } dest) return "forbidden";
        if (c.Locals.Locations.Remove(BackLocal)) c.Locals.Touch(BackLocal);
        Abandon(c);
        Move(c, dest);
        int tries = 0;
        void Close()
        {
            if (scene.IsDestroyed || scene.Objects.Any(o => o is Creature { IsPC: true })) return;
            if (ForkHomes.SendFollowersOut(_world, scene, last: ++tries > 240, fallback: dest)) { _world.After(0.5, Close); return; }
            AreaInstancing.Destroy(_world, scene);
        }
        _world.After(0, Close);
        return "";
    }

    // ---------------------------------------------------------------------------------------------------- trials

    void Say(Creature c, string text) => _world.Output?.SendMessage(c, text);

    /// <summary>Whether the fixed trial of the scene they stand in can be begun now.</summary>
    public bool TrialOpen(Creature c)
    {
        if (Find(_world, Inside(c)) is not { Method: "script" } row || TrialOf(row).Length == 0 || c.IsDead || Earned(_world, c, row.Id)) return false;
        if (c.Locals.Strings.ContainsKey(TrialLocal) || c.Locals.Ints.GetValueOrDefault(TrialDayPrefix + row.Id) == Hour / 24 + 1) return false;
        return Checks(c, row).All(k => k.Ok || k.Code == "choice");
    }

    /// <summary>Begins it: the steps in order, the first failure ends it until the next day.</summary>
    public bool Trial(Creature c)
    {
        if (!TrialOpen(c)) return false;
        Step(c, Find(_world, Inside(c))!, 0);
        Send(_world, c);
        return true;
    }

    void Step(Creature c, Row row, int from)
    {
        var steps = TrialOf(row).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int i = from; i < steps.Length; i++)
        {
            string[] p = steps[i].Split(':');
            bool passed = true;
            switch (p[0].ToLowerInvariant())
            {
                case "fight":
                    if (Champion(c) is not { } foe) break;
                    c.Locals.Strings[TrialLocal] = row.Id + "|" + i + "|" + foe.Id;
                    c.Locals.Touch(TrialLocal);
                    Say(c, "试炼：与你的对手决斗。");
                    return;
                case "skill" when p.Length == 3 && int.TryParse(p[2], out int dc):
                    var skills = _world.Resources.TwoDA("skills");
                    int skill = Enumerable.Range(0, skills.RowCount).FirstOrDefault(r => skills.Get(r, "Label").Equals(p[1], StringComparison.OrdinalIgnoreCase), -1);
                    // a skill this game doesn't have (Climb): Strength stands for it
                    passed = Roll(c, row with { Check = skill >= 0 ? $"skill:{skill}:{dc}" : $"ability:{NwRules.AbilityStr}:{dc}", NoTake10 = false });
                    break;
                case "ability" or "chance":
                    passed = Roll(c, row with { Check = steps[i] });
                    break;
                case "item" when p.Length == 2:
                    Token(c, p[1]);
                    break;
            }
            if (!passed) { Fail(c, row); return; }
        }
        EndTrial(c);
        Complete(c, row.Id);
    }

    void Fail(Creature c, Row row)
    {
        EndTrial(c);
        c.Locals.Ints[TrialDayPrefix + row.Id] = Hour / 24 + 1;
        c.Locals.Touch(TrialDayPrefix + row.Id);
        Say(c, "试炼失败。过一天可以再试。");
    }

    void Token(Creature c, string tag)
    {
        if (c.Inventory.Any(i => i.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase))) return;
        var item = _world.Items.FromTemplate(new Aurora.Formats.GffStruct().SetInt("BaseItem", 24).SetInt("StackSize", 1));   // miscsmall
        item.Tag = tag;
        item.Name = new Aurora.Formats.LocString(tag.Equals("ow_thieftoken", StringComparison.OrdinalIgnoreCase) ? "盗贼信物" : tag);
        item.Identified = true;
        _world.Register(item);
        if (!ObjectSerializer.GiveItem(_world, c, item)) _world.Destroy(item);
    }

    // a duel with one's equal: a copy of the challenger that fights it; nothing it carries can be taken
    Creature? Champion(Creature c)
    {
        var at = c.Position + new Vector3(MathF.Cos(c.Facing), MathF.Sin(c.Facing), 0) * 6f;
        var where = new Location(c.Area!.Id, at, c.Facing * 180f / MathF.PI + 180f);
        if (_world.Inventory.CopyObject(c, where, null, ChampionTag, copyLocalState: false) is not Creature foe) return null;
        foreach (var item in foe.Equipment.Values.Concat(foe.Inventory)) { item.Droppable = false; item.Pickpocketable = false; }
        foe.Gold = 0;
        foe.Scripts.Clear();
        foe.Name = new Aurora.Formats.LocString("冠军挑战者");
        foe.Faction = FactionTable.Hostile;
        foe.CurrentHitPoints = foe.MaxHitPoints;
        _world.MarkChanged(foe);
        return foe;
    }

    void EndTrial(Creature c)
    {
        if (c.Locals.Strings.GetValueOrDefault(TrialLocal) is not { Length: > 0 } state) return;
        var p = state.Split('|');
        if (p.Length == 3 && uint.TryParse(p[2], out uint id) && _world.Get<Creature>(id) is { IsDestroyed: false } foe && foe.Tag == ChampionTag)
        {
            foreach (var item in foe.Equipment.Values.Concat(foe.Inventory).ToList()) _world.Destroy(item);
            foe.Equipment.Clear();
            foe.Inventory.Clear();
            _world.Destroy(foe);
        }
        c.Locals.Strings.Remove(TrialLocal);
        c.Locals.Touch(TrialLocal);
    }

    // once a second while a duel goes on
    void Duel(Creature c)
    {
        if (c.Locals.Strings.GetValueOrDefault(TrialLocal) is not { Length: > 0 } state) return;
        var p = state.Split('|');
        if (p.Length != 3 || !int.TryParse(p[1], out int step) || !uint.TryParse(p[2], out uint id) || Find(_world, p[0]) is not { } row || Inside(c) != row.Id) { EndTrial(c); return; }
        var foe = _world.Get<Creature>(id);
        if (foe == null || foe.IsDestroyed || foe.IsDead)
        {
            EndTrial(c);
            if (foe != null && !c.IsDead) { Step(c, row, step + 1); Send(_world, c); }
            return;
        }
        if (c.IsDead || c.CurrentHitPoints <= 0) { Fail(c, row); return; }
        if (!_world.System<Combat.CombatSystem>().IsInCombat(foe)) _world.System<Combat.CombatSystem>().Attack(foe, c);
    }

    /// <summary>The week in the pit sat through at once (in the engine's scene only): the calendar moves by what is left.</summary>
    public bool Endure(Creature c)
    {
        if (Inside(c).Length == 0 || Find(_world, Running(c)) is not { Method: "imprison" } row || c.IsDead) return false;
        double left = row.Hours * 60 - c.Locals.Floats.GetValueOrDefault(MinutesLocal);
        if (left <= 0) return false;
        Tick(c);                                     // time up to now is counted
        _world.Clock.AddHours((int)Math.Ceiling(left / 60));
        Tick(c);
        return true;
    }

    // ---------------------------------------------------------------------------------------------------- requests

    static void SendTravel(World w, Creature c, string asked, string why = "")
    {
        var self = w.System<ForkLegendLoc>();
        string inside = Inside(c), id = inside.Length > 0 ? inside : asked;
        if (why.Length == 0 && inside.Length == 0) why = self.TravelWhy(c, id);
        w.Output?.Notify(TravelStateKind, c, new { inside = inside.Length > 0, id, canTravel = inside.Length == 0 && why.Length == 0, why }, c);
    }

    // the jump is done by the time of the next step; the state is read then
    static void Later(Request r, string id, string why)
    {
        var (w, c) = (r.World, r.Player);
        if (why.Length > 0) { SendTravel(w, c, id, why); return; }
        w.After(0, () => { if (!c.IsDestroyed) SendTravel(w, c, id); });
    }

    [ClientRequest(TravelKind)]
    static void AskTravel(Request r) => Later(r, r.Str("id"), r.World.System<ForkLegendLoc>().Travel(r.Player, r.Str("id")));

    [ClientRequest(ReturnKind)]
    static void AskReturn(Request r) => Later(r, "", r.World.System<ForkLegendLoc>().Return(r.Player));

    [ClientRequest(TravelStateKind)]
    static void AskState(Request r) => SendTravel(r.World, r.Player, r.Str("id"));
}
