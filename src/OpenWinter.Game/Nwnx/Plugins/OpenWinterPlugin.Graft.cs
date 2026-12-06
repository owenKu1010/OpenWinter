using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>GraftByLabel (push the fork_graft.2da Label; pops its row, -1 for none).</summary>
    [NwnxFunc("OpenWinter", "GraftByLabel")]
    static void GraftByLabel(NwnxCall n) => n.Push(ForkGraft.Find(n.World, n.PopString()));

    /// <summary>HasGraft (push the creature, the graft; pops 1 when it carries it, else 2).</summary>
    [NwnxFunc("OpenWinter", "HasGraft")]
    static void HasGraft(NwnxCall n)
    {
        int graft = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkGraft.Has(c, graft) ? 1 : 2);
    }

    /// <summary>GraftCount (push the creature; pops how many grafts it carries).</summary>
    [NwnxFunc("OpenWinter", "GraftCount")]
    static void GraftCount(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkGraft.List(c).Count : 0);

    /// <summary>GraftAt (push the creature, the index from 0; pops the graft's row, -1 past the end).</summary>
    [NwnxFunc("OpenWinter", "GraftAt")]
    static void GraftAt(NwnxCall n)
    {
        int index = n.PopInt();
        var list = n.PopObject<Creature>() is { } c ? ForkGraft.List(c) : new List<int>();
        n.Push(index >= 0 && index < list.Count ? list[index] : -1);
    }

    /// <summary>GraftInSlot (push the creature, the Slot; pops the graft in that place, -1 for none).</summary>
    [NwnxFunc("OpenWinter", "GraftInSlot")]
    static void GraftInSlot(NwnxCall n)
    {
        string slot = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkGraft.InSlot(n.World, c, slot.Trim()) : -1);
    }

    /// <summary>GraftFits (push the creature, the graft; pops 1 when the body can take it, else Rules.ForkGraft's code).</summary>
    [NwnxFunc("OpenWinter", "GraftFits")]
    static void GraftFits(NwnxCall n)
    {
        int graft = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkGraft.Fits(n.World, c, graft) : ForkGraft.NoSuch);
    }

    /// <summary>GraftInstall (push the creature, the graft, 1 to force; pops 1 or the code): at once, nothing paid.</summary>
    [NwnxFunc("OpenWinter", "GraftInstall")]
    static void GraftInstall(NwnxCall n)
    {
        bool force = n.PopInt() != 0;
        int graft = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkGraft.Install(n.World, c, graft, null, force) : ForkGraft.NoSuch);
    }

    /// <summary>GraftRemove (push the creature, the graft; pops 1, or -12 when it isn't worn): at once.</summary>
    [NwnxFunc("OpenWinter", "GraftRemove")]
    static void GraftRemove(NwnxCall n)
    {
        int graft = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkGraft.Remove(n.World, c, graft) : ForkGraft.NoSuch);
    }

    /// <summary>GraftCost (push the maker, the bearer, the graft, what: 0 gold, 1 XP in all, 2 the pool's part, 3 game hours; pops it).</summary>
    [NwnxFunc("OpenWinter", "GraftCost")]
    static void GraftCost(NwnxCall n)
    {
        int what = n.PopInt(), graft = n.PopInt();
        var bearer = n.PopObject<Creature>();
        var maker = n.PopObject<Creature>();
        if (maker == null || bearer == null) { n.Push(0); return; }
        var cost = ForkGraft.Cost(n.World, maker, bearer, graft);
        n.Push(what switch { 0 => cost.Gold, 1 => cost.Xp, 2 => cost.FromPool, _ => cost.Hours });
    }

    /// <summary>GraftBegin (push the maker, the bearer, the graft, 1 to only ask; pops 1 or the code): pays and starts the work.</summary>
    [NwnxFunc("OpenWinter", "GraftBegin")]
    static void GraftBegin(NwnxCall n)
    {
        bool ask = n.PopInt() != 0;
        int graft = n.PopInt();
        var bearer = n.PopObject<Creature>();
        var maker = n.PopObject<Creature>();
        n.Push(maker == null || bearer == null ? ForkGraft.NoSuch
            : ask ? ForkGraft.Refusal(n.World, maker, bearer, graft) : ForkGraft.Begin(n.World, maker, bearer, graft));
    }

    /// <summary>GraftBeginRemoval (push the surgeon, the bearer, the graft; pops 1 or the code): eight hours of work.</summary>
    [NwnxFunc("OpenWinter", "GraftBeginRemoval")]
    static void GraftBeginRemoval(NwnxCall n)
    {
        int graft = n.PopInt();
        var bearer = n.PopObject<Creature>();
        var surgeon = n.PopObject<Creature>();
        n.Push(surgeon == null || bearer == null ? ForkGraft.NoSuch : ForkGraft.BeginRemoval(n.World, surgeon, bearer, graft));
    }

    /// <summary>GraftWork (push the maker; pops the game hours of work left, 0 none or just finished).</summary>
    [NwnxFunc("OpenWinter", "GraftWork")]
    static void GraftWork(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkGraft.Work(n.World, c) : 0);

    /// <summary>GraftJob (push the maker; pops the graft being worked on, -1 when idle).</summary>
    [NwnxFunc("OpenWinter", "GraftJob")]
    static void GraftJob(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkGraft.Job(n.World, c) is { } job ? job.Graft : -1);

    /// <summary>GraftSkip (push the maker, 1 to force; pops 1 when the time was passed and the work ended, else 2).</summary>
    [NwnxFunc("OpenWinter", "GraftSkip")]
    static void GraftSkip(NwnxCall n)
    {
        bool force = n.PopInt() != 0;
        n.Push(n.PopObject<Creature>() is { } c && ForkGraft.Skip(n.World, c, force) ? 1 : 2);
    }

    /// <summary>GraftCancel (push the maker; pops 1 when work was dropped, else 2).</summary>
    [NwnxFunc("OpenWinter", "GraftCancel")]
    static void GraftCancel(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkGraft.Cancel(c) ? 1 : 2);

    /// <summary>GraftPool (push the maker; pops the XP left in its graft pool).</summary>
    [NwnxFunc("OpenWinter", "GraftPool")]
    static void GraftPool(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkGraft.Pool(n.World, c) : 0);

    /// <summary>GraftResume (push the maker; pops 1 when it sits down to its work or is at it, else the code).</summary>
    [NwnxFunc("OpenWinter", "GraftResume")]
    static void GraftResume(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkGraft.Resume(n.World, c) : ForkGraft.NoSuch);

    /// <summary>GraftWorking (push the maker; pops 1 while a sitting is under way, else 2).</summary>
    [NwnxFunc("OpenWinter", "GraftWorking")]
    static void GraftWorking(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkGraft.Working(c) ? 1 : 2);

    /// <summary>GraftSuits (push the creature, the graft; pops 1 when the body is one the graft is meant for, else 2).</summary>
    [NwnxFunc("OpenWinter", "GraftSuits")]
    static void GraftSuits(NwnxCall n)
    {
        int graft = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkGraft.Suits(n.World, c, graft) ? 1 : 2);
    }

    /// <summary>GraftWither (push the creature, the graft, game hours; pops 1, 2 when it isn't worn): it drops off then; 0 hours: it stays.</summary>
    [NwnxFunc("OpenWinter", "GraftWither")]
    static void GraftWither(NwnxCall n)
    {
        int hours = n.PopInt(), graft = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkGraft.SetWither(n.World, c, graft, hours) ? 1 : 2);
    }

    /// <summary>GraftWitherLeft (push the creature, the graft; pops the game hours before it drops off, 0 when it isn't withering).</summary>
    [NwnxFunc("OpenWinter", "GraftWitherLeft")]
    static void GraftWitherLeft(NwnxCall n)
    {
        int graft = n.PopInt();
        if (n.PopObject<Creature>() is not { } c) { n.Push(0); return; }
        ForkGraft.Wither(n.World, c);
        n.Push(ForkGraft.WitherLeft(n.World, c, graft));
    }

    /// <summary>GraftSpare (push the surgeon, the graft; pops the game hours its spare of that graft is still good, 0 for none).</summary>
    [NwnxFunc("OpenWinter", "GraftSpare")]
    static void GraftSpare(NwnxCall n)
    {
        int graft = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkGraft.Spare(n.World, c, graft) : 0);
    }

    /// <summary>GraftGiveSpare (push the creature, the graft, game hours; pops nothing): a spare good that long; 0: none.</summary>
    [NwnxFunc("OpenWinter", "GraftGiveSpare")]
    static void GraftGiveSpare(NwnxCall n)
    {
        int hours = n.PopInt(), graft = n.PopInt();
        if (n.PopObject<Creature>() is { } c) ForkGraft.SetSpare(n.World, c, graft, hours);
    }

    /// <summary>GraftMissingSpell (push the maker, the graft; pops the first spell its making asks that the maker has not ready, -1 for none).</summary>
    [NwnxFunc("OpenWinter", "GraftMissingSpell")]
    static void GraftMissingSpell(NwnxCall n)
    {
        int graft = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkGraft.Valid(n.World, graft) ? ForkGraft.MissingSpell(n.World, c, graft) : -1);
    }

    /// <summary>
    /// GraftPanel (request 234; push the player's creature, the body or invalid for itself; pops 1 when the client
    /// was told to open the graft panel on that body, else 2).
    /// </summary>
    [NwnxFunc("OpenWinter", "GraftPanel")]
    static void GraftPanel(NwnxCall n)
    {
        var body = n.PopObject<Creature>();
        if (n.PopObject<Creature>() is not { HasPlayer: true } pc) { n.Push(2); return; }
        OpenWinter.Game.Players.ForkGraftPanel.Open(n.World, pc, body ?? pc);
        n.Push(1);
    }

    /// <summary>GraftShopPanel (request 465; push the player's creature, the grafter, the body or invalid for the player; pops 1 when the client was told to open the commission panel, else 2).</summary>
    [NwnxFunc("OpenWinter", "GraftShopPanel")]
    static void GraftShopPanel(NwnxCall n)
    {
        var body = n.PopObject<Creature>();
        var grafter = n.PopObject<Creature>();
        if (n.PopObject<Creature>() is not { HasPlayer: true } pc || grafter == null) { n.Push(2); return; }
        OpenWinter.Game.Players.ForkGraftShopPanel.Open(n.World, pc, grafter, body ?? pc);
        n.Push(1);
    }

    /// <summary>GraftShopCommission (push the payer, the grafter, the body, the graft; pops 1 when the grafter was set to the work and the price taken, else ForkGraft's code).</summary>
    [NwnxFunc("OpenWinter", "GraftShopCommission")]
    static void GraftShopCommission(NwnxCall n)
    {
        int graft = n.PopInt();
        var body = n.PopObject<Creature>();
        var grafter = n.PopObject<Creature>();
        var payer = n.PopObject<Creature>();
        n.Push(payer == null || grafter == null || body == null ? ForkGraft.NoSuch : ForkGraftShop.Commission(n.World, payer, grafter, body, graft));
    }

    /// <summary>GraftShopPrice (push the grafter, the graft; pops the gold it asks, -1 when it does not make that graft).</summary>
    [NwnxFunc("OpenWinter", "GraftShopPrice")]
    static void GraftShopPrice(NwnxCall n)
    {
        int graft = n.PopInt();
        var grafter = n.PopObject<Creature>();
        n.Push(grafter != null && ForkGraftShop.Entry(n.World, grafter, graft).Offered ? ForkGraftShop.Price(n.World, grafter, graft) : -1);
    }
}
