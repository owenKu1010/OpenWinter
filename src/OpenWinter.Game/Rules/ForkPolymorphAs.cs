using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 642 item 3 (XPH Metamorphosis), tabletop rules: a polymorph into a creature blueprint instead of a polymorph.2da row.
/// It is an EffectPolymorph like any other (cancel, dispel, rest, save; gear is put away), whose form is read from the
/// blueprint: Strength, Dexterity, Constitution, natural armour, appearance and size, racial type, sound set and creature
/// weapons (with what is on them). The creature keeps its mind, hit points and, with OW_PolymorphKeepsPowers, its casting.
/// Refused: more hit dice than the limit given; a construct, elemental, outsider or undead form unless that is the
/// creature's own type; an incorporeal appearance. Changing heals 1 hit point a character level (as a night's rest).
/// </summary>
public static class ForkPolymorphAs
{
    public const string Mark = "OW_POLY_AS|";
    public const int Done = 0, Classic = 1, NoSuchForm = 2, TooBig = 3, NotAllowed = 4;
    static readonly int[] OwnTypeOnly = { 10, 16, 20, 24 };   // construct, elemental, outsider, undead

    static GffStruct? Blueprint(World w, string resref) =>
        resref.Length is > 0 and <= 16 ? w.Resources.ReadGff(resref.ToLowerInvariant(), ResType.Utc) : null;

    public static int Check(World w, Creature c, string resref, int maxHd)
    {
        if (!ForkClassRules.Pnp(w)) return Classic;
        if (Blueprint(w, resref) is not { } utc) return NoSuchForm;
        int hd = 0;
        foreach (var k in utc.GetList("ClassList")) hd += (int)k.GetInt("ClassLevel");
        if (maxHd > 0 && hd > maxHd) return TooBig;
        int race = (int)utc.GetInt("Race");
        int own = c.PolymorphForm?.OldRace ?? c.Race;
        if (OwnTypeOnly.Contains(race) && race != own) return NotAllowed;
        int appearance = (int)utc.GetInt("Appearance_Type");
        var looks = w.Resources.TwoDA("appearance");
        return looks.ColumnIndex("ForkIncorporeal") >= 0 && looks.GetInt(appearance, "ForkIncorporeal", 0) != 0 ? NotAllowed : Done;
    }

    /// <summary>The blueprint as a one-row polymorph table, or null when there is no such creature.</summary>
    public static TwoDA? Row(World w, string resref)
    {
        if (Blueprint(w, resref) is not { } utc) return null;
        var slots = new Dictionary<int, string>();
        foreach (var entry in utc.GetList("Equip_ItemList"))
            if (entry.GetString("EquippedRes") is { Length: > 0 } item) slots[(int)entry.StructType] = item;
        string Slot(int slot) => slots.TryGetValue(slot, out var item) ? item : "****";
        long N(string field) => utc.GetInt(field);
        var text = "2DA V2.0\r\n\r\n   STR DEX CON NATURALACBONUS CreatureWeapon1 CreatureWeapon2 CreatureWeapon3 AppearanceType SoundSet RacialType\r\n"
            + $"0  {N("Str")} {N("Dex")} {N("Con")} {N("NaturalAC")} {Slot(EquipSlot.CreatureLeft)} {Slot(EquipSlot.CreatureRight)} {Slot(EquipSlot.CreatureBite)} "
            + $"{N("Appearance_Type")} {(utc.Has("SoundSetFile") && N("SoundSetFile") != 0xFFFF ? N("SoundSetFile").ToString() : "****")} {N("Race")}\r\n";
        return TwoDA.Parse(Encoding.ASCII.GetBytes(text));
    }

    /// <summary>Takes the blueprint's form for <paramref name="seconds"/> (0: until removed).</summary>
    public static int Take(World w, Creature c, string resref, int maxHd, float seconds)
    {
        int why = Check(w, c, resref, maxHd);
        if (why != Done) return why;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_POLYMORPH"], SubType = k.Magical, Creator = c.Id, SpellId = -1 };
        e.Ints[0] = -1;
        e.Strings[3] = Mark + resref.ToLowerInvariant();
        var effects = w.System<EffectSystem>();
        var before = c.PolymorphForm;
        effects.Apply(e, seconds > 0 ? k.Temporary : k.Permanent, c, Math.Max(0, seconds));
        if (c.PolymorphForm == null || c.PolymorphForm == before) return NotAllowed;   // something refused the polymorph
        if (!c.IsDead && c.CurrentHitPoints < c.MaxHitPoints)
            c.CurrentHitPoints = Math.Min(c.MaxHitPoints, c.CurrentHitPoints + c.TotalLevel);
        return Done;
    }
}
