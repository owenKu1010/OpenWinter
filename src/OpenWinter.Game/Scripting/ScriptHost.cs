using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Scripting;

/// <summary>Marks a static method <c>object? M(Call c)</c> as the implementation of an nwscript.nss function.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class NwFuncAttribute : Attribute
{
    public string Name { get; }
    public NwFuncAttribute(string name) { Name = name; }
}

/// <summary>Event data scripts read with GetEnteringObject, GetLastUsedBy, GetUserDefinedEventNumber, ...</summary>
public sealed class EventContext
{
    public readonly Dictionary<string, object> Values = new(StringComparer.Ordinal);
    public uint Obj(string key) => Values.TryGetValue(key, out var v) && v is uint u ? u : GameObject.InvalidId;
    public int Int(string key) => Values.TryGetValue(key, out var v) && v is int i ? i : 0;
    public string Str(string key) => Values.TryGetValue(key, out var v) && v is string s ? s : "";
    public EventContext Set(string key, object value) { Values[key] = value; return this; }
    /// <summary>Return synchronous event edits without leaking script identity or call parameters.</summary>
    public void CopyPayloadFrom(EventContext child)
    {
        foreach (var (key, value) in child.Values)
            if (key is not ("EventScriptType" or "DirectEventScriptType")
                && !key.StartsWith("param:", StringComparison.Ordinal)) Values[key] = value;
    }

    /// <summary>
    /// Event values the original keeps on the object, so they answer after the event too. The user, opener and closer
    /// have rules of their own (GameObject.NoteActor).
    /// </summary>
    static readonly HashSet<string> KeptKeys = new(StringComparer.Ordinal)
    {
        "Entering", "Exiting", "Clicking", "LockedBy", "UnlockedBy", "Disturber", "DisturbItem", "DisturbType",
        "Speaker", "ListenPatternNumber", "MatchedSubstrings",
        "Perceived", "PerceptionSeen", "PerceptionHeard", "PerceptionVanished", "PerceptionInaudible",
        "ActivatedItem", "Activator", "ActivatedTarget", "ActivatedLocation", "AcquiredItem", "AcquiredFrom", "AcquiredBy", "AcquiredStack",
        "LostItem", "LostBy", "LevellingUp", "PlayerDied", "PlayerDying", "Respawner", "Rester", "RestEventType",
    };
    /// <summary>The kept values that belong to the module whatever object asks (item activation, rest, death, level-up).</summary>
    static readonly HashSet<string> ModuleKeys = new(StringComparer.Ordinal)
    {
        "ActivatedItem", "Activator", "ActivatedTarget", "ActivatedLocation", "AcquiredItem", "AcquiredFrom", "AcquiredBy", "AcquiredStack",
        "LostItem", "LostBy", "LevellingUp", "PlayerDied", "PlayerDying", "Respawner", "Rester", "RestEventType",
    };

    /// <summary>Remembers on <paramref name="o"/> what its event carries (called for every event, scripted or not).</summary>
    public static void Keep(GameObject o, EventContext ctx)
    {
        // A heard line replaces the last one whole: its matched text does not outlive a later event without any.
        if (ctx.Values.ContainsKey("ListenPatternNumber")) o.LastEvent?.Remove("MatchedSubstrings");
        foreach (var (key, value) in ctx.Values)
            if (KeptKeys.Contains(key)) (o.LastEvent ??= new(StringComparer.Ordinal))[key] = value;
    }

    /// <summary>The running event's value, else what <paramref name="holder"/> (or the module, for module values) last kept.</summary>
    public bool TryValue(string key, GameObject? holder, GameObject? module, out object value)
    {
        if (Values.TryGetValue(key, out value!)) return true;
        if (holder?.LastEvent != null && holder.LastEvent.TryGetValue(key, out value!)) return true;
        if (module?.LastEvent != null && ModuleKeys.Contains(key) && module.LastEvent.TryGetValue(key, out value!)) return true;
        value = null!;
        return false;
    }

    public EventContext Clone()
    {
        var c = new EventContext();
        foreach (var kv in Values) c.Values[kv.Key] = kv.Value;
        return c;
    }
}

/// <summary>One engine call: arguments in declaration order plus access to the world.</summary>
public sealed class Call
{
    public required ScriptHost Host;
    public required ScriptThread Thread;
    public required NssFunction Function;
    public required object?[] Args;

    public World World => Host.World;
    public uint SelfId => Thread.Self;
    public GameObject? Self => World.Get(Thread.Self);
    public EventContext Event => Host.CurrentEvent;
    /// <summary>An event value: the running event's, else the one <paramref name="holder"/> (default OBJECT_SELF) kept.</summary>
    public object? Kept(string key, GameObject? holder = null) =>
        Event.TryValue(key, holder ?? Self, World.Module, out var v) ? v : null;
    /// <summary>A kept object id that still exists, else OBJECT_INVALID.</summary>
    public uint KeptObj(string key, GameObject? holder = null) =>
        Kept(key, holder) is uint id && World.Get(id) != null ? id : GameObject.InvalidId;
    public int KeptInt(string key, int fallback = 0, GameObject? holder = null) => Kept(key, holder) is int i ? i : fallback;

    public int I(int i, int fallback = 0) => i < Args.Length && Args[i] is int v ? v : fallback;
    public float F(int i, float fallback = 0) => i < Args.Length && Args[i] is float v ? v : fallback;
    public string S(int i) => i < Args.Length && Args[i] is string v ? v : "";
    public uint O(int i) => i < Args.Length && Args[i] is uint v ? v : GameObject.InvalidId;
    public GameObject? Obj(int i) => World.Get(O(i));
    public T? Obj<T>(int i) where T : GameObject => World.Get(O(i)) as T;
    public Vector3 V(int i) => i < Args.Length && Args[i] is Vector3 v ? v : Vector3.Zero;
    public Location L(int i) => i < Args.Length && Args[i] is Location v ? v : Location.Invalid;
    public Effect E(int i) => i < Args.Length && Args[i] is Effect v ? v : new Effect { Type = -1 };
    public ItemProperty IP(int i) => i < Args.Length && Args[i] is ItemProperty v ? v : new ItemProperty();
    public Talent T(int i) => i < Args.Length && Args[i] is Talent v ? v : new Talent { Type = -1 };
    public ScriptEvent Ev(int i) => i < Args.Length && Args[i] is ScriptEvent v ? v : new ScriptEvent();
    public JsonValue J(int i) => i < Args.Length && Args[i] is JsonValue v ? v : JsonValue.Null;
    public SqlQuery Q(int i) => i < Args.Length && Args[i] is SqlQuery v ? v : new SqlQuery();
    public Cassowary C(int i) => i < Args.Length && Args[i] is Cassowary v ? v : new Cassowary();
    public ScriptSituation? A(int i) => i < Args.Length ? Args[i] as ScriptSituation : null;

    /// <summary>The target object argument, defaulting to OBJECT_SELF when invalid is not meaningful.</summary>
    public GameObject? ObjOrSelf(int i) => World.Get(O(i)) ?? Self;
}

/// <summary>
/// Runs scripts against the world: binds engine functions, keeps the event
/// context stack, and schedules delayed and assigned commands.
/// </summary>
public sealed partial class ScriptHost : IScriptEngine
{
    readonly Func<Call, object?>?[] _impl;
    readonly Dictionary<int, string> _owners = new();
    /// <summary>Functions implemented in more than one place (a merge mistake: one silently wins).</summary>
    public readonly List<string> DuplicateImplementations = new();
    readonly HashSet<string> _missingLogged = new();
    readonly Dictionary<string, NcsProgram?> _programs = new(StringComparer.OrdinalIgnoreCase);
    readonly Stack<EventContext> _events = new();
    readonly PriorityQueue<(ScriptSituation Situation, uint Self, IReadOnlyList<(uint, string, int)>? Shown), (double, long)> _scheduled = new();
    public readonly ShownLocals Shown = new();
    long _seq;
    int _depth;
    /// <summary>The event value that carries <see cref="ScriptSituation.Swap"/> to the effects a delayed command makes and the commands it delays in turn.</summary>
    public const string SwapKey = "EnergySwap";
    /// <summary>The event value that carries <see cref="ScriptSituation.Cast"/> the same way.</summary>
    public const string CastKey = "SpellCastChange";

    public World World { get; }
    public NssDefinitions Definitions { get; }
    public ScriptVM VM { get; }
    public Action<string> Log = Console.WriteLine;
    /// <summary>Called before every engine function call (diagnostics and tests).</summary>
    public Action<Call>? Trace;
    /// <summary>Counts of calls to functions without an implementation (for the coverage report).</summary>
    public readonly Dictionary<string, int> MissingCalls = new();
    public long ScriptsRun { get; private set; }
    /// <summary>SetScriptParam values waiting for the next ExecuteScript.</summary>
    public readonly Dictionary<string, string> PendingParams = new();

    public EventContext CurrentEvent => _events.Count > 0 ? _events.Peek() : Empty;
    static readonly EventContext Empty = new();

    public ScriptHost(World world, NssDefinitions definitions)
    {
        World = world;
        Definitions = definitions;
        VM = new ScriptVM(definitions, this);
        _impl = new Func<Call, object?>?[definitions.Functions.Count];
        foreach (var type in typeof(ScriptHost).Assembly.GetTypes())
            foreach (var m in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                foreach (var attr in m.GetCustomAttributes<NwFuncAttribute>())
                {
                    if (!definitions.ByName.TryGetValue(attr.Name, out var f)) continue;
                    if (_impl[f.Index] != null && _owners.TryGetValue(f.Index, out var prior))
                        DuplicateImplementations.Add($"{attr.Name}: {prior} and {type.Name}.{m.Name}");
                    _impl[f.Index] = m.CreateDelegate<Func<Call, object?>>();
                    _owners[f.Index] = $"{type.Name}.{m.Name}";
                }
    }

    public int ImplementedCount => _impl.Count(f => f != null);
    public IEnumerable<string> Unimplemented => Definitions.Functions.Where(f => _impl[f.Index] == null).Select(f => f.Name);

    public static NssDefinitions LoadDefinitions(ResMan rm)
    {
        var bytes = rm.Read("nwscript", ResType.Nss) ?? throw new FileNotFoundException("nwscript.nss not found in resources");
        return NssDefinitions.Parse(OpenWinter.Aurora.Text.Windows1252.GetString(bytes));
    }

    NcsProgram? Program(string resref)
    {
        if (_programs.TryGetValue(resref, out var p)) return p;
        var bytes = World.Resources.Read(resref, ResType.Ncs);
        try { p = bytes == null ? null : new NcsProgram(resref.ToLowerInvariant(), bytes); }
        catch (InvalidDataException e) { Log($"[script error] {e.Message}"); p = null; }
        _programs[resref] = p;
        return p;
    }

    public bool Exists(string resref) => !string.IsNullOrEmpty(resref) && Program(resref) != null;

    /// <summary>Makes a compiled program available under a script name (CompileScript).</summary>
    public void Register(string resref, NcsProgram program) => _programs[resref] = program;

    /// <summary>Whether a script of that name can be run (it is loaded or can be read and compiled).</summary>
    public bool Has(string resref) => !string.IsNullOrEmpty(resref) && Program(resref) != null;

    /// <summary>Drops a loaded script, so its next run reads it from the resources again.</summary>
    public void Forget(string resref) => _programs.Remove(resref);

    /// <summary>Source of an include (or any script) as the compiler sees it, through the resource manager.</summary>
    public string? ScriptSource(string resref) =>
        World.Resources.Read(resref, ResType.Nss) is { } b ? OpenWinter.Aurora.Text.Windows1252.GetString(b) : null;

    /// <summary>Runs a script with OBJECT_SELF = <paramref name="self"/>. Returns the StartingConditional result (0 if none or on error).</summary>
    public int Run(string resref, uint self, EventContext? ev = null)
    {
        if (string.IsNullOrEmpty(resref)) return 0;
        if (Rules.ForkSystems.ReplacesScript(World, resref)) return 0;   // request 535: a PRC8 script the new version of a system does itself
        var program = Program(resref);
        if (program == null) return 0;
        return Run(program, resref, self, ev);
    }

    /// <summary>True when the last script run by <see cref="Run(NcsProgram, string, uint, EventContext?)"/> stopped on an error.</summary>
    public bool LastRunFailed { get; private set; }

    /// <summary>Runs a loaded program (a module script, or a compiled chunk) as <paramref name="name"/>.</summary>
    public int Run(NcsProgram program, string name, uint self, EventContext? ev = null)
    {
        LastRunFailed = false;
        // Scripts nest at most 8 deep (recursion levels 0-7); deeper ExecuteScripts quietly do nothing.
        if (_depth >= MaxRecursion) return 0;
        _events.Push(ev ?? CurrentEvent.Clone());
        // What an energy-substituted spell left behind runs with the swap (its descriptor).
        switch (World.Get(self))
        {
            case AreaOfEffect { SwapEnergy: not 0 } aoe: CurrentEvent.Set(SwapKey, (aoe.Creator, aoe.SwapEnergy)); break;
            case Placeable p when Spells.SpellSystem.Substituted(p) is { } mark: CurrentEvent.Set(SwapKey, mark); break;
        }
        _depth++;
        try
        {
            ScriptsRun++;
            return VM.Run(program, self);
        }
        catch (ScriptException e)
        {
            LastRunFailed = true;
            ReportError(name, self, e.Message);
            if (e.AbortsCallers && _depth > 1) throw;
            return 0;
        }
        finally
        {
            _depth--;
            _events.Pop();
        }
    }

    /// <summary>Runs a stored action now.</summary>
    public void Run(ScriptSituation s, uint self, EventContext? ev = null)
    {
        _events.Push(ev ?? CurrentEvent.Clone());
        // Only the energy swap and the cast's other changes go with it: a delayed command is in no spell event (GetSpellId, the effects' spell ids).
        if (s.Swap is { } swap) CurrentEvent.Set(SwapKey, swap);
        if (s.Cast is { } cast) CurrentEvent.Set(CastKey, cast);
        _depth++;
        var spells = World.System<Spells.SpellSystem>();
        int impact = spells.ImpactMeta;
        if (s.ReachMeta != 0) spells.ImpactMeta = s.ReachMeta;   // a later quake or blast reaches as far as the first
        try { VM.Run(s, self); }
        catch (ScriptException e)
        {
            ReportError(s.ScriptName, self, e.Message);
            if (e.AbortsCallers && _depth > 1) throw;
        }
        finally { spells.ImpactMeta = impact; _depth--; _events.Pop(); }
    }

    /// <summary>Logs an aborted script in the original's format ("Script error: name OID: ..., Tag: ..., ERROR: ...").</summary>
    void ReportError(string script, uint self, string message) =>
        Log($"[script error] Script error: {script} OID: {self:x8}, Tag: {World.Get(self)?.Tag ?? ""}, ERROR: {message}");

    /// <summary>
    /// Schedules a stored action (DelayCommand; AssignCommand uses zero delay so it runs after the current script).
    /// Zero delays run in the order given; real delays that fall due together run newest first, as in the original.
    /// </summary>
    public void Schedule(double delaySeconds, ScriptSituation s, uint self)
    {
        // While a turn-based encounter holds the rule clock (a fork addition), a wait shorter than a round is what is
        // seen of something done now (a spell script's delayed damage): it runs on the action clock, in this turn.
        if (World.RuleHeld && delaySeconds > 0 && delaySeconds < SeenDelayLimit)
            _scheduledSeen.Enqueue((s, self, Shown.Capture()), (World.ActionTimeNow + delaySeconds, _seq = World.NextEventSequence(delaySeconds)));
        else
            _scheduled.Enqueue((s, self, Shown.Capture()), (World.GameTime + Math.Max(0, delaySeconds), _seq = World.NextEventSequence(delaySeconds)));
    }

    /// <summary>Delays under this many seconds run on the action clock while the rule clock is held: one round.</summary>
    public const double SeenDelayLimit = 6.0;
    readonly PriorityQueue<(ScriptSituation Situation, uint Self, IReadOnlyList<(uint, string, int)>? Shown), (double, long)> _scheduledSeen = new();

    const double PostponedBy = 1e-3;
    long _postponed = long.MaxValue / 2;

    /// <summary>
    /// Moves the commands these objects are to run later by the time that just passed (the rule clock's, and the
    /// action clock's for those waiting on it): what a gate holds with <see cref="ActHold.Commands"/> comes due as
    /// much later as it was held.
    /// </summary>
    internal void Postpone(HashSet<uint> owners, double rule, double action)
    {
        Shift(_scheduled, rule);
        Shift(_scheduledSeen, action);
        void Shift(PriorityQueue<(ScriptSituation Situation, uint Self, IReadOnlyList<(uint, string, int)>? Shown), (double, long)> queue, double by)
        {
            if (by <= 0 || queue.Count == 0) return;
            bool any = false;
            foreach (var (e, _) in queue.UnorderedItems) if (owners.Contains(e.Self)) { any = true; break; }
            if (!any) return;
            var items = queue.UnorderedItems.ToList();
            queue.Clear();
            foreach (var (e, p) in items) queue.Enqueue(e, owners.Contains(e.Self) ? (p.Item1 + by, p.Item2) : p);
        }
    }

    /// <summary>Runs the next command waiting on the action clock, if one is due.</summary>
    public bool TryRunDueOnActionClock()
    {
        if (!_scheduledSeen.TryPeek(out _, out var key) || key.Item1 > World.ActionTimeNow) return false;
        RunItem(_scheduledSeen.Dequeue());
        return true;
    }

    /// <summary>The due time and order of the next command, if it is due (the world runs it in turn with engine events).</summary>
    public bool TryPeekDue(out (double, long) key) => _scheduled.TryPeek(out _, out key) && key.Item1 <= World.GameTime;

    /// <summary>Runs the next queued command.</summary>
    public void RunNext()
    {
        RunItem(_scheduled.Dequeue());
    }

    void RunItem((ScriptSituation Situation, uint Self, IReadOnlyList<(uint, string, int)>? Shown) item)
    {
        if (World.Get(item.Self) is not { } owner) return; // owner destroyed: the command is dropped
        // An owner stopped altogether (ActHold.Commands) runs nothing: the command waits, in its place among the others.
        if (World.ActGates.HoldsCommands(owner)) { _scheduled.Enqueue(item, (World.GameTime + PostponedBy, ++_postponed)); return; }
        World.SpawnIfPending(owner);
        using var shown = Shown.Show(World, item.Shown);
        Run(item.Situation, item.Self);
    }

    public int PendingCommands => _scheduled.Count + _scheduledSeen.Count;

    public const int MaxRecursion = 8;

    object? IScriptEngine.Call(ScriptThread thread, NssFunction function, object?[] args)
    {
        if (function.Index < 0)
        {
            // Engine-structure constant: json literals (text), otherwise the type's empty value (LOCATION_INVALID).
            if (args.Length > 1 && args[1] is string text) return Functions.JsonFunctions.ParseScript(text);
            return args.Length > 0 && args[0] is int type ? DefaultEngineValue((NssType)((int)NssType.Effect + (type - 0x10))) : null;
        }
        var impl = _impl[function.Index];
        if (Trace != null) Trace(new Call { Host = this, Thread = thread, Function = function, Args = args });
        if (impl == null)
        {
            MissingCalls[function.Name] = MissingCalls.GetValueOrDefault(function.Name) + 1;
            if (_missingLogged.Add(function.Name)) Log($"[script] not implemented: {function.Name} (in {thread.Program.Name})");
            return DefaultResult(function.Returns);
        }
        if (World.Profile is not { } profile) return Invoke(impl, thread, function, args);
        long start = global::System.Diagnostics.Stopwatch.GetTimestamp();
        var result = Invoke(impl, thread, function, args);
        string key = "fn " + function.Name;
        profile[key] = profile.GetValueOrDefault(key) + (global::System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / global::System.Diagnostics.Stopwatch.Frequency;
        return result;
    }

    /// <summary>A failing engine function aborts the calling script instead of taking the server down.</summary>
    object? Invoke(Func<Call, object?> impl, ScriptThread thread, NssFunction function, object?[] args)
    {
        try { return impl(new Call { Host = this, Thread = thread, Function = function, Args = args }); }
        catch (Exception e) when (e is not ScriptException and not ScriptThread.AbortSignal)
        {
            throw new ScriptException($"{function.Name}: {e.GetType().Name}: {e.Message}");
        }
    }

    object? DefaultResult(NssType t) => t switch
    {
        NssType.Int => 0,
        NssType.Float => 0f,
        NssType.String => "",
        NssType.Object => GameObject.InvalidId,
        NssType.Vector => Vector3.Zero,
        NssType.Void => null,
        _ => DefaultEngineValue(t),
    };

    public object DefaultEngineValue(NssType type) => type switch
    {
        NssType.Effect => new Effect { Type = -1 },
        NssType.Event => new ScriptEvent(),
        NssType.Location => Location.Invalid,
        NssType.Talent => new Talent { Type = -1 },
        NssType.ItemProperty => new ItemProperty { Unset = true },
        NssType.SqlQuery => new SqlQuery(),
        NssType.Cassowary => new Cassowary(),
        NssType.Json => JsonValue.Null,
        _ => 0,
    };

    public bool EngineEquals(NssType type, object? a, object? b) => type switch
    {
        NssType.Location => a is Location la && b is Location lb && la == lb,
        NssType.Json => Functions.JsonFunctions.DeepEquals(a as JsonValue, b as JsonValue),
        // Measured on the original (parity suite effect_equality): effects and item properties are equal only as the same
        // value, except that two never set are equal (PRC8's prc_inc_combat tests "eDamage != eInvalid"); talents compare by
        // what they are.
        NssType.Effect => ReferenceEquals(a, b) || a is Effect { Type: -1 } && b is Effect { Type: -1 },
        NssType.ItemProperty => ReferenceEquals(a, b) || a is ItemProperty { Unset: true } && b is ItemProperty { Unset: true },
        NssType.Talent => ReferenceEquals(a, b) || a is Talent ta && b is Talent tb && ta.Type == tb.Type && ta.Id == tb.Id,
        _ => ReferenceEquals(a, b),
    };
}
