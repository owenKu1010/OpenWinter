using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The psionic item creation feats of the Expanded Psionics Handbook that put one power in an item (专长描述.txt, XPH p.?): Imprint Stone (注能入石,
/// manifester level 1: a power stone, used once, price power level × manifester level × 25 gp), Craft Dorje (制造灵杖, level 5: 50 charges, a power of
/// any level, price level × manifester level × 750 gp) and Scribe Psionic Tattoo (绘制灵纹, level 3: a power of up to 3rd level that aims at a
/// creature, one day, price level × manifester level × 50 gp, whoever wears it and wills it is the target). The maker pays half in gold and 1/25 in
/// experience, plus the power's costly components (×50 for the dorje); the time is a day for each 1,000 gp (a tattoo one day). The maker has to know
/// the power; the item's manifester level is her own (the lowest that manifests it, at least). The made item is the potion, scroll or wand shell with
/// the power's spell as the item property (a power is a spell row in the engine), named for what it is. Power points: a dorje takes the power's
/// points every day of the work, a stone, tattoo or seal once, as manifesting it would. Not here: the cognizance crystal, psicrown, universal items and
/// psionic arms (their own systems).
/// </summary>
public static class PsionicItemMaking
{
    public enum Kind { Stone, Dorje, Tattoo, Seal }
    // Psionic seal (灵印; Lords of Madness): a power of up to 3rd level in a mark, used once; level × manifester level × 50 gp, manifester level 7. Done as a
    // thing carried and used like a tattoo, or cut on a door or chest close by (ForkPsiSeal, request 676); a seal also takes a spell of up to 3rd level the maker can cast,
    // at the lowest caster level that casts it, and that casting is used up as the work begins.
    public static readonly string[] FeatLabels = ["ZH_ImprintStone", "ZH_CraftDorje", "ZH_ScribePsiTattoo", "ZH_CraftPsionicSeal"];
    static readonly int[] MinManifester = [1, 5, 3, 7], PerLevel = [25, 750, 50, 50];
    public const int DorjeCharges = 50, TattooMaxLevel = 3;
    /// <summary>How near (metres) a door or chest has to be for a seal to be cut on it.</summary>
    public const float SealReach = 10f;

    static bool Near(Creature maker, GameObject target) => maker.Area != null && target.Area == maker.Area && System.Numerics.Vector3.Distance(maker.Position, target.Position) <= SealReach;

    /// <summary>The doors and chests close by that a seal can be cut on. Whether one is trapped already is not told: that would give a hidden trap away.</summary>
    public static List<GameObject> SealTargets(World w, Creature maker) =>
        maker.Area == null ? [] : maker.Area.Objects.Where(o => !o.IsDestroyed && (o is Door || o is Placeable && w.Inventory.HasInventory(o)) && Near(maker, o)).ToList();

    public sealed record Power(int Spell, int Level, int Class, int ManifesterLevel, bool IsSpell = false);

    /// <summary>The spells the maker could cut into a seal now.</summary>
    public static List<Power> SealSpells(World w, Creature maker) =>
        !ForkPsionics.On(w) ? [] : StaffMaking.Candidates(w, maker).Where(c => c.Level is >= 0 and <= TattooMaxLevel)
            .Select(c => new Power(c.Spell, c.Level, -1, c.MinCasterLevel, true)).ToList();

    public sealed record Plan(decimal Market, int Gold, int Xp, int Days, int ManifesterLevel, List<string> Problems);

    /// <summary>The powers the maker knows, with the manifesting class and her manifester level in it.</summary>
    public static List<Power> Known(World w, Creature maker)
    {
        var list = new List<Power>();
        if (!ForkPsionics.On(w)) return list;
        foreach (int cls in ForkPsionics.ClassesOf(w, maker))
        {
            int ml = ForkPsionics.ManifesterLevel(w, maker, cls);
            if (ml <= 0) continue;
            if (maker.Classes.FirstOrDefault(k => k.Class == cls) is { } own)
                for (int level = 0; level < own.KnownSpells.Length; level++)
                    foreach (int spell in own.KnownSpells[level])
                        if (!list.Any(p => p.Spell == spell)) list.Add(new Power(spell, Math.Max(1, level), cls, ml));
            foreach (var (spell, level) in ForkPsionics.ExtraPowers(w, maker, cls))
                if (!list.Any(p => p.Spell == spell)) list.Add(new Power(spell, Math.Max(1, level), cls, ml));
        }
        return list;
    }

    static bool HasFeat(World w, Creature maker, Kind kind)
    {
        int row = w.Resources.TwoDA("feat").Find("LABEL", FeatLabels[(int)kind]);
        return row >= 0 && CreatureRules.HasFeat(w, maker, row);
    }

    static CraftKind Shell(Kind kind) => kind switch { Kind.Stone => CraftKind.Scroll, Kind.Dorje => CraftKind.Wand, _ => CraftKind.Potion };
    static string Label(Kind kind) => kind switch { Kind.Stone => "Power stone", Kind.Dorje => "Dorje", Kind.Seal => "Psionic seal", _ => "Psionic tattoo" };

    public static Plan Evaluate(World w, Creature maker, Kind kind, int spell, uint target = 0)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        if (!ForkPsionics.On(w)) { why.Add("Psionics isn't in play."); return new Plan(0, 0, 0, 0, 0, why); }
        if (spell < 0) { why.Add("Choose the power to put in."); return new Plan(0, 0, 0, 0, 0, why); }
        var p = Known(w, maker).FirstOrDefault(x => x.Spell == spell) ?? (kind == Kind.Seal ? SealSpells(w, maker).FirstOrDefault(x => x.Spell == spell) : null);
        if (p == null) { why.Add("You don't know this power."); return new Plan(0, 0, 0, 0, 0, why); }
        int ml = p.ManifesterLevel;
        decimal market = (p.IsSpell && p.Level == 0 ? 0.5m : p.Level) * ml * PerLevel[(int)kind];
        var (cg, cx) = ItemCreation.Components(w, spell);
        int mult = kind == Kind.Dorje ? DorjeCharges : 1;
        var q = ItemCrafting.Cost(market, s, cx * mult, oneDay: kind == Kind.Tattoo);
        q = ItemCrafting.ForMaker(w, maker, q with { Gold = q.Gold + cg * mult });
        if (s.NeedFeat && !HasFeat(w, maker, kind)) why.Add("You don't have the feat to make this.");
        // a spell in a seal: the maker's own level has to reach the feat's, and the feat wants a psionic ability
        if (s.NeedCasterLevel && (p.IsSpell ? ItemEnchanting.MakerCasterLevel(w, maker) : ml) < MinManifester[(int)kind])
            why.Add(p.IsSpell ? $"This needs caster level {MinManifester[(int)kind]}." : $"This needs manifester level {MinManifester[(int)kind]}.");
        if (p.IsSpell && s.NeedFeat && !ForkPsionics.ClassesOf(w, maker).Any()) why.Add("This needs a psionic ability.");
        if (kind == Kind.Tattoo)
        {
            if (p.Level > TattooMaxLevel) why.Add($"A tattoo holds a power of level {TattooMaxLevel} at most.");
            if (!Combat.KensaiRules.AimsAtCreatures(w, spell)) why.Add("Only a power that aims at a creature can go in a tattoo.");
        }
        if (kind == Kind.Seal && p.Level > TattooMaxLevel) why.Add($"A seal holds a power of level {TattooMaxLevel} at most.");
        if (ItemCreation.SpellRow(w, spell, ml) < 0) why.Add("This power can't be put into that item.");
        // the power's own points: a dorje takes them each day of the work, a stone, tattoo or seal once
        int points = p.IsSpell ? 0 : ForkPsionics.BaseCost(w, spell, p.Level);
        if (ForkPsionics.PointsLeft(w, maker) < points) why.Add($"You need {points} power points today.");
        if (target != 0)
        {
            if (kind != Kind.Seal || SealTargets(w, maker).All(o => o.Id != target)) why.Add("You can't cut a seal there.");
            else if (SpellTable.Get(w, spell, "ImpactScript").Length == 0) why.Add("This power can't be cut into a seal on an object.");
        }
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        return new Plan(market, q.Gold, q.Xp, q.Days, ml, why);
    }

    public static bool Begin(World w, Creature maker, Kind kind, int spell, uint target = 0)
    {
        var plan = Evaluate(w, maker, kind, spell, target);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        bool cast = kind == Kind.Seal && Known(w, maker).All(x => x.Spell != spell);
        var today = cast ? spell.ToString() : ItemCreationJobs.PowerGroups([[spell]]);
        if (!w.System<ItemCreationJobs>().CastDay(maker, today)) { w.Output?.SendMessage(maker, cast ? "That spell isn't at hand." : "You don't have the power points for it today."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.PsionicItem, Spell = spell, SpellRow = ItemCreation.SpellRow(w, spell, plan.ManifesterLevel),
            CasterLevel = plan.ManifesterLevel, Days = plan.Days, Done = 1, StartMs = w.Clock.TotalMs, Props = target != 0 ? $"{(int)kind}:{target}" : ((int)kind).ToString(),
            Groups = kind == Kind.Dorje ? today : ItemCreationJobs.PowerPrefix,
            Resref = ItemCreation.Product(w, Shell(kind)),
        };
        if (plan.Days > 0)
        {
            w.System<ItemCreationJobs>().Add(job);
            w.Output?.SendMessage(maker, $"Item work begun: {plan.Gold} gold, {plan.Xp} experience; it takes {plan.Days} days.");
        }
        else
        {
            Finish(w, maker, job);
            w.Output?.SendMessage(maker, $"Item created: {plan.Gold} gold, {plan.Xp} experience.");
        }
        return true;
    }

    /// <summary>The item comes into the maker's pack: the shell with the power as its property, named for what it is.</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        var props = (j.Props ?? "").Split(':');
        if (props.Length > 1 && uint.TryParse(props[1], out var on))
        {
            // cut on the door or chest if the maker is still by it and it takes a seal; otherwise she keeps it, so nothing paid for is lost
            if (w.Get(on) is { } target && Near(maker, target) && ForkPsiSeal.Place(w, maker, target, j.Spell, j.CasterLevel))
            {
                w.Output?.SendMessage(maker, "The seal is cut.");
                w.Output?.Notify("craft-done", maker, new { spell = j.Spell, kind = j.Kind }, maker);
                return;
            }
            w.Output?.SendMessage(maker, "The seal couldn't be cut there; you keep it as a carried seal.");
        }
        var made = w.Inventory.CreateOn(j.Resref, maker, 1, "");
        if (made == null) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        var kind = int.TryParse(props[0], out var n) && n is >= 0 and <= 3 ? (Kind)n : Kind.Stone;
        made.Properties.RemoveAll(p => p.Type == ItemRules.PropCastSpell);
        made.Properties.Add(new ItemProperty
        {
            Type = ItemRules.PropCastSpell, SubType = j.SpellRow, CostTable = 3, CostTableValue = ItemCreation.UseValue(kind == Kind.Dorje ? CraftKind.Wand : CraftKind.Potion),
            OnItem = true, CasterLevel = j.CasterLevel,
        });
        if (kind == Kind.Dorje) made.Charges = DorjeCharges;
        made.Locals.Ints[ForkPsionicItem.Local] = Math.Max(1, j.CasterLevel);   // request 596 item 5: a psionic item, its manifester level
        made.Name = new OpenWinter.Aurora.Formats.LocString($"{Label(kind)}: {ItemCreation.SpellName(w, j.Spell)}");
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = j.Spell, kind = j.Kind }, maker);
    }
}
