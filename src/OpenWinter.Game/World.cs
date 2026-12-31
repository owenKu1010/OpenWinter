using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Models;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game;

/// <summary>
/// The authoritative game state: the module, its areas and every object, plus
/// the simulation step and the script events it raises. Owned by the server;
/// nothing here touches rendering.
/// </summary>
public sealed partial class World
{
    public const float HeartbeatInterval = 6f;

    /// <summary>
    /// 便利性调整（mod）：戏法（0 环）无限次。由宿主按玩家设置开关，直接影响施法位判定；
    /// 只对 PC 生效。默认关闭。
    /// </summary>
    public bool UnlimitedCantrips;

    /// <summary>
    /// 选装 mod「传奇攻击次数」（选项 → 便利性调整，默认关）：传奇等级给的 BAB 也计入迭代攻击，
    /// 武僧不再走 3 点快速进程，即无冬之夜 2 的成长方式。由宿主按玩家设置开关。
    /// </summary>
    public bool EpicAttackProgression;

    /// <summary>
    /// 选装 mod「卷宗全表选法术」（选项 → 便利性调整，默认关）：卷宗升级时从 cls_spell_archv 的
    /// 全部条目选（含 Advanced Learning 与纯奥术），不再只列 AL=0 的牧师/普通表。
    /// 只影响升级；抄录仍按「只能学神术」的规则走。
    /// </summary>
    public bool ArchvAllSpells;

    /// <summary>
    /// 选装 mod「5 版风格准备」（选项 → 便利性调整，默认关）：准备型职业只准备「种类」，
    /// 同环不重复；施放任意已准备的法术时按环位扣一次法术位，而不是消耗某个具体准备的次数。
    /// </summary>
    public bool FiveESpellPrep;

    /// <summary>
    /// 便利性调整「快速增益：瞬间施放」（默认关）。由主机的设置决定：多人时客户端请求里的 instant
    /// 只能在主机开了这项时生效，客户端自己不能打开。
    /// </summary>
    public bool BuffInstant;

    /// <summary>Characters may be made with rolled ability scores (the host's convenience option; the marker file mods/chargen-roll.txt still does it too).</summary>
    public bool CharGenRoll;

    /// <summary>Tabletop rules: neutral clerics convert prepared spells into inflict spells (the host's setting) rather than cures.</summary>
    public bool NeutralClericsInflict;

    readonly Dictionary<uint, GameObject> _objects = new();
    readonly Dictionary<string, List<GameObject>> _byTag = new(StringComparer.OrdinalIgnoreCase);
    uint _nextId = 1;

    public ResMan Resources { get; }
    public ModelCache Models { get; }
    public CreatureFactory Creatures { get; }
    public ItemFactory Items { get; }
    public Module Module { get; } = new();
    /// <summary>
    /// The areas. Never changed in place once the module runs: a script can add or destroy a scene (CreateArea) while
    /// the step is going through them, so the list is replaced and whoever is going through the old one finishes it.
    /// </summary>
    public List<Area> Areas = new();
    /// <summary>Seconds since the module started.</summary>
    public double Time { get; private set; }
    /// <summary>The world timer delayed commands run on: Time plus the jumps SetTime and SetCalendar made.</summary>
    public double GameTime => RuleTime + _skipped;
    double _skipped;

    /// <summary>
    /// Seconds of rule time (a fork addition for turn-based combat): what effects, timers, heartbeats and the calendar run on. It is the
    /// same as <see cref="Time"/> unless <see cref="RuleStep"/> is set, so that a turn-based encounter can hold it while animations play.
    /// </summary>
    public double RuleTime { get; private set; }
    /// <summary>A save from before the two clocks has no rule time: it was the same as <see cref="Time"/>.</summary>
    public void SyncRuleTime() => RuleTime = Time;
    /// <summary>Turns the seconds of a step into the seconds the rule clock advances (null: all of them). Set only while a turn-based encounter holds the rules.</summary>
    public Func<float, float>? RuleStep;
    /// <summary>Time plus the jumps, on the action clock: what waits inside action queues run on.</summary>
    public double ActionGameTime => Time + _skipped - _actorHeld;

    /// <summary>The clock jumped forward (SetTime, SetCalendar): everything due on the way comes due now.</summary>
    public void SkipTime(double seconds)
    {
        if (seconds > 0) _skipped += seconds;
    }
    public ScriptHost? Scripts { get; private set; }
    public IWorldOutput? Output;
    public AreaLoader? Loader { get; private set; }

    public event Action<GameObject>? ObjectChanged;
    public event Action<GameObject>? ObjectRemoved;
    /// <summary>An object entered an area (spawned, created or transitioned).</summary>
    public event Action<GameObject>? ObjectAdded;

    public World(ResMan resources)
    {
        Resources = resources;
        Models = new ModelCache(resources);
        Creatures = new CreatureFactory(this);
        Items = new ItemFactory(this);
        foreach (var type in typeof(World).Assembly.GetTypes())
            if (typeof(IWorldSystem).IsAssignableFrom(type) && !type.IsAbstract && type.GetConstructor(new[] { typeof(World) }) != null)
                Systems.Add((IWorldSystem)Activator.CreateInstance(type, this)!);
        Systems.Sort((a, b) => a.Order.CompareTo(b.Order));
    }

    /// <summary>Feature systems (perception, effects, encounters, ...) discovered by reflection.</summary>
    public readonly List<IWorldSystem> Systems = new();

    public T System<T>() where T : IWorldSystem => Systems.OfType<T>().First();

    /// <summary>Turns on scripting. Call before LoadModule so load-time events run.</summary>
    public void EnableScripts(NssDefinitions? definitions = null)
    {
        Scripts = new ScriptHost(this, definitions ?? ScriptHost.LoadDefinitions(Resources));
        // A script replaced while running (ResMan.Replace) is read again the next time it runs. The resources can
        // outlive this world, so they hold the host weakly and let go of it when it is gone.
        var resources = Resources;
        var host = new WeakReference<ScriptHost>(Scripts);
        Action<ResKey>? forget = null;
        forget = key =>
        {
            if (!host.TryGetTarget(out var scripts)) resources.Changed -= forget;
            else if (key.Type == ResType.Ncs) scripts.Forget(key.ResRef);
        };
        resources.Changed += forget;
    }

    public void Register(GameObject o)
    {
        if (o.Id != 0) return;
        o.Id = _nextId++;
        _objects[o.Id] = o;
        IndexTag(o);
    }

    void IndexTag(GameObject o)
    {
        if (string.IsNullOrEmpty(o.Tag)) return;
        if (!_byTag.TryGetValue(o.Tag, out var list)) _byTag[o.Tag] = list = new List<GameObject>();
        list.Add(o);
    }

    /// <summary>Changes an object's tag, keeping the tag index current.</summary>
    public void SetTag(GameObject o, string tag)
    {
        if (_byTag.TryGetValue(o.Tag, out var list)) list.Remove(o);
        o.Tag = tag;
        IndexTag(o);
    }

    public GameObject? Get(uint id) => _objects.TryGetValue(id, out var o) && !o.IsDestroyed ? o : null;
    public T? Get<T>(uint id) where T : GameObject => Get(id) as T;
    public IEnumerable<GameObject> AllObjects => _objects.Values;

    /// <summary>Objects with a tag, in creation order (GetObjectByTag nth).</summary>
    public IReadOnlyList<GameObject> ByTag(string tag) =>
        _byTag.TryGetValue(tag, out var list) ? list.Where(o => !o.IsDestroyed).ToList() : Array.Empty<GameObject>();

    /// <summary>Called for every object LoadModule reads from an area's GIT, with its struct (see <see cref="AreaLoader.Loaded"/>).</summary>
    public Action<GameObject, GffStruct>? ObjectLoaded;

    public void LoadModule()
    {
        var ifo = Resources.ReadGff("module", ResType.Ifo) ?? throw new FileNotFoundException("module.ifo");
        Module.Ifo = ifo;
        Module.Name = ifo.GetLocString("Mod_Name");
        Module.Tag = ifo.GetString("Mod_Tag");
        Module.EntryArea = ifo.GetString("Mod_Entry_Area");
        Module.EntryPosition = new Vector3(ifo.GetFloat("Mod_Entry_X"), ifo.GetFloat("Mod_Entry_Y"), ifo.GetFloat("Mod_Entry_Z"));
        Module.EntryDirection = new Vector3(ifo.GetFloat("Mod_Entry_Dir_X"), ifo.GetFloat("Mod_Entry_Dir_Y"), 0);
        foreach (var f in ifo.Fields)
            if (f.Label.StartsWith("Mod_On", StringComparison.Ordinal) && f.Value is string s) Module.Scripts[f.Label] = s;
        Module.Locals.LoadFrom(ifo);
        LoadRulesChoice();
        LoadTurnBasedChoice();
        Register(Module);
        Clock.Load(ifo);
        StartCampaignTime();
        Factions.Load(Resources);

        Loader = new AreaLoader(this) { Loaded = ObjectLoaded };
        foreach (var entry in ifo.GetList("Mod_Area_list"))
        {
            var resref = entry.GetString("Area_Name");
            try { Areas.Add(Loader.Load(resref)); }
            catch (FileNotFoundException e) { Console.Error.WriteLine($"[world] {e.Message}"); }
        }

        // Before any item event runs: PRC8's item scripts need their store chest.
        Nwnx.PrcLimbo.Ensure(this);

        // Like the original: for each placed creature OnAcquireItem for what it carries and the area's OnEnter, then
        // OnModuleLoad, the events it queued, then OnSpawn.
        foreach (var area in Areas)
            foreach (var c in area.Objects.OfType<Creature>().ToList())
            {
                Inventory.FireSpawnAcquires(c);
                After(0, () => RunEvent(area, "OnEnter", new EventContext().Set("Entering", c.Id)));
                QueueSpawn(c);
            }
        RunDueEvents();
        RunEvent(Module, "Mod_OnModLoad", new EventContext());
        RunDueEvents();
        RunPendingSpawns();
    }

    public readonly GameClock Clock = new();
    public readonly FactionTable Factions = new();
    /// <summary>
    /// Request 761: asked once as an action with a turn cost (<see cref="GameAction.TurnCost"/>) starts. Null: it may go; a text (an English
    /// key): it is refused, cancelled and taken off the queue, and its player is told. Not set (the usual): nothing changes. Not saved.
    /// </summary>
    public Func<Creature, GameAction, int, string?>? ActionCostGate;

    public Area? FindArea(string resrefOrTag) =>
        Areas.FirstOrDefault(a => a.ResRef.Equals(resrefOrTag, StringComparison.OrdinalIgnoreCase))
        ?? Areas.FirstOrDefault(a => a.Tag.Equals(resrefOrTag, StringComparison.OrdinalIgnoreCase));

    static readonly HashSet<string> DeadSkip = new(StringComparer.OrdinalIgnoreCase)
    {
        "ScriptSpellAt", "ScriptHeartbeat", "ScriptOnNotice", "ScriptAttacked", "ScriptDamaged", "ScriptEndRound", "ScriptOnBlocked",
    };

    /// <summary>
    /// The events a companion under party control does not run: the ones its AI answers by queueing actions, which
    /// would fight the player driving it. Death, spawn and user-defined events still run.
    /// </summary>
    public static readonly HashSet<string> DrivenSkip = new(StringComparer.OrdinalIgnoreCase)
    {
        "ScriptHeartbeat", "ScriptOnNotice", "ScriptAttacked", "ScriptDamaged", "ScriptEndRound", "ScriptOnBlocked", "ScriptSpellAt",
        "ScriptDialogue", "ScriptDisturbed", "ScriptRested",
    };

    /// <summary>Runs an object's event script (the script named by one of its event fields).</summary>
    public int RunEvent(GameObject o, string field, EventContext ctx)
    {
        EventContext.Keep(o, ctx);
        if (o is Area entered && !o.IsDestroyed)
        {
            entered.NoteEntryEvent(field, ctx);
            if (field == "OnEnter") { Rules.ForkPlaces.Entered(this, entered, ctx.Obj("Entering")); Events.AreaEntered(entered, ctx.Obj("Entering")); }
        }
        if (o is Door or Placeable && !o.IsDestroyed) o.NoteActor(field, ctx);
        if (Scripts == null || o.IsDestroyed) return 0;
        // A dead creature runs none of its combat and awareness events (nwserver ai_caster: an aura signalling the
        // corpses of the creatures it killed runs no OnSpellCastAt; ai_melee: corpses fire no OnHeartbeat).
        if (o is Creature { IsDead: true } && DeadSkip.Contains(field)) return 0;
        if (o is Creature { IsControlled: true, IsPC: false } && DrivenSkip.Contains(field)) return 0;
        if (field != "ScriptSpawn") SpawnIfPending(o);
        var script = o.Script(field);
        // A caller may reuse its context for several objects/events, including nested callbacks.
        // Stamp a copy so the event identity cannot leak back into its caller.
        int type = EventScripts.Type(o, field);
        // NWNX_ON_RUN_EVENT_SCRIPT (whitelisted by EVENT_SCRIPT_*, on by default): a skip runs neither the script nor
        // the _AFTER half (nwnx_events_creature).
        var nwnx = type > 0 ? Nwnx.NwnxEvent.Begin(this, "NWNX_ON_RUN_EVENT_SCRIPT", o, "NWNX_ON_RUN_EVENT_SCRIPT", type) : null;
        if (nwnx != null && nwnx.Add("EVENT_TYPE", type).Add("EVENT_SCRIPT", script).Before()) return 0;
        if (script.Length == 0) { nwnx?.After(); return 0; }
        var scoped = ctx.Clone().Set("EventScriptType", type).Set("DirectEventScriptType", type);
        using var shown = o is AreaOfEffect aoe ? Spells.SpellSystem.ShowArea(this, aoe) : null;
        try { return Scripts.Run(script, o.Id, scoped); }
        finally { ctx.CopyPayloadFrom(scoped); nwnx?.After(); }
    }

    /// <summary>
    /// Places an object in an area, firing the area's OnEnter for creatures (unless <paramref name="enterEvent"/> is
    /// false: creatures loaded from a database or JSON arrive without one). A creature goes to the nearest free spot
    /// (<see cref="PersonalSpace.FindSpot"/>) unless <paramref name="exact"/> (restoring saved positions).
    /// </summary>
    public Func<GameObject, Area, Vector3, float, bool, bool, bool>? DeferAreaEntry;

    public void AddToArea(GameObject o, Area area, Vector3 position, float facing, bool exact = false, bool enterEvent = true)
    {
        Register(o);
        if (DeferAreaEntry?.Invoke(o, area, position, facing, exact, enterEvent) == true) return;
        var old = o.Area;
        if (old != null && old != area) RemoveFromArea(o);
        if (o is Creature placed && !exact) position = PersonalSpace.FindSpot(this, area, placed, position);
        o.Area = area;
        o.Position = position;
        o.Facing = facing;
        if (!area.Objects.Contains(o)) area.Objects.Add(o);
        if (o is Creature c)
        {
            area.CreatureGrid.Update(c);
            NoteAILevel(c, EffectiveAILevel(c));
            if (old == null) { Rules.ForkMonster.FromTable(this, c); Rules.ForkBurrow.FromTable(this, c); }
        }
        if (o is Trigger) area.TriggerCache = null;
        if (o is Door) area.DoorCache = null;
        ObjectAdded?.Invoke(o);
        ObjectChanged?.Invoke(o);
        // A door or placeable that came from somewhere else takes its walkmesh along (one made in no area, or moved
        // from another area); a placeable the area was loaded with already has its footprint.
        if (o is Door placedDoor) WorldObjects.WalkmeshBuilder.Refresh(this, placedDoor);
        else if (o is Placeable && old != null) WorldObjects.WalkmeshBuilder.Refresh(this, o, old);
        // Queued like the original's events: it runs after the current script.
        if (old != area && o is Creature && enterEvent)
        {
            // Only a move from another area: being made, copied or loaded into one is not coming in (no trace).
            if (old != null) Rules.ForkTraces.Moved(this, (Creature)o, area, entered: true);
            After(0, () => { if (o.Area == area) RunEvent(area, "OnEnter", new EventContext().Set("Entering", o.Id)); });
        }
    }

    readonly List<Creature> _spawnQueue = new();

    /// <summary>
    /// A created creature's OnSpawn runs after the creating script (so it sees locals set after CreateObject):
    /// as soon as an event or command is sent to it, or else once this frame's queued events have run.
    /// </summary>
    public void QueueSpawn(Creature c)
    {
        c.SpawnPending = true;
        _spawnQueue.Add(c);
        if (!c.IsPC && Nwnx.Plugins.NwnxTweaks.Of(this).FireEquipEventsForAllCreatures) Nwnx.Plugins.NwnxTweaks.EquippedAtCreation(this, c);
    }

    /// <summary>Runs a creature's pending OnSpawn before anything else happens to it.</summary>
    public void SpawnIfPending(GameObject o)
    {
        if (o is not Creature { SpawnPending: true } c) return;
        c.SpawnPending = false;
        _spawnQueue.Remove(c);
        RunEvent(c, "ScriptSpawn", new EventContext());
    }

    void RunPendingSpawns()
    {
        while (_spawnQueue.Count > 0) SpawnIfPending(_spawnQueue[0]);
    }

    /// <summary>Take a loading player out of simulation and other clients' views until its ready acknowledgement.</summary>
    public void SuspendForAreaLoad(Creature c)
    {
        RemoveFromArea(c);
        Movement.Stop(c);
    }

    void RemoveFromArea(GameObject o, bool exitEvent = true)
    {
        var area = o.Area;
        if (area == null) return;
        foreach (var t in area.Objects.OfType<Trigger>())
            if (t.Inside.Remove(o.Id)) RunEvent(t, "ScriptOnExit", new EventContext().Set("Exiting", o.Id));
        area.Objects.Remove(o);
        if (o is Creature gone) area.CreatureGrid.Remove(gone);
        if (o is Trigger) area.TriggerCache = null;
        if (o is Door) area.DoorCache = null;
        o.Area = null;
        // A door or placeable taken out of an area (limbo, moved elsewhere, removed) takes its walkmesh with it:
        // the module area's walkmesh would otherwise keep the doorway blocked / the footprint in the way.
        if (o is Door or Placeable) WorldObjects.WalkmeshBuilder.Refresh(this, o, area);
        if (o is Creature leaver && exitEvent)
        {
            Rules.ForkTraces.Moved(this, leaver, area, entered: false);
            After(0, () => RunEvent(area, "OnExit", new EventContext().Set("Exiting", o.Id)));
        }
    }

    /// <summary>Destroys every object registered from <paramref name="firstId"/> on (a load that failed half way).</summary>
    public void DestroyRegisteredSince(uint firstId)
    {
        foreach (var o in _objects.Values.Where(o => o.Id >= firstId).ToList()) Destroy(o);
    }

    /// <summary>Takes an object out of its area without destroying it (limbo): it stays valid with no area.</summary>
    public void ToLimbo(GameObject o)
    {
        if (o.Area == null) return;
        RemoveFromArea(o);
        ObjectChanged?.Invoke(o);
    }

    /// <summary>
    /// Moves an object to a location, possibly in another area (JumpToLocation). <paramref name="teleport"/> false: not a
    /// teleport (a walk through a door or transition, a mover unstuck, a leap, a remote-viewing sensor, a DM's move), so
    /// it leaves no teleport trace (<see cref="Rules.ForkTraces"/>).
    /// </summary>
    public void Jump(GameObject o, Location loc, bool teleport = true)
    {
        if (Get(loc.Area) is not Area area) return;
        // 临时诊断：谁把谁跳到哪里（排查「一动就被传送回去」这类问题）
        if (o is Creature dbg && dbg.IsPC)
            Console.WriteLine($"[jump] {dbg.DisplayName(Resources.Talk)} {o.Area?.ResRef} -> {area.ResRef} at {loc.Position.X:0.0},{loc.Position.Y:0.0},{loc.Position.Z:0.0}");
        if (o is Creature { IsPC: true } jumper) System<Requests.BarterService>().Interrupt(jumper);
        // Landing from a jump is a standing stop: the idle stance out of combat (Creature.IdleStance).
        if (o is Creature lander) lander.IdleStance = !lander.InCombat;
        var from = o.Area;
        var fromPos = o.Position;
        var pos = loc.Position;
        if (o is Creature && area.Walkmesh.HighestGround(pos.X, pos.Y) is { } z && MathF.Abs(z - pos.Z) > 0.5f) pos.Z = z;
        if (o.Area == area)
        {
            if (o is Creature c)
            {
                pos = PersonalSpace.FindSpot(this, area, c, pos);
                c.Position = pos;
                area.CreatureGrid.Update(c);
            }
            o.Position = pos;
            o.FacingDegrees = loc.FacingDegrees;
            if (o is Door || o is Placeable) WorldObjects.WalkmeshBuilder.Refresh(this, o);
            ObjectChanged?.Invoke(o);
        }
        else AddToArea(o, area, pos, loc.FacingDegrees * MathF.PI / 180f);
        // 落点正好在某个触发器里时，**不触发**它的 OnEnter，只记成「已经在里面」。
        // 原版就是这样：传送/跳跃「出现」在触发器里不会引发进入事件（Swordflight 第三章的船甲板
        // 到达航点就在返回船舱的 AreaTransition 触发器里，不这样处理会被立刻弹回去）。
        if (o is Creature landed && landed.Area == area) SeedTriggers(area, landed);
        AreaTransition?.Invoke(o, area);
        if (o is Creature mover && from != null && from != area) CreatureLeftArea?.Invoke(mover, from);
        if (teleport) Rules.ForkSenseSpells.Jumped(this, o, from, fromPos);   // walking a door or transition is not a jump
        if (teleport) Rules.ForkTraces.Teleported(this, o, from, fromPos, new Location(area.Id, pos, loc.FacingDegrees));
    }

    /// <summary>
    /// 记下某只生物此刻所在的触发器（不跑 OnEnter）：传送落点/刚放进区域时用，
    /// 免得「出现」在触发器里被当成「走进来」。同时也把已经不在里面的触发器清掉，但不跑 OnExit。
    /// </summary>
    void SeedTriggers(Area area, Creature c)
    {
        var triggers = area.TriggerCache ??= area.Objects.OfType<Trigger>().ToArray();
        int seeded = 0;
        foreach (var t in triggers)
        {
            if (t.IsDestroyed || t.Area != area) continue;
            // Only area transitions are held back (landing must not bounce the creature away). An ordinary trigger
            // sees the arrival on the next step (Swordflight 2's rest zone around the start waypoint relies on it).
            if (t.TriggerType != Trigger.TypeTransition) continue;
            if (t.Contains(c.Position)) { t.Inside.Add(c.Id); seeded++; }
            else t.Inside.Remove(c.Id);
        }
        // 临时诊断
        if (c.IsPC) Console.WriteLine($"[seed] {c.DisplayName(Resources.Talk)} in {area.ResRef} at {c.Position.X:0.0},{c.Position.Y:0.0},{c.Position.Z:0.0} seeded={seeded}/{triggers.Length}");
    }

    /// <summary>
    /// 玩家跨区域是「延迟进入」（等客户端渲染完才真正落地，见 GameServer.AreaLoading），
    /// 落地点不是 Jump 里设的那一下，所以真正放到区域里之后要再记一次，见 GameServer.CommitAreaEntry。
    /// </summary>
    public void SeedTriggersAtLanding(Area area, Creature c) => SeedTriggers(area, c);

    /// <summary>A creature jumped from an area to another (its player's client may still be loading the new one).</summary>
    public event Action<Creature, Area>? CreatureLeftArea;

    /// <summary>
    /// Where an object is for the rules that follow it from area to area: its area and position, or, for a player
    /// whose client is still loading the area it is moving to (out of every area until the client is ready, see
    /// GameServer.AreaLoading), that area and the spot it will stand on. Pursuers and associates go by this, so a
    /// player taking a transition is followed as soon as it leaves, not only once its client has finished loading.
    /// </summary>
    public (Area? Area, Vector3 Position) Whereabouts(GameObject o) =>
        o.Area == null && o is Creature { Player: { IsAreaLoading: true, PendingEntry: { } entry } } && entry.Creature == o
            ? (entry.Area, entry.Position) : (o.Area, o.Position);

    /// <summary>A creature changed area (the server sends the new area to its player).</summary>
    public event Action<GameObject, Area>? AreaTransition;

    public void Destroy(GameObject o)
    {
        if (o.IsDestroyed || o.Destroying) return;
        o.Destroying = true;
        if (o is AreaOfEffect endingArea) System<Rules.EffectSystem>().BeforeAreaObjectDestroyed(endingArea);
        if (o is Creature c)
        {
            // Its form's items and the equipment it put away for a polymorph go with it.
            if (c.PolymorphForm != null) System<Rules.EffectSystem>().ForgetPolymorph(c);
            foreach (var item in c.Equipment.Values.Concat(c.Inventory).ToList()) Destroy(item);
        }
        // The area's OnExit runs after the object is gone (GetExitingObject is invalid then).
        if (o is Creature && o.Area is { } area)
        {
            uint id = o.Id;
            After(0, () => RunEvent(area, "OnExit", new EventContext().Set("Exiting", id)));
        }
        if (o is Item lost) Rules.ForkLegacyCost.ItemDestroyed(this, lost);   // 697: a destroyed legacy gives its costs back
        var removedFrom = o.Area;
        RemoveFromArea(o, exitEvent: false);
        o.IsDestroyed = true;
        // A placeable's footprint goes with it (a door's does too: RemoveFromArea took it out just now).
        if (o is AreaOfEffect aoe) System<Rules.EffectSystem>().AreaObjectDestroyed(aoe, removedFrom);
        if (_byTag.TryGetValue(o.Tag, out var list)) list.Remove(o);
        ObjectRemoved?.Invoke(o);
        _objects.Remove(o.Id);
    }

    public void MarkChanged(GameObject o) => ObjectChanged?.Invoke(o);

    readonly PriorityQueue<(Action Action, bool Persist), (double, long)> _timers = new();
    long _timerSeq;

    /// <summary>
    /// Runs engine code after a delay (DestroyObject delays, signalled events), on the game clock, in one order
    /// with DelayCommand and AssignCommand, like the original's event queue.
    /// </summary>
    /// <param name="persist">Whether this pending engine event survives a saved-game reload.</param>
    public void After(double seconds, Action action, bool persist = true) =>
        _timers.Enqueue((action, persist), (GameTime + Math.Max(0, seconds), NextEventSequence(seconds)));

    readonly PriorityQueue<(Action Action, bool Persist), (double, long)> _actionTimers = new();

    /// <summary>The action clock without anyone's held time: what <see cref="AfterAction"/> waits run on.</summary>
    public double ActionTimeNow => Time + _skipped;

    /// <summary>Whether a turn-based encounter is holding the rule clock (a fork addition).</summary>
    public bool RuleHeld => RuleStep != null;

    /// <summary>
    /// Like <see cref="After"/> for a wait that is only what is seen (a blow landing after its swing, a missile in
    /// flight): while a turn-based encounter holds the rule clock it runs on the action clock, so what someone does in
    /// their turn lands in their turn. With no one holding the rule clock the two clocks run alike and this is After.
    /// </summary>
    public void AfterAction(double seconds, Action action, bool persist = true)
    {
        if (RuleStep == null) After(seconds, action, persist);
        else _actionTimers.Enqueue((action, persist), (ActionTimeNow + Math.Max(0, seconds), NextEventSequence(seconds)));
    }

    /// <summary>
    /// Order among queued events due at the same time. Like the original, events queued with no delay run first in
    /// first out, after any delayed ones due then; delayed events due at the same time run last queued first.
    /// </summary>
    public long NextEventSequence(double delay) => delay > 0 ? -++_timerSeq : ++_timerSeq;

    /// <summary>
    /// Runs the events already due before the next creature's AI update: the original runs its event queue before each
    /// single update, so what one creature's update queued with no delay (a shout's OnConversation, say) happens before
    /// the next creature's update (nwserver ai_associate: a henchman whose perception pass came a frame after its
    /// master's got the master's shout first).
    /// </summary>
    public void RunEventsBeforeUpdate() => RunDueEvents();

    /// <summary>Runs engine timers and script commands that are due, in due-time then queued order.</summary>
    void RunDueEvents()
    {
        for (int guard = 0; guard < 20000; guard++)
        {
            // What waits on the action clock (only queued while a turn-based encounter holds the rules) goes first.
            if (_actionTimers.TryPeek(out var seen, out var due) && due.Item1 <= ActionTimeNow) { _actionTimers.Dequeue(); seen.Action(); continue; }
            if (Scripts != null && Scripts.TryRunDueOnActionClock()) continue;
            bool timer = _timers.TryPeek(out var action, out var at) && at.Item1 <= GameTime;
            if (Scripts != null && Scripts.TryPeekDue(out var key) && (!timer || key.CompareTo(at) < 0)) Scripts.RunNext();
            else if (timer) { _timers.Dequeue(); action.Action(); }
            else return;
        }
    }

    /// <summary>Advances the simulation by <paramref name="dt"/> seconds.</summary>
    public void Step(float dt)
    {
        long tickStart = Environment.TickCount64;
        try
        {
            StepCore(dt);
        }
        finally
        {
            long ms = Environment.TickCount64 - tickStart;
            if (ms >= 20) Diagnostics.PerfLog.Append($"[tick] {ms} ms");
        }
    }

    void StepCore(float dt)
    {
        float rule = RuleStep?.Invoke(dt) ?? dt;
        Time += dt;
        RuleTime += rule;
        if (!Clock.Paused) Clock.Advance(rule);
        _actGates?.Begin(dt, rule);
        // Movement covers the time since the last step, so scripts and actions see where creatures are now.
        // Like the original, the most recently created creature moves first (it is the one that bumps).
        foreach (var area in Areas)
        {
            area.CreatureGrid.Sync(area);
            var objects = area.Objects.ToArray();
            for (int i = objects.Length - 1; i >= 0; i--)
                if (objects[i] is Creature c && !c.IsDestroyed && c.Area == area)
                {
                    var before = c.Position;
                    Movement.Step(this, c, dt);
                    Combat.ForkCompanion.CheckShared(this, c);
                    Combat.ForkCompanion.CheckRecharge(this, c);
                    Rules.ForkFamiliarBond.Step(this, c);
                    Rules.CreatureRules.StepBurrow(this, c);
                    Rules.CreatureRules.StepCling(this, c);
                    if (c.Position != before)
                    {
                        Triggers(area, c);
                        if (c.Area == area) CreatureMoved?.Invoke(c, before);
                    }
                }
        }
        RunDueEvents();
        RunPendingSpawns();
        long t0 = Profile != null ? global::System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        Heartbeats();
        if (Profile != null) t0 = Measure("heartbeats", t0);
        foreach (var system in Systems)
        {
            system.Step(dt);
            if (Profile != null) t0 = Measure(system.GetType().Name, t0);
        }
        foreach (var area in Areas)
        {
            var objects = area.Objects.ToArray();
            foreach (var o in objects)
            {
                if (o.IsDestroyed) continue;
                ActionQueues.Step(this, o, dt);
            }
        }
        if (Profile != null) Measure("actions+movement", t0);
    }

    /// <summary>When set, accumulates wall time per world step phase and system (diagnostics: run-module --profile).</summary>
    public Dictionary<string, double>? Profile;

    long Measure(string name, long since)
    {
        long now = global::System.Diagnostics.Stopwatch.GetTimestamp();
        Profile![name] = Profile.GetValueOrDefault(name) + (now - since) * 1000.0 / global::System.Diagnostics.Stopwatch.Frequency;
        return now;
    }

    void Heartbeats()
    {
        if (Scripts == null) return;
        Beat(Module, "Mod_OnHeartbeat");
        foreach (var area in Areas)
        {
            Beat(area, "OnHeartbeat");
            foreach (var o in area.Objects.ToArray())
            {
                switch (o)
                {
                    case Creature creature:
                        if (creature.IsPC) Rules.ForkSunMoon.Tick(this, creature);   // request 604
                        Beat(o, "ScriptHeartbeat");
                        break;
                    case Trigger: Beat(o, "ScriptHeartbeat"); break;
                    case Placeable or Door: Beat(o, "OnHeartbeat"); break;
                    // Measured (encounter_events): an inactive encounter's OnHeartbeat doesn't run.
                    case Encounter { Active: true }: Beat(o, "OnHeartbeat"); break;
                }
            }
        }
    }

    void Beat(GameObject o, string field)
    {
        if (o.IsDestroyed) return;
        // Held by a gate: the beat stays due and fires when it is let go.
        if (_actGates?.HoldsHeartbeat(o) == true) return;
        // On the game clock: a SetTime jump brings every heartbeat due at once (one beat each).
        if (o is Creature cr)
        {
            // The dead have no heartbeat (nwserver ai_melee: a corpse kept with SetIsDestroyable fires none).
            if (cr.IsDead) { cr.HeartbeatNow = false; return; }
            // A creature under a condition with a state script beats whatever its own scripts are (Rules.StateScripts).
            int state = Rules.StateScripts.Row(cr);
            bool own = o.Script(field).Length > 0;
            if (!own && state < 0 && !cr.HeartbeatNow) return;
            if (cr.HeartbeatNow)
            {
                // A condition just landed: the beat is due now (nwserver state_scripts: OnHeartbeat and the state
                // script run in the frame the effect lands), and the next one a period later.
                cr.HeartbeatNow = false;
                o.HeartbeatFirst = false;
            }
            else
            {
                // A creature's beat is due a period after its last one (or its appearance), the period following its AI
                // level at the time: one attacked at very low AI goes into combat at the normal level and beats at the
                // normal pace from then on (nwserver ai_events: first beat 7.7 s after appearing, not 9).
                if (o.NextHeartbeat < 0) { o.NextHeartbeat = GameTime; o.HeartbeatRoll = Random.Shared.NextDouble(); o.HeartbeatFirst = true; return; }
                int level = EffectiveAILevel(cr);
                double due = o.NextHeartbeat + HeartbeatInterval + (level == 0 ? 1.45 + o.HeartbeatRoll * 1.5 + (o.HeartbeatFirst ? 0.9 : 0) : o.HeartbeatRoll * 1.2);
                if (GameTime < due) return;
                o.HeartbeatFirst = false;
            }
            o.NextHeartbeat = GameTime;
            o.HeartbeatRoll = Random.Shared.NextDouble();
            // First its own OnHeartbeat, then the state script; an associate skips its own while it has a state
            // (nwserver state_scripts: a confused henchman of an NPC ran no OnHeartbeat until the confusion ended).
            if (own && !(state >= 0 && Get<Creature>(cr.Master) != null)) RunEvent(o, field, new EventContext());
            if (state >= 0) Rules.StateScripts.Run(this, cr);
            return;
        }
        if (o.Script(field).Length == 0) return;
        if (o.NextHeartbeat < 0)
        {
            // The first beat comes one period after the object appears.
            o.NextHeartbeat = GameTime + HeartbeatPeriod(o);
            return;
        }
        if (GameTime < o.NextHeartbeat) return;
        o.NextHeartbeat = GameTime + HeartbeatPeriod(o);
        RunEvent(o, field, new EventContext());
    }

    /// <summary>
    /// Six seconds; a creature's beat waits for its AI update, which in the original adds 0-1.2 s,
    /// or about 1.5-3 s at AI_LEVEL_VERY_LOW (an area without players).
    /// </summary>
    double HeartbeatPeriod(GameObject o) => o is not Creature c ? HeartbeatInterval
        : HeartbeatInterval + (EffectiveAILevel(c) == 0 ? 1.45 + Random.Shared.NextDouble() * 1.5 : Random.Shared.NextDouble() * 1.2);

    /// <summary>
    /// AI_LEVEL_*: the level set by script; else a player's creature VERY_HIGH and a player's associate HIGH (wherever
    /// it is), normal in combat, low in an area with players and very low without. Players arriving raise the level at
    /// once; after the last one leaves, a creature stays low until its next perception pass (nwmain playerai:
    /// GetAILevel read 4 for her and 3 for her henchman, also in another area; an NPC in the area she jumped to read 1
    /// at once, and went back to 0 about 2 s after she left).
    /// </summary>
    public int EffectiveAILevel(Creature c) =>
        EffectiveAILevel(c, c.HasPlayer || c.Area != null && c.Area.Objects.Any(x => x is Creature { IsPC: true }));

    /// <summary><see cref="EffectiveAILevel(Creature)"/> when the caller already knows whether the area has players.</summary>
    public int EffectiveAILevel(Creature c, bool players) =>
        c.AILevel >= 0 ? c.AILevel : c.HasPlayer ? 4 : Get<Creature>(c.Master) is { IsPC: true } ? 3 : c.InCombat ? 2
        : players || c.Area != null && c.Society.PlayersAtPass == c.Area.Id ? 1 : 0;

    long _aiLevelJoins;

    /// <summary>
    /// Records the creature's AI level; a creature whose level changed joins the end of that level's turn order
    /// (nwserver sched_percept: four observers made in one order and put on AI_LEVEL_NORMAL in another ran their
    /// first perception passes in the SetAILevel order, one frame apart).
    /// </summary>
    public void NoteAILevel(Creature c, int level)
    {
        if (c.AILevelNow == level) return;
        c.AILevelNow = level;
        c.AILevelJoin = ++_aiLevelJoins;
    }

    void Triggers(Area area, Creature c)
    {
        // Cached per area (rebuilt when a trigger is added or removed); an array, so events may change the area safely.
        var triggers = area.TriggerCache ??= area.Objects.OfType<Trigger>().ToArray();
        bool trapEvents = Nwnx.Plugins.EventsPlugin.Listening(this, "NWNX_ON_TRAP_ENTER");
        foreach (var t in triggers)
        {
            if (t.IsDestroyed || t.Area != area) continue;
            bool inside = t.Contains(c.Position);
            if (!inside && trapEvents) Nwnx.NwnxTraps.Left(t, c);
            if (inside && t.TriggerType == Trigger.TypeTrap && !t.Inside.Contains(c.Id))
            {
                // A trap trigger notices only creatures it goes off for: the trap's script first, then OnEnter,
                // both while it is still armed; a one-shot trap trigger then goes away (trap_trigger, traprules).
                // NWNX_ON_TRAP_ENTER as a creature steps in, whether or not the trap goes off for it (nwnx_events_traps;
                // TRAP_FORCE_SET only in the _BEFORE half); a skip leaves the trap unsprung.
                var trapEvent = Nwnx.NwnxTraps.Entering(this, t, c);
                if (!WorldObjects.TrapSystem.Notices(this, t, c)) { trapEvent?.Remove("TRAP_FORCE_SET").After(); continue; }
                t.Inside.Add(c.Id);
                if (trapEvent?.Skipped == true) { trapEvent.Remove("TRAP_FORCE_SET").After(); continue; }
                WorldObjects.TrapSystem.Fire(this, t, c);
                if (!t.IsDestroyed) RunEvent(t, "ScriptOnEnter", new EventContext().Set("Entering", c.Id));
                TriggerEntered?.Invoke(t, c);
                WorldObjects.TrapSystem.Spent(this, t);
                trapEvent?.Remove("TRAP_FORCE_SET").After();
            }
            else if (inside && t.Inside.Add(c.Id))
            {
                // 临时诊断：记录触发器进入（谁、哪个触发器、跑哪个脚本）
                Console.WriteLine($"[trig] {c.DisplayName(Resources.Talk)} entered '{t.Tag}' in {area.ResRef} script='{t.Script("ScriptOnEnter")}' at {c.Position.X:0.0},{c.Position.Y:0.0},{c.Position.Z:0.0}");
                RunEvent(t, "ScriptOnEnter", new EventContext().Set("Entering", c.Id));
                TriggerEntered?.Invoke(t, c);
            }
            else if (!inside && t.Inside.Remove(c.Id))
                RunEvent(t, "ScriptOnExit", new EventContext().Set("Exiting", c.Id));
        }
    }

    /// <summary>A creature moved this step (after its triggers ran), with where it stood before.</summary>
    public event Action<Creature, Vector3>? CreatureMoved;

    /// <summary>A creature walked into a trigger (area transitions are handled by the server).</summary>
    public event Action<Trigger, Creature>? TriggerEntered;
}
