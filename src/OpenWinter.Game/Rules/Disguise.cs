using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The Disguise skill's changed looks (a fork addition, tabletop rules). A creature takes on the appearance of another humanoid
/// of about its size (part-based models, size within one step): the model, body parts, colours, gender, phenotype, tail and
/// wings. The look it had is kept in creature locals (OW_DISG_*), so a saved game that is loaded again can still undo it, and
/// the check that made it is OW_DISG_CHECK for scripts to read against a Spot roll. Using the skill again on itself, or on the
/// creature it is already copying, takes the disguise off.
/// </summary>
public static class Disguise
{
    public const string OnLocal = "OW_DISG_ON", CheckLocal = "OW_DISG_CHECK", ModelLocal = "OW_DISG_MODEL";
    const string App = "OW_DISG_APP", Gender = "OW_DISG_GENDER", Pheno = "OW_DISG_PHENO", Tail = "OW_DISG_TAIL", Wings = "OW_DISG_WINGS",
        Body = "OW_DISG_BODY", Colors = "OW_DISG_COLORS";

    public static bool IsDisguised(Creature c) => c.Locals.Ints.GetValueOrDefault(OnLocal) != 0;

    static bool PartBased(World w, int appearance) =>
        w.Resources.TwoDA("appearance").Get(appearance, "MODELTYPE").Equals("P", StringComparison.OrdinalIgnoreCase);

    /// <summary>A humanoid look: a part-based model, or a whole model of a playable race (0-6), goblinoid, orc or reptilian humanoid.</summary>
    static bool Humanoid(World w, int appearance, int race) => PartBased(w, appearance) || race is <= 6 or 12 or 14 or 15;

    /// <summary>Whether <paramref name="c"/> may look like <paramref name="model"/>; the reason, in Chinese, when it may not.</summary>
    public static bool CanImitate(World w, Creature c, Creature model, out string why)
    {
        why = "";
        if (model == c || model.IsDead) { why = "There is nothing to imitate."; return false; }
        if (!Humanoid(w, IsDisguised(c) ? c.Locals.Ints[App] : c.AppearanceType, c.Race) || !Humanoid(w, model.AppearanceType, model.Race))
        { why = "Only a humanoid creature can be imitated."; return false; }
        int mine = CreatureRules.AppearanceSize(w, IsDisguised(c) ? c.Locals.Ints[App] : c.AppearanceType);
        if (Math.Abs(CreatureRules.AppearanceSize(w, model.AppearanceType) - mine) > 1) { why = "The size difference is too great to pass for it."; return false; }
        return true;
    }

    static string Join<T>(IEnumerable<T> v) => string.Join(",", v);

    /// <summary>Takes the model's looks (keeping the creature's own to put back).</summary>
    public static void Put(World w, Creature c, Creature model, int check)
    {
        var ints = c.Locals.Ints;
        if (!IsDisguised(c))
        {
            ints[App] = c.AppearanceType; ints[Gender] = c.Gender; ints[Pheno] = c.Phenotype; ints[Tail] = c.Tail; ints[Wings] = c.Wings;
            c.Locals.Strings[Body] = Join(c.BodyParts); c.Locals.Strings[Colors] = Join(c.Colors);
            foreach (var k in new[] { App, Gender, Pheno, Tail, Wings }) c.Locals.Touch(k);
            c.Locals.Touch(Body); c.Locals.Touch(Colors);
        }
        c.AppearanceType = model.AppearanceType;
        c.Size = CreatureRules.AppearanceSize(w, c.AppearanceType) + c.SizeShift;
        c.Gender = model.Gender; c.Phenotype = model.Phenotype; c.Tail = model.Tail; c.Wings = model.Wings;
        Array.Copy(model.BodyParts, c.BodyParts, Math.Min(model.BodyParts.Length, c.BodyParts.Length));
        Array.Copy(model.Colors, c.Colors, Math.Min(model.Colors.Length, c.Colors.Length));
        ints[OnLocal] = 1; ints[CheckLocal] = check; ints[ModelLocal] = (int)model.Id;
        c.Locals.Touch(OnLocal); c.Locals.Touch(CheckLocal); c.Locals.Touch(ModelLocal);
        w.MarkChanged(c);
    }

    /// <summary>Puts the creature's own looks back.</summary>
    public static void Remove(World w, Creature c)
    {
        if (!IsDisguised(c)) return;
        var ints = c.Locals.Ints;
        c.AppearanceType = ints[App];
        c.Size = CreatureRules.AppearanceSize(w, c.AppearanceType) + c.SizeShift;
        c.Gender = (byte)ints[Gender]; c.Phenotype = (byte)ints[Pheno]; c.Tail = ints[Tail]; c.Wings = ints[Wings];
        if (c.Locals.Strings.TryGetValue(Body, out var body))
        {
            var parts = body.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(ushort.Parse).ToArray();
            Array.Copy(parts, c.BodyParts, Math.Min(parts.Length, c.BodyParts.Length));
        }
        if (c.Locals.Strings.TryGetValue(Colors, out var colours))
        {
            var cols = colours.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(byte.Parse).ToArray();
            Array.Copy(cols, c.Colors, Math.Min(cols.Length, c.Colors.Length));
        }
        foreach (var k in new[] { OnLocal, CheckLocal, ModelLocal, App, Gender, Pheno, Tail, Wings }) { ints.Remove(k); c.Locals.Touch(k); }
        foreach (var k in new[] { Body, Colors }) { c.Locals.Strings.Remove(k); c.Locals.Touch(k); }
        w.MarkChanged(c);
    }
}
