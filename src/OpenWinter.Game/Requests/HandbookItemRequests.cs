using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>The handbook's two item cards made native: identify everything (card 4) and Weapons of Legacy (card 35).</summary>
public static class HandbookItemRequests
{
    [ClientRequest("identify-all")]
    static void IdentifyEverything(Request r)
    {
        var w = r.World;
        var (done, left) = IdentifyAll.Try(w, r.Player);
        w.Output?.Notify("identify-all", r.Player, new { identified = done, left }, r.Player);
        w.Output?.SendMessage(r.Player, done + left == 0 ? "You have nothing to identify." : $"Identified {done} items; {left} still unknown.");
    }

    [ClientRequest("legacy-open")]
    static void LegacyOpen(Request r) => Send(r);

    [ClientRequest("legacy-take")]
    static void LegacyTake(Request r)
    {
        if (LegacyWeapons.Take(r.World, r.Player, r.Int("row", 0))) Send(r);
    }

    [ClientRequest("legacy-ritual")]
    static void LegacyRitual(Request r)
    {
        if (ForkLegacyCost.Has(r.Player)) Answer(r, LegacyDiscovery.PerformNext(r.World, r.Player));
        else if (LegacyWeapons.Perform(r.World, r.Player)) Send(r);
    }

    /// <summary>Reforges the repaired remains of a legacy item: {item, save?}.</summary>
    [ClientRequest("legacy-reforge")]
    static void LegacyReforge(Request r) =>
        Answer(r, r.Obj<Objects.Item>("item") is { } item ? LegacyDiscovery.Reforge(r.World, r.Player, item, r.Int("save", 0)) : "Those aren't the remains of a legacy item.");

    /// <summary>Studies the remains of a legacy item, to learn what they are and their ritual: {item}.</summary>
    [ClientRequest("legacy-study")]
    static void LegacyStudy(Request r) =>
        Answer(r, r.Obj<Objects.Item>("item") is { } item ? LegacyDiscovery.Study(r.World, r.Player, item) : "Those aren't the remains of a legacy item.");

    /// <summary>Destroys the remains of a legacy item for good: {item}.</summary>
    [ClientRequest("legacy-destroy-remains")]
    static void LegacyDestroyRemains(Request r) =>
        Answer(r, r.Obj<Objects.Item>("item") is { } item ? LegacyDiscovery.DestroyRemains(r.World, r.Player, item) : "Those aren't the remains of a legacy item.");

    /// <summary>Gives up a legacy one unearthed: {}.</summary>
    [ClientRequest("legacy-abandon")]
    static void LegacyAbandon(Request r) => Answer(r, LegacyDiscovery.Abandon(r.World, r.Player));

    /// <summary>Activates a legacy ability (request 694): {i, target?, pos?: [x,y,z], empower?, quicken?}.</summary>
    [ClientRequest("legacy-use")]
    static void LegacyUse(Request r) =>
        Answer(r, LegacyAbilities.Use(r.World, r.Player, r.Int("i", 0), r.Id("target"), r.Element("pos") == null ? null : r.Vec("pos"), r.Bool("empower"), r.Bool("quicken")));

    /// <summary>A legacy feat's lasting choice: {i, feat: "channel" | "curative" | "empower" | "quicken"}.</summary>
    [ClientRequest("legacy-feat-pick")]
    static void LegacyFeatPick(Request r) => Answer(r, LegacyAbilities.Pick(r.World, r.Player, r.Int("i", 0), r.Str("feat")));

    /// <summary>Channel Legacy: {i}.</summary>
    [ClientRequest("legacy-channel")]
    static void LegacyChannel(Request r) => Answer(r, LegacyAbilities.Channel(r.World, r.Player, r.Int("i", 0)));

    /// <summary>Master Legacy: {}.</summary>
    [ClientRequest("legacy-master")]
    static void LegacyMaster(Request r) => Answer(r, LegacyAbilities.Master(r.World, r.Player));

    /// <summary>Transfer Legacy: {i, item}.</summary>
    [ClientRequest("legacy-transfer")]
    static void LegacyTransfer(Request r) => Answer(r, LegacyAbilities.Transfer(r.World, r.Player, r.Int("i", 0), r.Obj<Objects.Item>("item")));

    /// <summary>Where an ability may be moved to: {i}; answers legacy-transfer-list {i, items[{id, name}]} (one's own magic items and a companion's within touch).</summary>
    [ClientRequest("legacy-transfer-list")]
    static void LegacyTransferList(Request r)
    {
        var w = r.World;
        var pc = r.Player;
        var holders = new List<Objects.Creature> { pc };
        holders.AddRange(Society.PartyService.Of(w).PartyOf(pc).Where(c => c != pc && c.Area == pc.Area && System.Numerics.Vector3.Distance(c.Position, pc.Position) <= 2.5f));
        var items = holders.SelectMany(c => (c == pc ? w.Inventory.AllItems(c) : c.Equipment.Values).Select(item => (c, item)))
            .Where(x => !x.item.IsDestroyed && x.item.Properties.Count > 0 && LegacyAbilities.Slots(w, x.item).Count == 0
                        && x.item.Locals.Floats.GetValueOrDefault(LegacyAbilities.LentUntil) <= (float)w.GameTime)
            .Select(x => new { id = x.item.Id, name = (x.c == pc ? "" : x.c.Name + " · ") + x.item.Name.Resolve(w.Resources.Talk) }).ToArray();
        w.Output?.Notify("legacy-transfer-list", pc, new { i = r.Int("i", 0), items }, pc);
    }

    /// <summary>The legacy champion exchanges an ability for good: {i, row}.</summary>
    [ClientRequest("legacy-swap")]
    static void LegacySwap(Request r)
    {
        int row = r.Int("row", -1);
        bool works = LegacyAbilities.Read(r.World, row) is not { } a || LegacyDiscovery.Works(a.Kind, a.Param1);
        Answer(r, works ? LegacyAbilities.Swap(r.World, r.Player, r.Int("i", 0), row) : "Something it needs isn't in the game yet.");
    }

    /// <summary>The legacy champion gives an ability one more use a day for good: {i}.</summary>
    [ClientRequest("legacy-extra")]
    static void LegacyExtra(Request r) => Answer(r, LegacyAbilities.AddUse(r.World, r.Player, r.Int("i", 0)));

    /// <summary>The abilities one of the holder's may be exchanged for: {i}; answers legacy-swap-list {i, rows[]}.</summary>
    [ClientRequest("legacy-swap-list")]
    static void LegacySwapList(Request r)
    {
        var w = r.World;
        int i = r.Int("i", 0);
        var rows = LegacyAbilities.Choices(w, r.Player, i).Select(a => new { row = a.Row, name = a.Name, kind = a.Kind.ToLowerInvariant(), uses = a.PerDay, desc = a.Desc }).ToArray();
        w.Output?.Notify("legacy-swap-list", r.Player, new { i, rows }, r.Player);
    }

    static void Answer(Request r, string why)
    {
        if (why.Length > 0) r.World.Output?.SendMessage(r.Player, why);
        else Send(r);
    }

    static void Send(Request r)
    {
        var w = r.World;
        var pc = r.Player;
        var all = LegacyWeapons.All(w);
        int owned = LegacyWeapons.Owned(w, pc);
        var weapons = all.Select(x =>
        {
            var why = LegacyWeapons.Problems(w, pc, x);
            return new { row = x.Row, name = x.Name, resref = x.ResRef, text = x.Text, cost = x.Cost, can = why.Count == 0, why };
        }).ToArray();
        bool custom = ForkLegacyCost.Has(pc);   // one's own legacy: owned = -1
        var next = custom ? LegacyDiscovery.Next(w, pc) : LegacyWeapons.Next(w, pc);
        w.Output?.Notify("legacy-open", pc, new
        {
            enabled = custom || LegacyWeapons.Enabled(w), owned = custom ? -1 : owned, custom,
            ownedName = custom ? LegacyDiscovery.ItemOf(w, pc)?.Name.Resolve(w.Resources.Talk) ?? "" : all.FirstOrDefault(x => x.Row == owned)?.Name ?? "",
            ritual = next == null ? null : new { tier = next.Tier, cost = next.Cost, can = next.Problems.Count == 0, why = next.Problems },
            weapons,
            // uses / max: -1 always on, 0 at will, else a day's
            master = LegacyAbilities.HasLegacyFeat(w, pc, LegacyAbilities.LabelMaster), masterActive = LegacyAbilities.MasterActive(w, pc),
            // remains of destroyed legacy items in the pack
            remains = w.Inventory.AllItems(pc).Where(LegacyDiscovery.IsRemains).Select(item => (item, ritual: LegacyDiscovery.Reforging(w, pc, item))).Where(x => x.ritual != null)
                .Select(x => new
                {
                    id = x.item.Id, name = x.item.Name.Resolve(w.Resources.Talk), tier = x.ritual!.Tier, cost = x.ritual.Cost, can = x.ritual.Problems.Count == 0, why = x.ritual.Problems,
                    destroyCost = LegacyDiscovery.Destroying(w, pc, x.item)!.Cost, canDestroy = LegacyDiscovery.Destroying(w, pc, x.item)!.Problems.Count == 0,
                    known = LegacyDiscovery.Known(w, pc, x.item), studyWhy = LegacyDiscovery.Known(w, pc, x.item) < 2 ? LegacyDiscovery.StudyProblems(w, pc, x.item) : [],
                    needSave = !LegacyDiscovery.FormerOwner(w, pc, x.item)
                               && LegacyDiscovery.Tables(w).FirstOrDefault(t => t.Code == x.item.Locals.Strings.GetValueOrDefault(LegacyDiscovery.BrokenTable, "")) is { } t && LegacyDiscovery.NeedsSave(t),
                }).ToArray(),
            canTransfer = LegacyAbilities.HasLegacyFeat(w, pc, LegacyAbilities.LabelTransfer),
            abilities = LegacyAbilities.List(w, pc).Select(e => new
            {
                i = e.Index, row = e.Ability.Row, name = e.Ability.Name, level = e.Level, tier = LegacyAbilities.Tier(e.Level), unlocked = e.Open,
                uses = e.Left, max = e.Max, list = e.Ability.List, kind = e.Ability.Kind.ToLowerInvariant(), desc = e.Ability.Desc,
                swapped = e.Swapped, extra = e.Extra, canSwap = LegacyAbilities.CanSwap(w, pc, e), canAdd = LegacyAbilities.CanAddUse(w, pc, e),
                lent = e.Index >= LegacyAbilities.LentIndex,
                chosen = LegacyAbilities.Chosen(w, pc, e.Index),
                picks = new[] { "channel", "curative", "empower", "quicken" }.Where(f => LegacyAbilities.CanPick(w, pc, e, f)).ToArray(),
            }).ToArray(),
        }, pc);
    }
}
