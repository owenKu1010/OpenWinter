using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The graft workshop of the adventurer's handbook (request 468): a grafter for each Shop of <c>fork_graftshop.2da</c> who stands nowhere (made on
/// first use, in no area, as the bazaar's store is), so that a player asks for a graft without going to look for a grafter on the map. The Name column
/// (optional, on any row of the shop) is the grafter's name. It makes the kinds the shop lists with TYPE: (no OW_GRAFT_KNOW needed) and is hired
/// as any grafter is (<see cref="ForkGraftShop"/>), but is a grafter <i>of each player</i>: one is made for each player and shop
/// (<see cref="Of"/>), so that no one holds up another's commission and each player has one at a time, and its work is written to the player
/// (<see cref="Save"/>, the string local OW_GRAFT_WS_&lt;SHOP&gt;) and made again from it (<see cref="Restore"/>), which is how it comes through a saved game.
/// Where the work needs the body at hand (<see cref="ForkGraft.Near"/>): it asks only that the body is in play, out of a fight and still in the area it was
/// in when the sitting began (the player has gone to the workshop for as long as that takes); a Lab kind needs no laboratory here.
/// "graft-shops" answers a "graft-shops" notify {shops:[{shop, name, kinds:[labels], count, job:{graft, hoursLeft, hoursAll, working}|null}]};
/// "graft-shop-open" {shop, bearer} opens the commission panel (notify "graft-shop-panel" {grafter, bearer, shop}); rules-info says graftShops when there is a table.
/// </summary>
public static class ForkGraftWorkshop
{
    public const string VirtualLocal = "OW_GRAFT_VIRTUAL", AreaLocal = "OW_GRAFT_VAREA", SaveLocal = "OW_GRAFT_WS_", Prefix = "ow_grafter_";

    static readonly ConditionalWeakTable<Creature, Dictionary<string, Creature>> Made = new();

    /// <summary>Whether the grafter is the player's own workshop one.</summary>
    public static bool IsMine(Creature grafter, Creature pc) => IsVirtual(grafter) && grafter.Tag.EndsWith("_" + pc.Id, StringComparison.Ordinal);

    /// <summary>Writes the work of all the player's workshop grafters to the player.</summary>
    public static void SaveAll(World w, Creature pc)
    {
        if (Made.TryGetValue(pc, out var mine)) foreach (var g in mine.Values.Where(g => !g.IsDestroyed)) Save(w, g, pc);
    }

    public static bool IsVirtual(Creature c) => c.Locals.Ints.GetValueOrDefault(VirtualLocal) != 0;

    /// <summary>Whether the table has any shop: the handbook shows its card.</summary>
    public static bool Available(World w) => Shops(w).Count > 0;

    /// <summary>The shops of fork_graftshop in the order of the table: (Shop, Name, the kind labels it lists).</summary>
    public static List<(string Shop, string Name, List<string> Kinds)> Shops(World w)
    {
        var t = w.Resources.TwoDA(ForkGraftShop.Table);
        var list = new List<(string, string, List<string>)>();
        for (int r = 0; r < t.RowCount; r++)
        {
            string shop = t.Get(r, "Shop").Trim();
            if (shop.Length == 0) continue;
            int at = list.FindIndex(x => x.Item1.Equals(shop, StringComparison.OrdinalIgnoreCase));
            if (at < 0) { list.Add((shop, shop, new())); at = list.Count - 1; }
            if (t.Get(r, "Name").Trim() is { Length: > 0 } name) list[at] = (list[at].Item1, name, list[at].Item3);
            string g = t.Get(r, "Graft").Trim();
            if (g.StartsWith("TYPE:", StringComparison.OrdinalIgnoreCase) && !list[at].Item3.Contains(g[5..].Trim())) list[at].Item3.Add(g[5..].Trim());
        }
        return list;
    }

    /// <summary>The player's grafter of the shop, made on first use (and again if it was destroyed); null when there is no such shop.</summary>
    public static Creature? Of(World w, Creature pc, string shop)
    {
        var info = Shops(w).FirstOrDefault(s => s.Shop.Equals(shop, StringComparison.OrdinalIgnoreCase));
        if (info.Shop == null) return null;
        var mine = Made.GetOrCreateValue(pc);
        if (mine.TryGetValue(info.Shop, out var have) && !have.IsDestroyed) return have;
        var g = w.Creatures.FromTemplate(new GffStruct());
        g.Tag = Prefix + info.Shop.ToLowerInvariant() + "_" + pc.Id;
        g.Name = new LocString(info.Name);
        g.MaxHitPoints = g.CurrentHitPoints = 10;
        g.Locals.Ints[VirtualLocal] = 1;
        g.Locals.Strings[ForkGraftShop.ShopLocal] = info.Shop;
        w.Register(g);
        mine[info.Shop] = g;
        Restore(w, pc, g, info.Shop);
        return g;
    }

    static readonly string[] IntKeys = [ForkGraft.JobLocal, ForkGraft.JobLeftLocal, ForkGraft.JobXpLocal, ForkGraft.JobSpareLocal, ForkGraftShop.FreeLocal, ForkGraftShop.PaidLocal, ForkGraftShop.TotalLocal];
    static readonly string[] StampKeys = [ForkGraft.JobNextLocal, ForkGraft.JobIdleLocal];

    /// <summary>Writes the grafter's work to the player (nothing left when it has none).</summary>
    public static void Save(World w, Creature grafter, Creature pc)
    {
        string shop = grafter.Locals.Strings.GetValueOrDefault(ForkGraftShop.ShopLocal) ?? "";
        if (shop.Length == 0) return;
        if (grafter.Locals.Ints.GetValueOrDefault(ForkGraft.JobLocal) == 0) { pc.Locals.Strings.Remove(SaveLocal + shop); return; }
        var parts = IntKeys.Where(k => grafter.Locals.Ints.ContainsKey(k)).Select(k => $"{k}={grafter.Locals.Ints[k]}").ToList();
        parts.AddRange(StampKeys.Where(k => grafter.Locals.Strings.ContainsKey(k)).Select(k => $"{k}={grafter.Locals.Strings[k]}"));
        if (grafter.Locals.Objects.TryGetValue(ForkGraft.JobOnLocal, out uint on) && on != pc.Id) parts.Add($"on={on}");
        parts.Add($"area={grafter.Locals.Ints.GetValueOrDefault(AreaLocal)}");
        pc.Locals.Strings[SaveLocal + shop] = string.Join(";", parts);
    }

    /// <summary>Puts the work the player's record holds back on a new grafter.</summary>
    static void Restore(World w, Creature pc, Creature grafter, string shop)
    {
        if (pc.Locals.Strings.GetValueOrDefault(SaveLocal + shop) is not { Length: > 0 } text) return;
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            string key = part[..eq], value = part[(eq + 1)..];
            if (IntKeys.Contains(key) && int.TryParse(value, out int n)) grafter.Locals.Ints[key] = n;
            else if (StampKeys.Contains(key)) grafter.Locals.Strings[key] = value;
            else if (key == "on" && uint.TryParse(value, out uint on)) grafter.Locals.Objects[ForkGraft.JobOnLocal] = on;
            else if (key == "area" && int.TryParse(value, out int area)) grafter.Locals.Ints[AreaLocal] = area;
        }
        grafter.Locals.Objects[ForkGraftShop.PayerLocal] = pc.Id;
        if (!grafter.Locals.Objects.ContainsKey(ForkGraft.JobOnLocal)) grafter.Locals.Objects[ForkGraft.JobOnLocal] = pc.Id;
        pc.Locals.Objects[ForkGraftShop.CommissionLocal] = grafter.Id;
    }

    /// <summary>Brings back the grafters the player has work with (after a load), so that their work goes on and shows.</summary>
    public static void Restore(World w, Creature pc)
    {
        foreach (var key in pc.Locals.Strings.Keys.Where(k => k.StartsWith(SaveLocal, StringComparison.Ordinal)).ToList()) Of(w, pc, key[SaveLocal.Length..]);
    }

    /// <summary>The body is where the workshop's work needs it: in play, out of a fight, and in the area the sitting began in (0: any).</summary>
    public static bool Present(World w, Creature grafter, Creature bearer)
    {
        if (bearer.IsDead || bearer.IsDestroyed || bearer.InCombat || w.Whereabouts(bearer).Area is not { } area) return false;
        int at = grafter.Locals.Ints.GetValueOrDefault(AreaLocal);
        return at == 0 || at == (int)area.Id;
    }

    /// <summary>A sitting starts: the area the body is in now is the one it has to stay in.</summary>
    public static void Begin(World w, Creature grafter)
    {
        if (ForkGraft.Job(w, grafter)?.Bearer is { } body && w.Whereabouts(body).Area is { } area) grafter.Locals.Ints[AreaLocal] = (int)area.Id;
    }

    // ---- requests ------------------------------------------------------------------------

    /// <summary>What the "graft-shops" notify carries: each shop, its name, the kinds it makes and the player's commission with it.</summary>
    public static object ListFor(World w, Creature pc) => new
    {
        shops = Shops(w).Select(s =>
        {
            var g = Of(w, pc, s.Shop);
            var job = g == null ? null : ForkGraft.Job(w, g);
            int left = job == null ? 0 : ForkGraft.Work(w, g!);
            if (g != null) Save(w, g, pc);
            int count = 0;
            var t = w.Resources.TwoDA(ForkGraft.Table);
            for (int graft = 0; g != null && graft < t.RowCount; graft++) if (ForkGraftShop.Entry(w, g, graft).Offered) count++;
            return new
            {
                shop = s.Shop, name = s.Name, kinds = s.Kinds, count,
                job = job == null || g == null || ForkGraft.Job(w, g) is not { } now ? null : (object)new
                {
                    graft = now.Graft, label = w.Resources.TwoDA(ForkGraft.Table).Get(now.Graft, "Label"), name = Players.ForkGraftPanel.Name(w, now.Graft), removal = now.Removal, hoursLeft = left,
                    hoursAll = Math.Max(left, g.Locals.Ints.GetValueOrDefault(ForkGraftShop.TotalLocal)), working = ForkGraft.Working(g),
                },
            };
        }).ToList(),
    };

    [ClientRequest("graft-shops")]
    static void List(Request r) => r.World.Output?.Notify("graft-shops", r.Player, ListFor(r.World, r.Player), r.Player);

    [ClientRequest("graft-shop-open")]
    static void Open(Request r)
    {
        var w = r.World;
        string shop = r.Str("shop");
        if (Of(w, r.Player, shop) is not { } g) return;
        var body = r.Obj<Creature>("bearer") is { IsDestroyed: false } b && b != r.Player && w.Whereabouts(r.Player).Area is { } here && here == w.Whereabouts(b).Area
            && System.Numerics.Vector3.Distance(b.Position, r.Player.Position) <= ForkGraftPanel.LookMetres ? b : r.Player;
        w.System<Conversations.ConversationService>().StoreOpened(r.Player);   // ends the conversation the handbook's card was opened from
        w.Output?.Notify("graft-shop-panel", r.Player, new { grafter = g.Id, bearer = body.Id, shop }, r.Player);
    }
}
