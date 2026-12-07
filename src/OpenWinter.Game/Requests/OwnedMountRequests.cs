using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;
using Mounts = OpenWinter.Game.Rules.ForkOwnedMounts;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Request 705, the mounts window: mount-shop, mount-buy {row}, mount-owned, mount-stable {id}, mount-retrieve {id} (mount-follow
/// {id} is the same), mount-train {id[, kind "trick"|"task"|"raise", row]}, mount-train-cancel {id}, mount-command {id, cmd},
/// mount-gear {id}, mount-gear-buy {id, kind, row}, mount-bag {id}. Notifications: mount-shop {rows}, mount-owned {mounts},
/// mount-training {id, options}, mount-gear {…}, mount-state {action, id, result, gold, mounts} after anything that changes.
/// result is a <see cref="ForkOwnedMounts"/> code (1 done).
/// </summary>
static class OwnedMountRequests
{
    static void Send(Request r, string kind, object data) => r.World.Output?.Notify(kind, r.Player, data, r.Player);

    static object[] Owned(World w, Creature pc) => Mounts.Of(pc).Select(m =>
    {
        var body = m.Stabled ? null : Mounts.Live(w, pc, m.Id);
        return (object)new
        {
            id = m.Id, row = m.Row, name = Mounts.RowName(w, m.Row), hp = body?.CurrentHitPoints ?? -1, max = body?.MaxHitPoints ?? -1,
            creature = body?.Id ?? GameObject.InvalidId, tricks = m.Tricks.ToArray(), task = m.Task,
            trickNames = m.Tricks.Select(t => NameIn(w, Mounts.TrickTable, t)).ToArray(), taskName = NameIn(w, Mounts.TaskTable, m.Task), stabled = m.Stabled,
            following = !m.Stabled, fee = Mounts.StableFee(w, m), young = Mounts.IsYoung(w, m.Row), bags = Mounts.CarriesLuggage(w, m),
            training = m.TrainKind < 0 ? null : (object)new
            {
                kind = Kinds[m.TrainKind], row = m.TrainRow,
                name = m.TrainKind == Mounts.Raising ? "饲养长成" : NameIn(w, m.TrainKind == Mounts.Trick ? Mounts.TrickTable : Mounts.TaskTable, m.TrainRow),
                daysLeft = (int)Math.Max(0, Math.Ceiling((m.TrainEndMs - w.Clock.TotalMs) / (24.0 * w.Clock.HourMs))),
            },
        };
    }).ToArray();

    static string NameIn(World w, string table, int row) =>
        w.Resources.TwoDA(table) is var t && row >= 0 && row < t.RowCount ? t.Get(row, "Name") : "";

    static readonly string[] Kinds = ["trick", "task", "raise"];

    static void State(Request r, string action, int id, int result) =>
        Send(r, "mount-state", new { action, id, result, gold = r.Player.Gold, mounts = Owned(r.World, r.Player) });

    [ClientRequest("mount-shop")]
    static void Shop(Request r)
    {
        var t = r.World.Resources.TwoDA(Mounts.Table);
        var rows = new List<object>();
        if (Mounts.On(r.World))
            for (int i = 0; i < t.RowCount; i++)
            {
                if (Mounts.Price(r.World, i) is not { } price) continue;
                string Cell(string column) => t.ColumnIndex(column) < 0 || t.Get(i, column) == "****" ? "" : t.Get(i, column);
                rows.Add(new
                {
                    row = i, name = Mounts.RowName(r.World, i), price, size = Cell("Size"), trained = Cell("Trained"), resref = Cell("Resref"),
                    young = Mounts.IsYoung(r.World, i), weeks = t.GetInt(i, "RaiseWeeks", 0),
                });
            }
        Send(r, "mount-shop", new { rows, gold = r.Player.Gold });
    }

    [ClientRequest("mount-owned")]
    static void OwnedList(Request r) => Send(r, "mount-owned", new { mounts = Owned(r.World, r.Player), stableFee = "5 银币/天" });

    [ClientRequest("mount-buy")]
    static void Buy(Request r)
    {
        int id = Mounts.Buy(r.World, r.Player, r.Int("row", -1));
        State(r, "buy", Math.Max(0, id), id > 0 ? Mounts.Done : id);
    }

    [ClientRequest("mount-stable")]
    static void Stable(Request r) => State(r, "stable", r.Int("id"), Mounts.Stable(r.World, r.Player, r.Int("id")));

    [ClientRequest("mount-retrieve")]
    static void Retrieve(Request r) => State(r, "retrieve", r.Int("id"), Mounts.Retrieve(r.World, r.Player, r.Int("id")));

    [ClientRequest("mount-follow")]
    static void Follow(Request r) => State(r, "follow", r.Int("id"), Mounts.Retrieve(r.World, r.Player, r.Int("id")));

    [ClientRequest("mount-train")]
    static void Train(Request r)
    {
        int id = r.Int("id"), kind = Array.IndexOf(Kinds, r.Str("kind"));
        if (kind >= 0) { State(r, "train", id, Mounts.Train(r.World, r.Player, id, kind, r.Int("row", -1))); return; }
        var options = new List<object>();
        if (Mounts.Of(r.Player).FirstOrDefault(m => m.Id == id) is { } record)
            for (int k = 0; k < Kinds.Length; k++)
            {
                var table = k == Mounts.Raising ? null : r.World.Resources.TwoDA(k == Mounts.Trick ? Mounts.TrickTable : Mounts.TaskTable);
                for (int row = 0; row < (table?.RowCount ?? 1); row++)
                {
                    var (result, dc, weeks) = Mounts.CanTrain(r.World, r.Player, record, k, table == null ? -1 : row);
                    if (table == null && result == Mounts.NotSuited) continue;
                    options.Add(new { kind = Kinds[k], row = table == null ? -1 : row, name = table?.Get(row, "Name") ?? "饲养长成", dc, weeks, result });
                }
            }
        Send(r, "mount-training", new { id, options });
    }

    [ClientRequest("mount-train-cancel")]
    static void Cancel(Request r) => State(r, "train-cancel", r.Int("id"), Mounts.CancelTraining(r.World, r.Player, r.Int("id")));

    [ClientRequest("mount-command")]
    static void Command(Request r)
    {
        int id = r.Int("id");
        string cmd = r.Str("cmd").ToUpperInvariant();
        int command = cmd switch
        {
            "ATTACK" => AssociateService.CommandAttackNearest, "FOLLOW" => AssociateService.CommandFollowMaster,
            "GUARD" => AssociateService.CommandGuardMaster, "STAY" or "STOP" => AssociateService.CommandStandGround, _ => 0,
        };
        int result = Mounts.NotNow;
        if (command != 0 && Mounts.Live(r.World, r.Player, id) is { IsDead: false } body && body.Area == r.Player.Area)
        {
            // "stop" is its own trick (down); the order the creature gets is the same as "stay"
            if (cmd == "STOP") { if (Mounts.Obeys(r.World, r.Player, body, "STOP")) { AssociateService.IssueCommand(r.World, r.Player, body, command); result = Mounts.Done; } }
            else if (AssociateService.Command(r.World, r.Player, body, command)) result = Mounts.Done;
        }
        State(r, "command", id, result);
    }

    [ClientRequest("mount-gear")]
    static void Gear(Request r) => SendGear(r, r.Int("id"));

    static void SendGear(Request r, int id)
    {
        var w = r.World;
        if (Mounts.Of(r.Player).FirstOrDefault(m => m.Id == id) is not { } m) { State(r, "gear", id, Mounts.NoSuchMount); return; }
        var options = new List<object>();
        void Offer(string kind, int rows)
        {
            for (int row = 0; row < rows; row++)
            {
                if (Mounts.GearPrice(w, m.Row, kind, row) is not { } price) continue;
                string reason = Mounts.IsYoung(w, m.Row) ? "young" : r.Player.Gold < price ? "money" : "";
                options.Add(new { kind, row, name = Mounts.GearName(w, kind, row), price, canBuy = reason.Length == 0, reason });
            }
        }
        int saddles = w.Resources.TwoDA(Mounts.SaddleTable).RowCount;
        Offer("saddle", saddles); Offer("bags", saddles); Offer("bridle", saddles); Offer("barding", w.Resources.TwoDA("armor").RowCount);
        Send(r, "mount-gear", new { id, saddle = m.Saddle, bags = m.Bags, bridle = m.Bridle, barding = m.Barding, options, gold = r.Player.Gold });
    }

    [ClientRequest("mount-gear-buy")]
    static void BuyGear(Request r)
    {
        int id = r.Int("id");
        State(r, "gear-buy", id, Mounts.BuyGear(r.World, r.Player, id, r.Str("kind"), r.Int("row", -1)));
        SendGear(r, id);
    }

    [ClientRequest("mount-bag")]
    static void Bag(Request r) => State(r, "bag", r.Int("id"), Mounts.OpenLuggage(r.World, r.Player, r.Int("id")));

    // ------------------------------------------------------------------ script functions

    [Nwnx.NwnxFunc("OpenWinter", "MountBuy")]
    static void BuyCall(Nwnx.NwnxCall n)
    {
        int price = n.PopInt(), row = n.PopInt();
        var pc = n.PopObject<Creature>();
        n.Push(pc == null ? Mounts.NoSuchMount : Mounts.Buy(n.World, pc, row, price));
    }

    [Nwnx.NwnxFunc("OpenWinter", "MountStable")]
    static void StableCall(Nwnx.NwnxCall n)
    {
        int id = n.PopInt();
        var pc = n.PopObject<Creature>();
        n.Push(pc == null ? Mounts.NoSuchMount : Mounts.Stable(n.World, pc, id));
    }

    [Nwnx.NwnxFunc("OpenWinter", "MountRetrieve")]
    static void RetrieveCall(Nwnx.NwnxCall n)
    {
        int id = n.PopInt();
        var pc = n.PopObject<Creature>();
        n.Push(pc == null ? Mounts.NoSuchMount : Mounts.Retrieve(n.World, pc, id));
    }

    [Nwnx.NwnxFunc("OpenWinter", "MountTrain")]
    static void TrainCall(Nwnx.NwnxCall n)
    {
        int row = n.PopInt(), kind = n.PopInt(), id = n.PopInt();
        var pc = n.PopObject<Creature>();
        n.Push(pc == null ? Mounts.NoSuchMount : Mounts.Train(n.World, pc, id, kind, row));
    }

    [Nwnx.NwnxFunc("OpenWinter", "MountTrainCancel")]
    static void CancelCall(Nwnx.NwnxCall n)
    {
        int id = n.PopInt();
        var pc = n.PopObject<Creature>();
        n.Push(pc == null ? Mounts.NoSuchMount : Mounts.CancelTraining(n.World, pc, id));
    }

    [Nwnx.NwnxFunc("OpenWinter", "MountCount")]
    static void CountCall(Nwnx.NwnxCall n)
    {
        var pc = n.PopObject<Creature>();
        n.Push(pc == null ? 0 : Mounts.Of(pc).Count);
    }

    [Nwnx.NwnxFunc("OpenWinter", "MountIdAt")]
    static void IdCall(Nwnx.NwnxCall n)
    {
        int index = n.PopInt();
        var pc = n.PopObject<Creature>();
        var mounts = pc == null ? null : Mounts.Of(pc);
        n.Push(mounts != null && index >= 0 && index < mounts.Count ? mounts[index].Id : 0);
    }
}
