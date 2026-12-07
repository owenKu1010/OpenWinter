using System.Numerics;
using System.Text.Json;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 705 (tabletop rules): mounts and beasts a character buys. They take no companion, familiar, paladin mount or henchman
/// slot (associate type <see cref="Associate"/>). What the character owns is kept in its string local <see cref="Data"/>; the one
/// that follows is a creature in the world, the others wait in a stable (5 silver a day, paid when fetched) as their saved form.
/// Rows come from fork_mountshop.2da. One that dies is gone, its luggage left where it fell.
/// </summary>
public sealed partial class ForkOwnedMounts : IWorldSystem
{
    public const string Table = "fork_mountshop";
    /// <summary>Character string local: the owned mounts (JSON).</summary>
    public const string Data = "OW_MOUNTS";
    /// <summary>Mount creature local int (its id with its owner, from 1) and local object (the owner).</summary>
    public const string IdLocal = "OW_OWNED_MOUNT", OwnerLocal = "OW_MOUNT_OWNER";
    public const string EventName = "OW_ON_MOUNT_EVENT";
    /// <summary>Associate type of a bought mount (after the original's 1-5).</summary>
    public const int Associate = 6;
    public const int Done = 1, Classic = 0, NoSuchRow = -1, NotForSale = -2, NoMoney = -3, NoSuchMount = -4, NotNow = -5,
        TooManyYoung = -6, NoSkill = -7, TooManyTricks = -8, NotSuited = -9;
    const int SilverPerDay = 5;
    const int YoungOfAKind = 3;

    public sealed class Mount
    {
        public int Id { get; set; }
        public int Row { get; set; }
        public bool Stabled { get; set; }
        /// <summary>Clock milliseconds when it went into the stable.</summary>
        public long StabledMs { get; set; }
        public List<int> Tricks { get; set; } = new();
        public int Task { get; set; } = -1;
        /// <summary>Training under way: 0 a trick, 1 a task, 2 raising the young; -1 none.</summary>
        public int TrainKind { get; set; } = -1;
        public int TrainRow { get; set; } = -1;
        public long TrainStartMs { get; set; }
        public long TrainEndMs { get; set; }
        public bool Rolled { get; set; }
        public bool NoRaise { get; set; }
        /// <summary>A legacy item become a mount (request 718): not stabled, trained or outfitted.</summary>
        public bool Legacy { get; set; }
        public int Saddle { get; set; } = -1;
        public int Bags { get; set; } = -1;
        public int Bridle { get; set; } = -1;
        public int Barding { get; set; } = -1;
        /// <summary>What training asks of the creature: its Intelligence, whether it is an animal, whether it has scent.</summary>
        public int Int { get; set; } = 2;
        public bool Animal { get; set; } = true;
        public bool Scent { get; set; }
        /// <summary>The creature while it is in no area (stabled, or between modules), base64; empty while it follows.</summary>
        public string Body { get; set; } = "";
    }

    readonly World _world;
    float _wait;

    public ForkOwnedMounts(World world) { _world = world; }
    public int Order => 59;

    public static bool On(World w) => ForkClassRules.Pnp(w);

    // ------------------------------------------------------------------ the record

    public static List<Mount> Of(Creature c)
    {
        if (c.Locals.Strings.GetValueOrDefault(Data) is not { Length: > 0 } text) return new();
        try { return JsonSerializer.Deserialize<List<Mount>>(text) ?? new(); }
        catch (JsonException) { return new(); }
    }

    static void Save(World w, Creature c, List<Mount> mounts)
    {
        if (mounts.Count > 0) c.Locals.Strings[Data] = JsonSerializer.Serialize(mounts);
        else c.Locals.Strings.Remove(Data);
        c.Locals.Touch(Data);
        w.MarkChanged(c);
    }

    static TwoDA Shop(World w) => w.Resources.TwoDA(Table);

    static string Cell(TwoDA t, int row, string column)
    {
        if (row < 0 || row >= t.RowCount || t.ColumnIndex(column) < 0) return "";
        string v = t.Get(row, column).Trim();
        return v == "****" ? "" : v;
    }

    static int Number(TwoDA t, int row, string column, int fallback = 0) => int.TryParse(Cell(t, row, column), out int n) ? n : fallback;

    public static string RowName(World w, int row) => Cell(Shop(w), row, "Name") is { Length: > 0 } n ? n : Cell(Shop(w), row, "Label");

    public static bool IsYoung(World w, int row) => Number(Shop(w), row, "Young") == 1;

    /// <summary>The price of a row in gold pieces; null when the shop doesn't sell it.</summary>
    public static int? Price(World w, int row) => int.TryParse(Cell(Shop(w), row, "Price"), out int n) && n >= 0 ? n : null;

    /// <summary>The living creature of an owned mount, wherever it is.</summary>
    public static Creature? Live(World w, Creature owner, int id) =>
        w.AllObjects.OfType<Creature>().FirstOrDefault(c => !c.IsDestroyed && c.Locals.Ints.GetValueOrDefault(IdLocal) == id && c.Locals.Objects.GetValueOrDefault(OwnerLocal) == owner.Id);

    /// <summary>The owner and record behind a creature that is a bought mount.</summary>
    public static (Creature Owner, Mount Mount)? Behind(World w, Creature c)
    {
        int id = c.Locals.Ints.GetValueOrDefault(IdLocal);
        if (id <= 0 || w.Get<Creature>(c.Locals.Objects.GetValueOrDefault(OwnerLocal, GameObject.InvalidId)) is not { } owner) return null;
        return Of(owner).FirstOrDefault(m => m.Id == id) is { } record ? (owner, record) : null;
    }

    static void Tell(World w, Creature c, string text) { if (c.HasPlayer) w.Output?.SendMessage(c, text); }

    static void Raise(World w, Creature owner, string kind, int id, int row) =>
        Nwnx.NwnxEvent.Begin(w, EventName, owner)?.Add("KIND", kind).Add("ID", id).Add("ROW", row).After();

    // ------------------------------------------------------------------ one that is not bought (request 718: a legacy item become a mount)

    /// <summary>A mount of that shop row out of nothing, following at once beside any other; its id, or 0.</summary>
    public static int Conjure(World w, Creature owner, int row)
    {
        var shop = Shop(w);
        if (!On(w) || owner.Area == null || row < 0 || row >= shop.RowCount
            || w.Creatures.FromBlueprint(Cell(shop, row, "Resref").ToLowerInvariant()) is not { } body) return 0;
        var mounts = Of(owner);
        var record = new Mount { Id = mounts.Count == 0 ? 1 : mounts.Max(m => m.Id) + 1, Row = row, Task = Number(shop, row, "Task", -1), Legacy = true };
        record.Tricks.AddRange(TaskTricks(w, record.Task));
        mounts.Add(record);
        Prepare(w, owner, body, record);
        Place(w, owner, body, record);
        Healthy(w, body);
        Save(w, owner, mounts);
        return record.Id;
    }

    /// <summary>The conjured mount is gone again, its rider on foot.</summary>
    public static void Dismiss(World w, Creature owner, int id)
    {
        var mounts = Of(owner);
        if (!mounts.Any(m => m.Id == id && m.Legacy)) return;
        if (Live(w, owner, id) is { } body)
        {
            if (w.System<ForkMountSystem>().RiderOf(body) is { } rider) w.System<ForkMountSystem>().Dismount(rider);
            if (body.Area != null)
                foreach (var item in body.Inventory.ToList()) w.Inventory.Drop(item, new Location(body.Area.Id, body.Position, 0));
            AssociateService.Remove(w, owner, body);
            w.Destroy(body);
        }
        mounts.RemoveAll(m => m.Id == id);
        Save(w, owner, mounts);
    }

    // ------------------------------------------------------------------ buying, stabling, fetching

    /// <summary>Buys a row of the shop for <paramref name="price"/> gold (-1: the table's). The new mount's id, or why not (0 or less).</summary>
    public static int Buy(World w, Creature owner, int row, int price = -1)
    {
        if (!On(w)) return Classic;
        var shop = Shop(w);
        if (row < 0 || row >= shop.RowCount || Cell(shop, row, "Resref").Length == 0) return NoSuchRow;
        if (price < 0)
        {
            if (Price(w, row) is not { } listed) return NotForSale;
            price = listed;
        }
        var mounts = Of(owner);
        bool young = IsYoung(w, row);
        if (young && mounts.Count(m => m.Row == row) >= YoungOfAKind) return TooManyYoung;
        if (owner.Gold < price) return NoMoney;
        if (w.Creatures.FromBlueprint(Cell(shop, row, "Resref").ToLowerInvariant()) is not { } body) return NoSuchRow;
        var record = new Mount { Id = mounts.Count == 0 ? 1 : mounts.Max(m => m.Id) + 1, Row = row, Task = Number(shop, row, "Task", -1) };
        record.Tricks.AddRange(TaskTricks(w, record.Task));
        record.Tricks.AddRange(Bred(w, row).Tricks.Where(t => !record.Tricks.Contains(t)).ToList());   // request 719, 12
        if (price > 0) w.Inventory.AddGold(owner, -price);
        bool follows = !mounts.Any(m => !m.Stabled);
        mounts.Add(record);
        Prepare(w, owner, body, record);
        Healthy(w, body);
        if (follows && owner.Area != null) { Place(w, owner, body, record); Healthy(w, body); }
        else
        {
            record.Stabled = true; record.StabledMs = w.Clock.TotalMs;
            record.Body = Pack(w, body);
            w.Destroy(body);
        }
        if (young) StartRaising(w, owner, record);
        Save(w, owner, mounts);
        Raise(w, owner, "bought", record.Id, row);
        return record.Id;
    }

    /// <summary>Gold owed for the days it has stood in the stable (5 silver a day, rounded up to whole gold).</summary>
    public static int StableFee(World w, Mount m)
    {
        if (!m.Stabled) return 0;
        long days = Math.Max(0, w.Clock.TotalMs - m.StabledMs) / (24L * w.Clock.HourMs);
        return (int)((days * SilverPerDay + 9) / 10);
    }

    public static int Stable(World w, Creature owner, int id)
    {
        if (!On(w)) return Classic;
        var mounts = Of(owner);
        if (mounts.FirstOrDefault(m => m.Id == id) is not { } record) return NoSuchMount;
        if (record.Stabled) return NotNow;
        if (record.Legacy) return NotSuited;
        if (Live(w, owner, id) is { } body)
        {
            if (w.System<ForkMountSystem>().RiderOf(body) is { } rider) w.System<ForkMountSystem>().Dismount(rider);
            record.Body = Pack(w, body);
            AssociateService.Remove(w, owner, body);
            w.Destroy(body);
        }
        record.Stabled = true; record.StabledMs = w.Clock.TotalMs;
        Save(w, owner, mounts);
        return Done;
    }

    /// <summary>Fetches a stabled mount to follow (the one following now goes to the stable), paying what is owed.</summary>
    public static int Retrieve(World w, Creature owner, int id)
    {
        if (!On(w)) return Classic;
        var mounts = Of(owner);
        if (mounts.FirstOrDefault(m => m.Id == id) is not { } record) return NoSuchMount;
        if (!record.Stabled || owner.Area == null) return NotNow;
        int fee = StableFee(w, record);
        if (owner.Gold < fee) return NoMoney;
        foreach (var other in mounts.Where(m => !m.Stabled).Select(m => m.Id).ToList()) Stable(w, owner, other);
        mounts = Of(owner);
        record = mounts.First(m => m.Id == id);
        if (Unpack(w, owner, record) is not { } body) return NoSuchRow;
        if (fee > 0) w.Inventory.AddGold(owner, -fee);
        record.Stabled = false; record.StabledMs = 0; record.Body = "";
        Place(w, owner, body, record);
        Save(w, owner, mounts);
        return Done;
    }

    static string Pack(World w, Creature body) => Nwnx.Plugins.ObjectPlugin.Bytes(w, body) is { } bytes ? Convert.ToBase64String(bytes) : "";

    static Creature? Unpack(World w, Creature owner, Mount record)
    {
        Creature? body = null;
        if (record.Body.Length > 0 && owner.Area != null)
        {
            try
            {
                var gff = Gff.Read(Convert.FromBase64String(record.Body), out string type);
                body = ObjectSerializer.Deserialize(w, gff, type, new Location(owner.Area.Id, owner.Position, 0), owner: null, loadObjectState: true) as Creature;
            }
            catch (Exception e) when (e is FormatException or ArgumentException or IndexOutOfRangeException or InvalidDataException or EndOfStreamException) { }
        }
        body ??= w.Creatures.FromBlueprint(Cell(Shop(w), record.Row, "Resref").ToLowerInvariant());
        if (body != null) Prepare(w, owner, body, record);
        return body;
    }

    internal static readonly (string Event, string Script)[] AssociateScripts =
    [
        ("ScriptHeartbeat", "nw_ch_ac1"), ("ScriptOnNotice", "nw_ch_ac2"), ("ScriptEndRound", "nw_ch_ac3"), ("ScriptDialogue", "nw_ch_ac4"),
        ("ScriptAttacked", "nw_ch_ac5"), ("ScriptDamaged", "nw_ch_ac6"), ("ScriptDisturbed", "nw_ch_ac8"), ("ScriptSpawn", "nw_ch_ac9"),
        ("ScriptRested", "nw_ch_aca"), ("ScriptSpellAt", "nw_ch_acb"), ("ScriptUserDefine", "nw_ch_acd"), ("ScriptOnBlocked", "nw_ch_ace"),
    ];

    /// <summary>A mount just got is unhurt: a blueprint's stored hit points can be other than what the rules give it.</summary>
    static void Healthy(World w, Creature body)
    {
        CreatureRules.SyncHitPoints(w, body);
        body.CurrentHitPoints = body.MaxHitPoints;
        w.MarkChanged(body);
    }

    static void Prepare(World w, Creature owner, Creature body, Mount record)
    {
        body.Locals.Ints[IdLocal] = record.Id;
        body.Locals.Objects[OwnerLocal] = owner.Id;
        body.Locals.Touch(IdLocal); body.Locals.Touch(OwnerLocal);
        foreach (var (name, script) in AssociateScripts) body.Scripts[name] = script;
        CreatureRules.EnsureInit(w, body);
        foreach (var label in Cell(Shop(w), record.Row, "Template").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            ForkTemplates.ApplyStage(w, body, label);   // request 719, 12; one it has already stays
        record.Int = CreatureRules.AbilityScore(w, body, NwRules.AbilityInt, baseOnly: true);
        record.Animal = body.Race == Skills.SkillIds.RaceAnimal;
        record.Scent = ForkClassRules.HasScent(w, body);
    }

    static void Place(World w, Creature owner, Creature body, Mount record)
    {
        var area = owner.Area!;
        var pos = owner.Position + new Vector3(MathF.Cos(owner.Facing + MathF.PI * 0.75f), MathF.Sin(owner.Facing + MathF.PI * 0.75f), 0) * 1.5f;
        if (area.Walkmesh.GroundHeight(pos.X, pos.Y, pos.Z, 2f) is { } z) pos.Z = z; else pos = owner.Position;
        if (body.Area == null) w.AddToArea(body, area, pos, owner.Facing);
        AssociateService.Add(w, owner, body, Associate);
        w.RunEvent(body, "ScriptSpawn", new Scripting.EventContext());
        Fit(w, body, record);
    }

    // ------------------------------------------------------------------ death, another module, upkeep

    /// <summary>A creature has died: when it is a bought mount, it is gone and its luggage lies where it fell.</summary>
    public static void Died(World w, Creature c)
    {
        if (Behind(w, c) is not var (owner, record)) return;
        c.Locals.Ints.Remove(IdLocal); c.Locals.Touch(IdLocal);
        if (c.Area != null)
            foreach (var item in c.Inventory.ToList()) w.Inventory.Drop(item, new Location(c.Area.Id, c.Position, 0));
        var mounts = Of(owner);
        mounts.RemoveAll(m => m.Id == record.Id);
        Save(w, owner, mounts);
        if (record.Legacy) LegacyAbilities.MountGone(w, owner, record.Id);   // request 718
        Tell(w, owner, $"你的{RowName(w, record.Row)}死了。");
        Raise(w, owner, "died", record.Id, record.Row);
    }

    /// <summary>The VarTable entry that takes the owned mounts with a character to another module, or none.</summary>
    public static List<GffStruct> Carried(World w, Creature owner)
    {
        var mounts = Of(owner);
        foreach (var m in mounts.Where(m => !m.Stabled))
            if (Live(w, owner, m.Id) is { } body) m.Body = Pack(w, body);
        var list = new List<GffStruct>();
        if (mounts.Count > 0) list.Add(new GffStruct(0).SetString("Name", Data).SetDWord("Type", 3).SetString("Value", JsonSerializer.Serialize(mounts)));
        return list;
    }

    /// <summary>In the new module: the one that was following is made again beside its owner; the clocks start from this module's.</summary>
    public static void Arrived(World w, Creature owner)
    {
        var mounts = Of(owner);
        if (mounts.Count == 0 || owner.Area == null) return;
        foreach (var m in mounts)
        {
            if (m.Stabled) m.StabledMs = w.Clock.TotalMs;
            if (m.TrainKind >= 0) { long length = m.TrainEndMs - m.TrainStartMs; m.TrainStartMs = w.Clock.TotalMs; m.TrainEndMs = w.Clock.TotalMs + length; }
            if (!m.Stabled && Live(w, owner, m.Id) == null && Unpack(w, owner, m) is { } body) { m.Body = ""; Place(w, owner, body, m); }
        }
        Save(w, owner, mounts);
    }

    public void Step(float dt)
    {
        RideStep(dt);
        if ((_wait += dt) < 3f) return;
        _wait = 0;
        if (!On(_world)) return;
        foreach (var owner in _world.AllObjects.OfType<Creature>().Where(c => !c.IsDestroyed && c.Locals.Strings.ContainsKey(Data)).ToList())
        {
            TrainStep(_world, owner);
            foreach (var m in Of(owner).Where(m => !m.Stabled))
                if (Live(_world, owner, m.Id) is { IsDead: false } body) Fit(_world, body, m);
        }
    }
}
