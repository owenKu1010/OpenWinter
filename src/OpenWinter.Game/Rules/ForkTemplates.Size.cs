using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 685: a template that makes the creature a size larger for good (Dragon #313 half-ogre and half-minotaur; MM p.291).
/// fork_template, all optional: SizeAdd (categories, up to huge), SizeFrom (the largest own size that grows, 3 for "Small or
/// Medium only"; blank: any below huge), SizeSpeed (feet added to the land and fly speed, only when the creature did grow),
/// SizeScale (how large the model is drawn a step, percent; blank 130), SizeLA (level adjustment added over the LA column only when it did grow: the half-ogre). A creature that grows also gets the changes of MM's size
/// table (Strength, Dexterity, Constitution and natural armour), over and above what the template's own columns give. Whether it
/// grows is settled when the template is laid on and undone when it goes. The step is part of the creature's size change
/// (<see cref="ForkSizeChange"/>), so the saved character keeps its own size and what it wields is of the new size.
/// </summary>
public sealed partial class ForkTemplates
{
    public const string SizeLocalPrefix = "OW_TEMPLATE_SIZE_", SizeFromPrefix = "OW_TEMPLATE_SIZEFROM_";

    /// <summary>MM p.291, the step up from each size (1 tiny to 4 large): Strength, Dexterity, Constitution, natural armour.</summary>
    static (int Str, int Dex, int Con, int Natural) GrowthFrom(int size) => size switch
    {
        1 => (4, -2, 0, 0),
        2 => (4, -2, 2, 0),
        3 => (8, -2, 4, 2),
        4 => (8, -2, 4, 3),
        _ => (0, 0, 0, 0),
    };

    static (int Str, int Dex, int Con, int Natural) Growth(Creature c, string label)
    {
        var sum = (Str: 0, Dex: 0, Con: 0, Natural: 0);
        string key = label.ToUpperInvariant();
        int from = c.Locals.Ints.GetValueOrDefault(SizeFromPrefix + key);
        for (int i = 0; i < c.Locals.Ints.GetValueOrDefault(SizeLocalPrefix + key); i++)
        {
            var g = GrowthFrom(from + i);
            sum = (sum.Str + g.Str, sum.Dex + g.Dex, sum.Con + g.Con, sum.Natural + g.Natural);
        }
        return sum;
    }

    /// <summary>What the size a template added changes in an ability; outside the cap on bonuses from effects.</summary>
    public static int SizeAbility(Creature c, int ability)
    {
        if (c.Locals.Ints.GetValueOrDefault(ForkSizeChange.OwnShiftLocal) == 0 || ability is not (NwRules.AbilityStr or NwRules.AbilityDex or NwRules.AbilityCon)) return 0;
        int sum = 0;
        foreach (var label in Of(c))
        {
            var g = Growth(c, label);
            sum += ability == NwRules.AbilityStr ? g.Str : ability == NwRules.AbilityDex ? g.Dex : g.Con;
        }
        return sum;
    }

    // settled once, when the template is laid on
    static void GrowOnLay(World w, Creature c, string label, int row)
    {
        int add = Int(w, row, "SizeAdd");
        if (add <= 0) return;
        CreatureRules.EnsureInit(w, c);
        int own = c.Size - c.SizeShift + c.Locals.Ints.GetValueOrDefault(ForkSizeChange.OwnShiftLocal);
        int upTo = Int(w, row, "SizeFrom") is > 0 and var most ? most : ForkSizeChange.Largest - 1;
        if (own < ForkSizeChange.Smallest || own > upTo) return;
        int steps = Math.Min(add, ForkSizeChange.Largest - own);
        if (steps <= 0) return;
        SetInt(c, SizeLocalPrefix + label.ToUpperInvariant(), steps);
        SetInt(c, SizeFromPrefix + label.ToUpperInvariant(), own);
        SyncSize(w, c);
    }

    static void ForgetSize(World w, Creature c, string label)
    {
        if (!c.Locals.Ints.ContainsKey(SizeLocalPrefix + label.ToUpperInvariant())) return;
        ForgetInt(c, SizeLocalPrefix + label.ToUpperInvariant());
        ForgetInt(c, SizeFromPrefix + label.ToUpperInvariant());
        SyncSize(w, c);
    }

    // the sum of what the templates add, and the drawn scale, as ForkSizeChange reads them
    static void SyncSize(World w, Creature c)
    {
        int steps = 0;
        double scale = 1;
        foreach (var label in Of(c))
        {
            int n = c.Locals.Ints.GetValueOrDefault(SizeLocalPrefix + label.ToUpperInvariant());
            if (n <= 0 || Row(w, label) is not (>= 0 and var row)) continue;
            steps += n;
            scale *= Math.Pow((Int(w, row, "SizeScale") is > 0 and var percent ? percent : 130) / 100.0, n);
        }
        bool changed = Put(c, ForkSizeChange.OwnShiftLocal, steps);
        Put(c, ForkSizeChange.OwnScaleLocal, steps == 0 ? 0 : (int)Math.Round(scale * 1000));
        ForkSizeChange.Sync(w, c);
        if (changed) CreatureRules.SyncHitPoints(w, c);
    }

    /// <summary>SizeSpeed of the templates that did make the creature larger.</summary>
    static int SizeSpeed(World w, Creature c, string label, int row) =>
        c.Locals.Ints.GetValueOrDefault(SizeLocalPrefix + label.ToUpperInvariant()) > 0 ? Int(w, row, "SizeSpeed") : 0;
}
