using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 455 (4), the psion's tabletop "Shapechange": the creature takes the looks and size of another creature (an appearance row, or a creature
/// blueprint's) and keeps everything else: its own scores, hit points, gear, powers and spells, so it goes on manifesting (unlike a polymorph). It ends on
/// <see cref="End"/>, when the seconds given run out, or at a rest. A form of <see cref="ForkForms"/> comes off first; fork_form's own forms use the same saved looks, so one
/// change never stacks on another. <paramref name="maxHd"/> (the manifester's level, 0 = no limit) refuses a blueprint with more hit dice than that.
/// fork_plantforms.2da (Appearance, Name, MaxHD): the smaller forms animate plants may take; the art line fills it, <see cref="PlantForms"/> reads it and a
/// plant form asked for by <see cref="Take"/> through <paramref name="plantsOnly"/> must be one of its rows (and not past its MaxHD).
/// </summary>
public static class ForkShapechange
{
    public const string Table = "fork_plantforms", Local = "OW_SHAPECHANGE", UntilLocal = "OW_SHAPECHANGE_UNTIL";
    public enum Result { Done = 0, Classic = 1, NoSuchForm = 2, TooBig = 3, NotAllowed = 4, InForm = 5, AlreadyIn = 6 }

    public static bool Is(Creature c) => c.Locals.Ints.ContainsKey(Local);

    /// <summary>The plant forms (appearance row, name, hit dice limit) the table gives.</summary>
    public static List<(int Appearance, string Name, int MaxHd)> PlantForms(World w)
    {
        var t = w.Resources.TwoDA(Table);
        var list = new List<(int, string, int)>();
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Appearance", -1) is >= 0 and var a) list.Add((a, t.Get(r, "Name"), t.GetInt(r, "MaxHD", 0)));
        return list;
    }

    /// <summary>Takes the looks of appearance row <paramref name="appearance"/> or, when <paramref name="resref"/> names one, of that creature blueprint.</summary>
    public static Result Take(World w, Creature c, int appearance, string resref, int maxHd = 0, double seconds = 0, bool plantsOnly = false)
    {
        if (!ForkClassRules.Pnp(w)) return Result.Classic;
        if (ForkForms.Current(c).Length > 0) return Result.InForm;
        int hd = 0;
        if (resref.Length > 0)
        {
            if (w.Resources.ReadGff(resref, OpenWinter.Aurora.Resources.ResType.Utc) is not { } utc) return Result.NoSuchForm;
            appearance = (int)utc.GetInt("Appearance_Type");
            foreach (var k in utc.GetList("ClassList")) hd += (int)k.GetInt("ClassLevel");
        }
        if (appearance < 0) return Result.NoSuchForm;
        if (maxHd > 0 && hd > maxHd) return Result.TooBig;
        if (plantsOnly)
        {
            var row = PlantForms(w).FirstOrDefault(p => p.Appearance == appearance);
            if (row.Name == null) return Result.NotAllowed;
            if (row.MaxHd > 0 && maxHd > 0 && hd > Math.Min(row.MaxHd, maxHd)) return Result.TooBig;
        }
        if (c.Locals.Ints.GetValueOrDefault(Local) == appearance + 1) return Result.AlreadyIn;
        if (Is(c)) End(w, c);
        c.Locals.Ints[ForkForms.AppearanceWasLocal] = c.AppearanceType + 1;
        c.Locals.Ints[ForkForms.SizeWasLocal] = c.Size + 1;
        c.AppearanceType = appearance;
        c.Size = CreatureRules.AppearanceSize(w, appearance) + c.SizeShift;
        c.Locals.Ints[Local] = appearance + 1;
        if (seconds > 0)
        {
            float until = (float)(w.GameTime + seconds);
            c.Locals.Floats[UntilLocal] = until;
            w.After(seconds, () => { if (c.Locals.Floats.GetValueOrDefault(UntilLocal) == until) End(w, c); });
        }
        w.MarkChanged(c);
        return Result.Done;
    }

    /// <summary>Puts the creature's own looks and size back. False when it had taken none.</summary>
    public static bool End(World w, Creature c)
    {
        if (!Is(c)) return false;
        if (c.Locals.Ints.TryGetValue(ForkForms.AppearanceWasLocal, out int app)) { c.AppearanceType = app - 1; c.Locals.Ints.Remove(ForkForms.AppearanceWasLocal); }
        if (c.Locals.Ints.TryGetValue(ForkForms.SizeWasLocal, out int size)) { c.Size = size - 1; c.Locals.Ints.Remove(ForkForms.SizeWasLocal); }
        c.Locals.Ints.Remove(Local); c.Locals.Floats.Remove(UntilLocal);
        w.MarkChanged(c);
        return true;
    }
}
