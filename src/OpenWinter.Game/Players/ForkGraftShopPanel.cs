using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Players;

/// <summary>
/// The graft panel in its commission mode (request 465; the rules are <see cref="ForkGraftShop"/>). A script opens it with "graft-shop-panel"
/// {grafter, bearer} (<see cref="Open"/>); the client asks "graft-shop-offers" {grafter, bearer} and is answered with a "graft-shop-offers" notify
/// {grafter, name, bearer, gold, job, hoursLeft, hoursAll, mine, offers:[{graft, label, name, kind, slot, hp, price, hours, code, suits}], worn:[{graft,
/// label, name, slot, hp, removePrice}]}. "graft-commission" {grafter, bearer, graft} pays and starts the work, "graft-shop-remove" {grafter, bearer,
/// graft} has a graft taken out, "graft-shop-cancel" {grafter} gives the work up (the unworked part of the price comes back), "graft-shop-resume"
/// {grafter} sits the grafter down again (the body at hand), "graft-shop-wait" {grafter} lets the time pass (alone, out of a fight). Each is answered
/// with "graft-result" {op, graft, code, ...} (the codes of <see cref="ForkGraft"/>; op "commission", "remove", "cancel" with the gold back, "resume",
/// "wait"); a refund that comes by itself (the work left too long) is "graft-result" op "refund" {gold, grafter}. The body being worked on shows a
/// status row "graft/commission" ({0} is working on your graft: {1} of {2} hours).
/// </summary>
public sealed class ForkGraftShopPanel : IWorldSystem
{
    readonly World _world;
    bool _added;

    public ForkGraftShopPanel(World world) { _world = world; }

    public int Order => 102;

    public void Step(float dt)
    {
        if (_added) return;
        _added = true;
        _world.System<ForkStatus>().Add(Rows);
    }

    /// <summary>The body with a graft being made for it by a grafter: how far on (a status row).</summary>
    public static IEnumerable<StatusRow> Rows(World w, Creature pc)
    {
        ForkGraftWorkshop.Restore(w, pc);
        ForkGraftWorkshop.SaveAll(w, pc);
        if (!pc.Locals.Objects.TryGetValue(ForkGraftShop.CommissionLocal, out uint id)) yield break;
        if (w.Get<Creature>(id) is not { } grafter || ForkGraft.Job(w, grafter) is not { Removal: false } job || job.Bearer != pc || ForkGraftShop.Payer(grafter) == 0)
        {
            pc.Locals.Objects.Remove(ForkGraftShop.CommissionLocal);
            yield break;
        }
        int left = ForkGraft.Work(w, grafter), all = Math.Max(left, grafter.Locals.Ints.GetValueOrDefault(ForkGraftShop.TotalLocal));
        string name = grafter.DisplayName(w.Resources.Talk);
        yield return new StatusRow
        {
            Id = "graft/commission", Group = ForkGraftPanel.Group, GroupName = ForkGraftPanel.GroupName, Kind = StatusKind.Bar, Icon = "graft",
            Title = ForkGraftPanel.Name(w, job.Graft), Value = "{0} is working on your graft: {1} of {2} hours.",
            ValueArgs = [name, Math.Max(0, all - left).ToString(), all.ToString()], Current = Math.Max(0, all - left), Max = all,
            On = ForkGraft.Working(grafter), Arg = job.Graft, Objects = [grafter.Id],
        };
    }

    static string Cell(World w, string table, int row, string column) =>
        w.Resources.TwoDA(table).Get(row, column).Trim() is { Length: > 0 } s and not "****" ? s : "";

    /// <summary>Has the player's client open the commission panel for that grafter on that body (a grafter's conversation).</summary>
    public static void Open(World w, Creature pc, Creature grafter, Creature body) =>
        w.Output?.Notify("graft-shop-panel", pc, new { grafter = grafter.Id, bearer = body.Id }, pc);

    /// <summary>What the "graft-shop-offers" notify carries.</summary>
    public static object Offers(World w, Creature pc, Creature grafter, Creature body)
    {
        var table = w.Resources.TwoDA(ForkGraft.Table);
        var offers = new List<object>();
        for (int graft = 0; graft < table.RowCount; graft++)
        {
            var entry = ForkGraftShop.Entry(w, grafter, graft);
            if (!entry.Offered) continue;
            int kind = ForkGraft.Kind(w, graft);
            offers.Add(new
            {
                graft, label = Cell(w, ForkGraft.Table, graft, "Label"), name = ForkGraftPanel.Name(w, graft),
                kind = Cell(w, ForkGraft.TypeTable, kind, "Label"), slot = Cell(w, ForkGraft.Table, graft, "Slot"),
                hp = Math.Max(0, table.GetInt(graft, "HP", 0)), price = ForkGraftShop.Price(w, grafter, graft),
                hours = ForkGraftShop.Hours(w, grafter, body, graft), code = ForkGraftShop.Refusal(w, pc, grafter, body, graft), suits = ForkGraft.Suits(w, body, graft),
            });
        }
        var worn = ForkGraft.List(body).Select(graft => new
        {
            graft, label = Cell(w, ForkGraft.Table, graft, "Label"), name = ForkGraftPanel.Name(w, graft), slot = Cell(w, ForkGraft.Table, graft, "Slot"),
            hp = Math.Max(0, table.GetInt(graft, "HP", 0)), removePrice = ForkGraftShop.Entry(w, grafter, graft) is { Offered: true } e ? e.RemovePrice : 0,
        }).ToList();
        var job = ForkGraft.Job(w, grafter);
        int left = job == null ? 0 : ForkGraft.Work(w, grafter);
        return new
        {
            grafter = grafter.Id, name = grafter.DisplayName(w.Resources.Talk), bearer = body.Id, gold = pc.Gold,
            job = job?.Graft ?? -1, removal = job?.Removal ?? false, hoursLeft = left, hoursAll = Math.Max(left, grafter.Locals.Ints.GetValueOrDefault(ForkGraftShop.TotalLocal)),
            mine = ForkGraftShop.Payer(grafter) == pc.Id, working = job != null && ForkGraft.Working(grafter), offers, worn,
        };
    }

    static void Result(World w, Creature pc, string op, int graft, int code, int gold = 0)
    {
        ForkGraftWorkshop.SaveAll(w, pc);
        w.Output?.Notify("graft-result", pc, new { op, graft, code, gold }, pc);
        w.System<ForkStatus>().Soon(pc);
    }

    static Creature? Grafter(Request r) =>
        r.Obj<Creature>("grafter") is { IsDestroyed: false, IsDead: false } g && g != r.Player
            && (ForkGraftWorkshop.IsVirtual(g) ? ForkGraftWorkshop.IsMine(g, r.Player) : Near(r, g)) ? g : null;

    static bool Near(Request r, Creature other) =>
        r.World.Whereabouts(r.Player).Area is { } here && here == r.World.Whereabouts(other).Area
        && System.Numerics.Vector3.Distance(other.Position, r.Player.Position) <= ForkGraftPanel.LookMetres;

    /// <summary>The body: the player, or one of the player's own near them (as <see cref="ForkGraftPanel"/> does).</summary>
    static Creature Body(Request r) =>
        r.Obj<Creature>("bearer") is { IsDestroyed: false } body && body != r.Player && Near(r, body) ? body : r.Player;

    [ClientRequest("graft-shop-offers")]
    static void Ask(Request r)
    {
        if (Grafter(r) is { } g) r.World.Output?.Notify("graft-shop-offers", r.Player, Offers(r.World, r.Player, g, Body(r)), r.Player);
        else Result(r.World, r.Player, "offers", -1, ForkGraft.TooFar);
    }

    [ClientRequest("graft-commission")]
    static void Commission(Request r)
    {
        int graft = r.Int("graft", -1);
        Result(r.World, r.Player, "commission", graft, Grafter(r) is { } g ? ForkGraftShop.Commission(r.World, r.Player, g, Body(r), graft) : ForkGraft.TooFar);
    }

    [ClientRequest("graft-shop-remove")]
    static void Remove(Request r)
    {
        int graft = r.Int("graft", -1);
        Result(r.World, r.Player, "remove", graft, Grafter(r) is { } g ? ForkGraftShop.CommissionRemoval(r.World, r.Player, g, Body(r), graft) : ForkGraft.TooFar);
    }

    [ClientRequest("graft-shop-cancel")]
    static void Cancel(Request r)
    {
        int back = Grafter(r) is { } g ? ForkGraftShop.Cancel(r.World, r.Player, g) : -1;
        Result(r.World, r.Player, "cancel", -1, back >= 0 ? ForkGraft.Ok : ForkGraft.NoSuch, Math.Max(0, back));
    }

    [ClientRequest("graft-shop-resume")]
    static void Resume(Request r)
    {
        var g = Grafter(r);
        bool mine = g != null && ForkGraftShop.Payer(g) == r.Player.Id;
        Result(r.World, r.Player, "resume", g != null ? ForkGraft.Job(r.World, g)?.Graft ?? -1 : -1, mine ? ForkGraft.Resume(r.World, g!) : ForkGraft.NoSuch);
    }

    [ClientRequest("graft-shop-wait")]
    static void Wait(Request r)
    {
        var g = Grafter(r);
        bool mine = g != null && ForkGraftShop.Payer(g) == r.Player.Id;
        Result(r.World, r.Player, "wait", g != null ? ForkGraft.Job(r.World, g)?.Graft ?? -1 : -1, mine && ForkGraft.Skip(r.World, g!) ? ForkGraft.Ok : ForkGraft.NoSuch);
    }
}
