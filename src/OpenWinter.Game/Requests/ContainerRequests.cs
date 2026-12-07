using OpenWinter.Game.Inventory;
using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Looting: a player who opens a container placeable (chest, barrel, body bag) sees its contents
/// ("container-open"), takes or puts items, and closes it again - explicitly, or by walking away.
/// Moving items fires the container's OnDisturbed and the player's acquire/unacquire events through
/// the inventory system.
/// </summary>
public sealed class ContainerService : IWorldSystem
{
    /// <summary>Maximum container reach, also enforced when the container itself moves.</summary>
    public const float ReachDistance = 3.5f;

    readonly World _world;
    readonly Dictionary<uint, uint> _open = new(); // player -> container
    readonly Dictionary<uint, Vector3> _openedAt = new(); // player's position when shown

    public ContainerService(World world) { _world = world; }

    public GameObject? OpenFor(Creature pc) => _open.TryGetValue(pc.Id, out var id) ? _world.Get(id) : null;

    /// <summary>Shows a container's contents to a player (called once the container has opened).</summary>
    public void Show(Creature pc, Placeable container) => Open(pc, container);

    /// <summary>
    /// 打开队友（雇兵/魔宠/召唤物）的背包：NWN 的「非战斗命令 → 物品栏」。
    /// 复用同一个 loot 窗口，取的放的都是这个生物身上的东西。
    /// </summary>
    public void ShowCreature(Creature pc, Creature holder) => Open(pc, holder);

    void Open(Creature pc, GameObject holder)
    {
        if (!pc.HasPlayer) return;
        // In somebody else's home the boxes are the owner's unless the owner left them open.
        if (holder is Placeable && !Rules.ForkHomes.MayOpen(_world, pc, holder)) return;
        if (OpenFor(pc) is { } previous && previous != holder) Close(pc);
        _open[pc.Id] = holder.Id;
        _openedAt[pc.Id] = pc.Position;
        Send(pc, holder);
    }

    void Send(Creature pc, GameObject holder)
    {
        var inv = _world.Inventory;
        var talk = _world.Resources.Talk;
        _world.Output?.Notify("container-open", holder, new
        {
            container = holder.Id,
            name = holder.Name.Resolve(talk),
            grid = Grid(inv.Shape(holder)),
            items = inv.Items(holder).Where(i => inv.Holder(i) == holder).Select(i => new
            {
                id = i.Id, name = i.Name.Resolve(talk), baseItem = i.BaseItem, stack = i.StackSize, icon = inv.Icon(i, pc), identified = i.Identified,
                x = i.InvX, y = i.InvY, info = inv.ItemInfo(i, pc),
            }).ToArray(),
            // 队友（雇兵/魔宠/召唤物）的背包窗口额外带上**它身上穿着的装备**，玩家可以直接换。
            equipment = holder is Creature wearer && wearer != pc ? Body(wearer, pc) : null,
        }, pc);
    }

    /// <summary>纸娃娃上显示的槽位（索引与 EquipSlot 位序一致）；箭袋/弹丸不显示。</summary>
    static readonly int[] PaperdollSlots = { 0, 1, 6, 9, 10, 3, 2, 4, 5, 7, 8 };

    object Body(Creature wearer, Creature viewer)
    {
        var inv = _world.Inventory;
        var talk = _world.Resources.Talk;
        var items = new List<object>();
        foreach (var (bit, item) in wearer.Equipment)
        {
            if (item == null || item.IsDestroyed) continue;
            items.Add(new
            {
                slot = EquipSlot.Index(bit), id = item.Id, name = item.Name.Resolve(talk), baseItem = item.BaseItem,
                stack = item.StackSize, icon = inv.Icon(item, viewer), identified = item.Identified, info = inv.ItemInfo(item, viewer),
            });
        }
        return new { slots = PaperdollSlots, items };
    }

    /// <summary>窗口里这个队友是不是我能指挥的伙伴（雇兵/魔宠/召唤物/被支配者）。</summary>
    static bool IsMyAssociate(World world, Creature pc, Creature c) =>
        c != pc && !c.IsDestroyed && !c.IsPC && Players.FamiliarPossession.Own(pc) is var own
        && (c.Master == own.Id || Society.AssociateService.AllAssociates(world, own).Contains(c));

    /// <summary>Re-sends the open container's contents (after a move into or out of it).</summary>
    public void Refresh(Creature pc)
    {
        if (OpenFor(pc) is { } container) Send(pc, container);
    }

    /// <summary>Refresh every current viewer after an authoritative container mutation.</summary>
    public void RefreshViewers(Placeable container) => RefreshViewers((GameObject)container);

    /// <summary>Refresh every current viewer (placeable or creature holder).</summary>
    public void RefreshViewers(GameObject container)
    {
        foreach (var pcId in _open.Where(pair => pair.Value == container.Id).Select(pair => pair.Key).ToArray())
            if (_world.Get<Creature>(pcId) is { HasPlayer: true, IsDestroyed: false } pc) Send(pc, container);
    }

    public void Close(Creature pc, bool notifyClient = true)
    {
        if (!_open.Remove(pc.Id, out var id)) return;
        _openedAt.Remove(pc.Id);
        var holder = _world.Get(id);
        if (holder is Placeable container)
        {
            // NWNX_ON_PLACEABLE_CLOSE, OBJECT_SELF the placeable (not skippable).
            var ev = Nwnx.NwnxEvent.Begin(_world, "NWNX_ON_PLACEABLE_CLOSE", container)?.Add("OBJECT", pc);
            ev?.Before();
            using var after = new Nwnx.NwnxEvent.AfterScope(ev);
            // The last looter closing it shuts the lid (OnClosed).
            if (!_open.ContainsValue(id) && DoorService.IsOpen(container)) DoorService.Close(_world, container, pc);
            if (notifyClient) _world.Output?.Notify("container-close", container, new { container = id }, pc);
            if (!_open.ContainsValue(id)) _world.System<Rules.CorpseSystem>().Closed(container);
        }
        else if (holder is Creature)
        {
            // 队友背包：没有开关盖、没有尸体回收，只要把窗口关掉。
            if (notifyClient) _world.Output?.Notify("container-close", holder, new { container = id }, pc);
        }
    }

    public void Step(float dt)
    {
        if (_open.Count == 0) return;
        foreach (var (pcId, containerId) in _open.ToList())
        {
            var pc = _world.Get<Creature>(pcId);
            var container = _world.Get(containerId);
            if (pc == null || pc.IsDestroyed) { _open.Remove(pcId); _openedAt.Remove(pcId); continue; }
            if (container == null || container.IsDestroyed || container.Area != pc.Area || pc.IsDead
                || _openedAt.TryGetValue(pcId, out var openedAt) && pc.Position != openedAt
                || Vector2.Distance(new(pc.Position.X, pc.Position.Y), new(container.Position.X, container.Position.Y)) > ReachDistance)
                Close(pc);
        }
    }

    /// <summary>A grid's shape for the client: columns, rows per page, pages (0 = unlimited).</summary>
    public static object Grid(GridShape g) => new { width = g.Width, pageHeight = g.PageHeight, pages = g.Pages };

    static (int, int)? Cell(Request r) => r.Int("x", -1) is >= 0 and var x && r.Int("y", -1) is >= 0 and var y ? (x, y) : null;

    // ----- client requests -----

    [ClientRequest("container-take")]
    static void Take(Request r)
    {
        var self = r.World.System<ContainerService>();
        if (self.OpenFor(r.Player) is not { } container || r.Obj<Item>("item") is not { } item) return;
        if (r.World.Inventory.Holder(item) != container) return;
        // Into a chosen backpack cell ({x, y}: dragged there), else wherever it fits.
        if (Cell(r) is { } cell) r.World.Inventory.MoveToCell(item, r.Player, cell.Item1, cell.Item2, actor: r.Player);
        else r.World.Inventory.MoveTo(item, r.Player, actor: r.Player, source: container);
        // A companion's pack has no placeable events to refresh it; a placeable already publishes through them.
        if (container is Creature) self.Refresh(r.Player);
    }

    /// <summary>Takes everything (the loot window's "Take all").</summary>
    [ClientRequest("container-take-all")]
    static void TakeAll(Request r)
    {
        var self = r.World.System<ContainerService>();
        if (self.OpenFor(r.Player) is not { } container) return;
        foreach (var item in r.World.Inventory.Items(container).ToList())
            r.World.Inventory.MoveTo(item, r.Player, actor: r.Player, source: container);
        // A companion's pack has no placeable events to refresh it; a placeable already publishes through them.
        if (container is Creature) self.Refresh(r.Player);
    }

    [ClientRequest("container-put")]
    static void Put(Request r)
    {
        var self = r.World.System<ContainerService>();
        if (self.OpenFor(r.Player) is not { } container || r.Obj<Item>("item") is not { } item) return;
        if (!r.Owns(item) || r.Player.Equipment.ContainsValue(item)) return;
        if (Cell(r) is { } cell) r.World.Inventory.MoveToCell(item, container, cell.Item1, cell.Item2, actor: r.Player);
        else r.World.Inventory.MoveTo(item, container, actor: r.Player, source: r.Player);
        // A companion's pack has no placeable events to refresh it; a placeable already publishes through them.
        if (container is Creature) self.Refresh(r.Player);
    }

    [ClientRequest("container-close")]
    static void CloseRequest(Request r) => r.World.System<ContainerService>().Close(r.Player, notifyClient: false);

    /// <summary>把队友背包里的东西装到它身上（槽位索引同 EquipSlot 位序）。</summary>
    [ClientRequest("container-equip")]
    static void EquipRequest(Request r)
    {
        var self = r.World.System<ContainerService>();
        if (self.OpenFor(r.Player) is not Creature wearer || r.Obj<Item>("item") is not { } item) return;
        if (r.World.Inventory.Holder(item) != wearer || !IsMyAssociate(r.World, r.Player, wearer)) return;
        int slot = r.Int("slot", -1);
        if (slot < 0 || slot > 21) return;
        r.World.Inventory.Equip(wearer, item, slot);
        self.Refresh(r.Player);
    }

    /// <summary>把队友身上的一件卸下来（回到它的背包）。</summary>
    [ClientRequest("container-unequip")]
    static void UnequipRequest(Request r)
    {
        var self = r.World.System<ContainerService>();
        if (self.OpenFor(r.Player) is not Creature wearer || r.Obj<Item>("item") is not { } item) return;
        if (!IsMyAssociate(r.World, r.Player, wearer) || InventorySystem.SlotOf(wearer, item) < 0) return;
        r.World.Inventory.Unequip(wearer, item);
        self.Refresh(r.Player);
    }
}
