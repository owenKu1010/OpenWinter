using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Players;

/// <summary>A quest category from module.jrl.</summary>
public sealed class JournalCategory
{
    public required string Tag;
    public LocString Name = new();
    public int XP, Priority, Picture;
    public string Comment = "";
    /// <summary>Entries by ID (the quest state).</summary>
    public readonly SortedDictionary<int, JournalEntry> Entries = new();
}

public sealed class JournalEntry
{
    public int Id;
    public bool End;
    public LocString Text = new();
}

/// <summary>
/// The module journal (module.jrl) and per-player quest state (docs/JOURNAL.md). The engine keeps a quest's state in
/// the local int "NW_JOURNAL_ENTRY" + tag of the creature, which the stock include scripts read; quest experience is
/// scripted (GetJournalQuestExperience + GiveXPToCreature), never given by the engine.
/// </summary>
public sealed class JournalService : IWorldSystem
{
    public const string LocalPrefix = "NW_JOURNAL_ENTRY";

    readonly World _world;
    Dictionary<string, JournalCategory>? _categories;

    /// <summary>Party membership for bAllPartyMembers (tests can replace it); defaults to the player's party.</summary>
    public static Func<World, Creature, IEnumerable<Creature>>? PartyMembers;

    public JournalService(World world)
    {
        _world = world;
        // Custom entries belong to one login's character: they go when it leaves.
        world.ObjectRemoved += o => _custom.Remove(o.Id);
    }

    public void Step(float dt) { }

    public IReadOnlyDictionary<string, JournalCategory> Categories => _categories ??= Load(_world.Resources);

    public static Dictionary<string, JournalCategory> Load(ResMan rm)
    {
        // Quest tags are case-sensitive (journal_funcs: GetJournalQuestExperience("Q_A") of "q_a" reads 0).
        var result = new Dictionary<string, JournalCategory>(StringComparer.Ordinal);
        var jrl = rm.ReadGff("module", ResType.Jrl);
        if (jrl == null) return result;
        foreach (var c in jrl.GetList("Categories"))
        {
            var cat = new JournalCategory
            {
                Tag = c.GetString("Tag"),
                Name = c.GetLocString("Name"),
                XP = (int)c.GetInt("XP"),
                Priority = (int)c.GetInt("Priority"),
                Picture = (int)c.GetInt("Picture", 65535),
                Comment = c.GetString("Comment"),
            };
            foreach (var e in c.GetList("EntryList"))
            {
                int id = (int)e.GetInt("ID");
                cat.Entries[id] = new JournalEntry { Id = id, End = e.GetInt("End") != 0, Text = e.GetLocString("Text") };
            }
            result.TryAdd(cat.Tag, cat);
        }
        return result;
    }

    public int Experience(string tag) => Categories.TryGetValue(tag, out var c) ? c.XP : 0;

    IEnumerable<Creature> Party(Creature pc)
    {
        if (PartyMembers != null) return PartyMembers(_world, pc);
        var parties = _world.System<Society.PartyService>();
        return parties.Members(parties.Ensure(pc));
    }

    /// <summary>
    /// Who an update reaches (journal_funcs, journalpc): with bAllPlayers every player and nobody else; otherwise the
    /// creature itself (a non-player creature too: it gets the local), and with bAllPartyMembers a player's party's
    /// players. A henchman's update reaches only the henchman (its master's journal and local stayed as they were).
    /// </summary>
    IEnumerable<Creature> Targets(Creature? who, bool party, bool all)
    {
        if (all) return _world.ConnectedPCs.ToList();
        if (who == null) return Array.Empty<Creature>();
        var list = new List<Creature> { who };
        if (party && who.IsPC) list.AddRange(Party(who).Where(p => p.IsPC));
        return list.Distinct().ToList();
    }

    /// <summary>
    /// AddJournalQuestEntry. Measured on nwserver (journal_funcs): the engine keeps the state in the local int
    /// "NW_JOURNAL_ENTRY" + szPlotID (the tag as given) of every creature it reaches, players or not, whether or not
    /// module.jrl has the quest or entry; without bAllowOverrideHigher a state not above that local is ignored (a
    /// script-set local counts). A player's journal shows the entry when module.jrl has it.
    /// </summary>
    public void Add(string tag, int state, Creature? who, bool allPartyMembers, bool allPlayers, bool allowOverrideHigher)
    {
        Categories.TryGetValue(tag, out var cat);
        JournalEntry? entry = null;
        cat?.Entries.TryGetValue(state, out entry);
        foreach (var target in Targets(who, allPartyMembers, allPlayers))
        {
            string key = LocalPrefix + tag;
            if (!allowOverrideHigher && target.Locals.Ints.GetValueOrDefault(key) >= state) continue;
            target.Locals.Ints[key] = state;
            // A player's journal changes when module.jrl has the quest; an entry it lacks still updates it (journalpc:
            // state 7 of a three-entry quest printed "Your journal has been updated.").
            if (!target.IsPC || cat == null) continue;
            target.Journal.TryGetValue(cat.Tag, out var current);
            var next = new JournalState { Tag = cat.Tag, State = state, Day = DayStamp(), Time = TimeStamp() };
            if (current != null && current.State != state)
            {
                next.Earlier.AddRange(current.Earlier.Where(e => e.State != state));
                next.Earlier.Add((current.State, current.Day, current.Time));
            }
            else if (current != null) next.Earlier.AddRange(current.Earlier);
            target.Journal[cat.Tag] = next;
            _world.Events.Quest(target, cat.Tag, state, false);   // 接口 498
            _world.Output?.Notify("journal", target, Describe(target, cat, entry, next, update: !UpdateLineHidden(target)), target);
        }
    }

    /// <summary>RemoveJournalQuestEntry: clears the local (exact tag) and the player's journal entry.</summary>
    public void Remove(string tag, Creature? who, bool allPartyMembers, bool allPlayers)
    {
        foreach (var target in Targets(who, allPartyMembers, allPlayers))
        {
            target.Locals.Ints.Remove(LocalPrefix + tag);
            if (!target.IsPC || !target.Journal.Remove(tag)) continue;
            _world.Events.Quest(target, tag, 0, true);   // 接口 498
            // The original prints the journal line for a removal too, with the quest's name.
            string name = Categories.TryGetValue(tag, out var cat) ? Name(target, cat) : tag;
            _world.Output?.Notify("journal", target, new { tag, name, removed = true, update = !UpdateLineHidden(target) }, target);
        }
    }

    /// <summary>An entry a script gave one player (NWNX_Player_AddCustomJournalEntry), outside module.jrl.</summary>
    public sealed record CustomEntry(string Tag, string Name, string Text, int State, int Priority, bool Completed, bool Displayed,
        int Day, int Time);

    readonly Dictionary<uint, Dictionary<string, CustomEntry>> _custom = new();

    /// <summary>A player's custom entries by tag (they last until the player next enters).</summary>
    public IReadOnlyDictionary<string, CustomEntry> CustomEntries(Creature pc) =>
        _custom.TryGetValue(pc.Id, out var d) ? d : new Dictionary<string, CustomEntry>();

    /// <summary>
    /// Adds or replaces (by tag) a custom entry in a player's journal and returns how many quests the journal holds.
    /// <paramref name="silent"/> skips the journal-updated line.
    /// </summary>
    public int AddCustom(Creature pc, CustomEntry entry, bool silent)
    {
        if (!_custom.TryGetValue(pc.Id, out var list)) _custom[pc.Id] = list = new Dictionary<string, CustomEntry>(StringComparer.Ordinal);
        list[entry.Tag] = entry;
        _world.Output?.Notify("journal", pc, DescribeCustom(entry, update: !silent && !UpdateLineHidden(pc)), pc);
        return pc.Journal.Keys.Concat(list.Keys).Distinct(StringComparer.Ordinal).Count();
    }

    static object DescribeCustom(CustomEntry e, bool update) => new
    {
        tag = e.Tag, state = e.State, name = e.Name, text = e.Text, end = e.Completed, update, priority = e.Priority,
        picture = -1, xp = 0, day = e.Day, time = e.Time, history = Array.Empty<object>(), removed = false,
    };

    // ------------------------------------------------------------------ request 490: dynamic quests

    /// <summary>The prefix of the character's local string that holds a dynamic quest (the rest is its id); locals go with the character, so they are saved with it.</summary>
    public const string DynamicPrefix = "OW_DQ_";
    public const int DynamicGoing = 0, DynamicDone = 1, DynamicFailed = 2;

    /// <summary>A quest made at run time (not in module.jrl): <c>State</c> 0 going, 1 done, 2 failed; <c>Source</c> who gave it (a name for the journal).</summary>
    public sealed record DynamicQuest(string Id, string Title, string Text, int State, string Source, int Day, int Time);

    sealed class DynamicJson { public string T { get; set; } = ""; public string X { get; set; } = ""; public int S { get; set; } public string F { get; set; } = ""; public int D { get; set; } public int M { get; set; } }

    static string CleanId(string id) => id.Trim() is { Length: > 48 } t ? t[..48] : id.Trim();

    /// <summary>
    /// Writes (or changes) the dynamic quest <paramref name="id"/> in the journal of <paramref name="pc"/>, and of the players of their party with <paramref name="party"/>:
    /// title, text, state (0 going, 1 done, 2 failed, others are kept going) and where it came from. A quest that was there keeps the day and time it was
    /// first written. They show in the journal like any quest, are kept with the character, and raise <c>world.Events.QuestChanged</c>. Returns how many players were told.
    /// </summary>
    public int SetDynamic(Creature pc, string id, string title, string text, int state = DynamicGoing, string source = "", bool party = false)
    {
        id = CleanId(id);
        if (id.Length == 0 || title.Trim().Length == 0) return 0;
        if (state is < 0 or > 2) state = DynamicGoing;
        int n = 0;
        foreach (var target in Targets(pc, party, all: false).Where(t => t.IsPC))
        {
            var old = Dynamic(target, id);
            var q = new DynamicQuest(id, title.Trim(), text, state, source, old?.Day ?? DayStamp(), old?.Time ?? TimeStamp());
            target.Locals.Strings[DynamicPrefix + id] = System.Text.Json.JsonSerializer.Serialize(new DynamicJson { T = q.Title, X = q.Text, S = q.State, F = q.Source, D = q.Day, M = q.Time });
            target.Locals.Touch(DynamicPrefix + id);
            _world.Output?.Notify("journal", target, DescribeDynamic(q, update: !UpdateLineHidden(target) && (old == null || old.State != state || old.Text != text)), target);
            _world.Events.Quest(target, id, state, false);
            n++;
        }
        return n;
    }

    /// <summary>Takes the dynamic quest out of the journal (of the party's players too with <paramref name="party"/>). Returns how many players had it.</summary>
    public int RemoveDynamic(Creature pc, string id, bool party = false)
    {
        id = CleanId(id);
        int n = 0;
        foreach (var target in Targets(pc, party, all: false).Where(t => t.IsPC))
        {
            if (!target.Locals.Strings.Remove(DynamicPrefix + id)) continue;
            _world.Output?.Notify("journal", target, new { tag = DynamicTag(id), name = id, removed = true, update = false }, target);
            _world.Events.Quest(target, id, 0, true);
            n++;
        }
        return n;
    }

    /// <summary>One dynamic quest of a player (null: none with that id).</summary>
    public DynamicQuest? Dynamic(Creature pc, string id)
    {
        id = CleanId(id);
        if (!pc.Locals.Strings.TryGetValue(DynamicPrefix + id, out var json)) return null;
        try
        {
            var j = System.Text.Json.JsonSerializer.Deserialize<DynamicJson>(json);
            return j == null ? null : new DynamicQuest(id, j.T, j.X, j.S, j.F, j.D, j.M);
        }
        catch (System.Text.Json.JsonException) { return null; }
    }

    /// <summary>Every dynamic quest of a player, oldest first.</summary>
    public IReadOnlyList<DynamicQuest> ListDynamic(Creature pc) =>
        pc.Locals.Strings.Keys.Where(k => k.StartsWith(DynamicPrefix, StringComparison.Ordinal)).ToList()
            .Select(k => Dynamic(pc, k[DynamicPrefix.Length..])).Where(q => q != null).Select(q => q!).OrderBy(q => q.Day).ThenBy(q => q.Time).ToList();

    /// <summary>The tag the client knows a dynamic quest by (it can't clash with a module quest's).</summary>
    public static string DynamicTag(string id) => "dyn:" + id;

    static object DescribeDynamic(DynamicQuest q, bool update) => new
    {
        tag = DynamicTag(q.Id), state = q.State, name = q.Title, text = q.Text, end = q.State != DynamicGoing, failed = q.State == DynamicFailed, update,
        priority = 50, picture = -1, xp = 0, day = q.Day, time = q.Time, history = Array.Empty<object>(), removed = false,
        dynamic = true, source = q.Source,
    };

    /// <summary>NWNX_Feedback can hide the "Your journal has been updated." line (and the journal button's flash).</summary>
    bool UpdateLineHidden(Creature pc) => Nwnx.Plugins.FeedbackPlugin.Hidden(_world, pc, Nwnx.Plugins.FeedbackPlugin.Journal, 0);

    /// <summary>Sends a player every quest in their journal (the client's journal window asks on open).</summary>
    public void SendAll(Creature pc)
    {
        _world.Output?.Notify("journal-reset", pc, new { }, pc);
        foreach (var state in pc.Journal.Values)
            if (Categories.TryGetValue(state.Tag, out var cat))
                _world.Output?.Notify("journal", pc, Describe(pc, cat, cat.Entries.GetValueOrDefault(state.State), state, update: false), pc);
        foreach (var custom in CustomEntries(pc).Values)
            _world.Output?.Notify("journal", pc, DescribeCustom(custom, update: false), pc);
        foreach (var dynamic in ListDynamic(pc))
            _world.Output?.Notify("journal", pc, DescribeDynamic(dynamic, update: false), pc);
    }

    string Name(Creature pc, JournalCategory cat) =>
        _world.System<Conversations.ConversationService>().Tokens(cat.Name.Resolve(_world.Resources.Talk), pc, pc, markup: false);

    /// <param name="update">A script or conversation changed it (the client prints the journal line and flashes the
    /// journal button), rather than a resend of the whole journal.</param>
    object Describe(Creature pc, JournalCategory cat, JournalEntry? entry, JournalState state, bool update)
    {
        var tlk = _world.Resources.Talk;
        // Journal text takes the same tokens as conversations (<FirstName>, <CUSTOM100>, ...).
        var conversations = _world.System<Conversations.ConversationService>();
        string T(LocString text) => conversations.Tokens(text.Resolve(tlk), pc, pc, markup: false);
        return new
        {
            tag = cat.Tag,
            state = state.State,
            name = T(cat.Name),
            text = entry != null ? T(entry.Text) : "",
            end = entry?.End == true,
            update,
            priority = cat.Priority,
            picture = cat.Picture,
            xp = cat.XP,
            day = state.Day,
            time = state.Time,
            // Earlier entries, newest first, for the journal's history.
            history = state.Earlier.AsEnumerable().Reverse()
                .Where(e => cat.Entries.ContainsKey(e.State))
                .Select(e => new { state = e.State, text = T(cat.Entries[e.State].Text), day = e.Day, time = e.Time })
                .ToArray(),
            removed = false,
        };
    }

    int DayStamp()
    {
        var k = _world.Clock;
        return (k.Year * 12 + (k.Month - 1)) * 28 + (k.Day - 1);
    }

    int TimeStamp()
    {
        var k = _world.Clock;
        return (int)k.TimeOfDayMs;
    }
}
