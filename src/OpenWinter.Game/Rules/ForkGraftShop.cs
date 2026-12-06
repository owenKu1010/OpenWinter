using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A grafter who makes grafts for pay (request 465; the rules of the making are <see cref="ForkGraft"/>). The player pays the market price
/// (fork_graft.2da Price, times the shop's PriceMult) in gold, all at once, and pays no experience (the grafter bears that, as a maker does) and
/// no spells (the grafter has them); the work is the grafter's own job (OW_GRAFT_JOB ... on the grafter, so it is saved), with the player or the
/// companion as the body. A day of eight hours for each 1,000 gp (DMG ch.7): the grafter works while the body is at hand as the graft's kind
/// asks (<see cref="ForkGraft.Resume"/>), a Magic of Eberron kind may be left for days. What is not yet done when the work is given up, or left
/// so long it dies (the kind's IdleDays), is paid back: the price times the hours not worked over the hours in all (<see cref="Refund"/>).
/// <para>
/// What a grafter makes: the kinds it knows (OW_GRAFT_KNOW_&lt;Label&gt; on it, as for any maker), narrowed by the string local OW_GRAFT_SHOP, a
/// <c>fork_graftshop.2da</c> Shop name: rows Shop, Graft (a fork_graft Label, or "TYPE:" and a fork_grafttype Label for the whole kind), PriceMult
/// (empty: 1) and RemovePrice (gold for taking such a graft out; empty: free). Without OW_GRAFT_SHOP, or with no row of that name, every graft
/// of the kinds it knows is on offer at the market price.
/// </para>
/// </summary>
public static class ForkGraftShop
{
    public const string Table = "fork_graftshop", ShopLocal = "OW_GRAFT_SHOP";
    public const string FreeLocal = "OW_GRAFT_JOB_FREE", PaidLocal = "OW_GRAFT_JOB_PAID", TotalLocal = "OW_GRAFT_JOB_TOTAL", PayerLocal = "OW_GRAFT_JOB_PAYER";
    /// <summary>On the body: the grafter at work on its graft (an object), for the status row.</summary>
    public const string CommissionLocal = "OW_GRAFT_COMMISSION";

    /// <summary>The creature that paid for the grafter's work now (0: none).</summary>
    public static uint Payer(Creature grafter) => grafter.Locals.Objects.GetValueOrDefault(PayerLocal);

    /// <summary>The grafter's work no longer has a buyer or a price (called as its job is cleared).</summary>
    internal static void Forget(Creature maker)
    {
        if (maker.Locals.Objects.TryGetValue(PayerLocal, out _)) maker.Locals.Objects.Remove(PayerLocal);
        maker.Locals.Ints.Remove(FreeLocal); maker.Locals.Ints.Remove(PaidLocal); maker.Locals.Ints.Remove(TotalLocal); maker.Locals.Ints.Remove(ForkGraftWorkshop.AreaLocal);
    }

    /// <summary>Whether the graft is on offer from the grafter, its price multiplier and what taking one out costs (the first row of the shop that names it).</summary>
    public static (bool Offered, double Mult, int RemovePrice) Entry(World w, Creature grafter, int graft)
    {
        if (!ForkGraft.Valid(w, graft)) return (false, 1, 0);
        int kind = ForkGraft.Kind(w, graft);
        if (kind < 0 || ForkGraft.Knows(w, grafter, kind) <= 0 && !ForkGraftWorkshop.IsVirtual(grafter)) return (false, 1, 0);
        string shop = grafter.Locals.Strings.GetValueOrDefault(ShopLocal) ?? "";
        var t = w.Resources.TwoDA(Table);
        bool any = false;
        string label = w.Resources.TwoDA(ForkGraft.Table).Get(graft, "Label").Trim(), kindLabel = w.Resources.TwoDA(ForkGraft.TypeTable).Get(kind, "Label").Trim();
        for (int r = 0; shop.Length > 0 && r < t.RowCount; r++)
        {
            if (!t.Get(r, "Shop").Trim().Equals(shop, StringComparison.OrdinalIgnoreCase)) continue;
            any = true;
            string g = t.Get(r, "Graft").Trim();
            bool match = g.StartsWith("TYPE:", StringComparison.OrdinalIgnoreCase) ? g[5..].Trim().Equals(kindLabel, StringComparison.OrdinalIgnoreCase) : g.Equals(label, StringComparison.OrdinalIgnoreCase);
            if (!match) continue;
            double mult = t.Get(r, "PriceMult").Trim() is { Length: > 0 } m && double.TryParse(m, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : 1;
            return (true, Math.Max(0, mult), Math.Max(0, t.GetInt(r, "RemovePrice", 0)));
        }
        return (!any, 1, 0);
    }

    /// <summary>The gold the grafter asks for the graft: the market price times the shop's multiplier.</summary>
    public static int Price(World w, Creature grafter, int graft) =>
        Entry(w, grafter, graft) is { Offered: true } e ? (int)Math.Round(Math.Max(0, w.Resources.TwoDA(ForkGraft.Table).GetInt(graft, "Price", 0)) * e.Mult) : 0;

    /// <summary>The game hours the work takes the grafter (a day of eight hours for each 1,000 gp of market price).</summary>
    public static int Hours(World w, Creature grafter, Creature bearer, int graft)
    {
        int hours = ForkGraft.Cost(w, grafter, bearer, graft).Hours;
        return hours;
    }

    /// <summary>Why the grafter cannot start that graft for the payer on that body (a code below 1: ForkGraft's), or <see cref="ForkGraft.Ok"/>.</summary>
    public static int Refusal(World w, Creature payer, Creature grafter, Creature bearer, int graft)
    {
        if (!ForkGraft.Valid(w, graft)) return ForkGraft.NoSuch;
        if (ForkGraft.Work(w, grafter) > 0 || grafter.Locals.Ints.GetValueOrDefault(ForkGraft.JobLocal) != 0) return ForkGraft.Busy;
        if (!Entry(w, grafter, graft).Offered) return ForkGraft.UnknownKind;
        if (!ForkGraft.Near(w, grafter, bearer)) return ForkGraft.TooFar;
        if (grafter.InCombat || bearer.InCombat || payer.InCombat) return ForkGraft.Fighting;
        if (!ForkGraft.Place(w, grafter, graft)) return ForkGraft.NoPlace;
        int fits = ForkGraft.Fits(w, bearer, graft);
        if (fits != ForkGraft.Ok) return fits;
        return payer.Gold < Price(w, grafter, graft) ? ForkGraft.NoGold : ForkGraft.Ok;
    }

    /// <summary>The payer hires the grafter: takes the whole price from them and sets the grafter to the work. <see cref="ForkGraft.Ok"/>, or <see cref="Refusal"/>'s code.</summary>
    public static int Commission(World w, Creature payer, Creature grafter, Creature bearer, int graft)
    {
        int no = Refusal(w, payer, grafter, bearer, graft);
        if (no != ForkGraft.Ok) return no;
        int price = Price(w, grafter, graft), hours = Hours(w, grafter, bearer, graft);
        if (price > 0) w.Inventory.ChangeGold(payer, -price);
        ForkGraft.Note(w, grafter, bearer, graft + 1, hours);
        grafter.Locals.Ints[FreeLocal] = 1;
        grafter.Locals.Ints[PaidLocal] = price;
        grafter.Locals.Ints[TotalLocal] = Math.Max(1, hours);
        grafter.Locals.Objects[PayerLocal] = payer.Id;
        bearer.Locals.Objects[CommissionLocal] = grafter.Id;
        ForkGraft.Resume(w, grafter);   // sits down at once if it can; if not (the day's sitting is done, the body away) the work waits
        return ForkGraft.Ok;
    }

    /// <summary>The payer has the grafter take a graft out of the body: paid in full (the shop's RemovePrice, free when none) as it starts, no refund.</summary>
    public static int CommissionRemoval(World w, Creature payer, Creature grafter, Creature bearer, int graft)
    {
        if (!ForkGraft.Has(bearer, graft)) return ForkGraft.NotWorn;
        int price = Entry(w, grafter, graft) is { Offered: true } e ? e.RemovePrice : 0;
        if (payer.Gold < price) return ForkGraft.NoGold;
        if (ForkGraft.Work(w, grafter) > 0 || grafter.Locals.Ints.GetValueOrDefault(ForkGraft.JobLocal) != 0) return ForkGraft.Busy;
        grafter.Locals.Ints[FreeLocal] = 1;
        int code = ForkGraft.BeginRemoval(w, grafter, bearer, graft);
        if (code != ForkGraft.Ok) { grafter.Locals.Ints.Remove(FreeLocal); return code; }
        if (price > 0) w.Inventory.ChangeGold(payer, -price);
        return ForkGraft.Ok;
    }

    /// <summary>Pays back the part of the price for the work not yet done (what was worked stays paid). Returns the gold given back.</summary>
    public static int Refund(World w, Creature grafter)
    {
        int paid = grafter.Locals.Ints.GetValueOrDefault(PaidLocal), total = grafter.Locals.Ints.GetValueOrDefault(TotalLocal);
        if (paid <= 0 || total <= 0 || ForkGraft.Job(w, grafter) is not { Removal: false }) return 0;
        int left = Math.Clamp(grafter.Locals.Ints.GetValueOrDefault(ForkGraft.JobLeftLocal), 0, total);
        int back = (int)((long)paid * left / total);
        if (back > 0 && grafter.Locals.Objects.TryGetValue(PayerLocal, out uint id) && w.Get<Creature>(id) is { } payer)
        {
            w.Inventory.ChangeGold(payer, back);
            w.Output?.Notify("graft-result", payer, new { op = "refund", graft = ForkGraft.Job(w, grafter)?.Graft ?? -1, code = ForkGraft.Ok, gold = back, grafter = grafter.Id }, payer);
            return back;
        }
        return 0;
    }

    /// <summary>Gives up the work the payer paid for: the unworked part comes back. Returns the gold, or -1 when there was no such work.</summary>
    public static int Cancel(World w, Creature payer, Creature grafter)
    {
        ForkGraft.Work(w, grafter);   // bring it up to the clock: a finished work is not cancelled
        if (ForkGraft.Job(w, grafter) is not { Removal: false } || !grafter.Locals.Objects.TryGetValue(PayerLocal, out uint id) || id != payer.Id) return -1;
        int back = Refund(w, grafter);
        if (ForkGraft.Job(w, grafter) is { Bearer: { } body }) body.Locals.Objects.Remove(CommissionLocal);
        ForkGraft.Cancel(grafter);
        return back;
    }
}
