using System.Globalization;
using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>How a box of a sheet is filled in.</summary>
public enum SheetKind
{
    /// <summary>A whole number of the field's type.</summary>
    Number,
    /// <summary>A number with a fraction.</summary>
    Real,
    /// <summary>A byte that is 0 or 1: a tick.</summary>
    Flag,
    /// <summary>A text in the module's encoding.</summary>
    Text,
    /// <summary>A localized string, shown and typed as one text.</summary>
    Name,
    /// <summary>A resource name.</summary>
    ResRef,
    /// <summary>A row of one of the game's tables, chosen by name.</summary>
    Choice,
    /// <summary>A colour kept as 0x00BBGGRR, shown and typed as #RRGGBB.</summary>
    Colour,
    /// <summary>
    /// A model number of a body or armour part, kept in a byte. Enhanced Edition keeps numbers
    /// above 255 in a word field of the same name with "x" before it, the byte holding 255.
    /// </summary>
    Part,
}

/// <summary>
/// One box of a creature's or an item's sheet: the field it stands for, as the public
/// descriptions of the creature and item formats give it. Label and tip are English.
/// </summary>
/// <param name="Table">For a <see cref="SheetKind.Choice"/>: the 2DA whose rows are chosen from.</param>
/// <param name="NameColumn">The column of that table with the talk-table number of a row's name.</param>
public sealed record SheetField(string Field, uint Type, SheetKind Kind, string Label, string Tip, string Table = "", string NameColumn = "Name");

/// <summary>Reads and changes the boxes of a sheet.</summary>
public static class SheetEdit
{
    /// <summary>What a box shows for the field: a number, "1" or "0" for a tick, or the text. What the file leaves out shows as 0 or as no text.</summary>
    public static string Shown(GffStruct node, SheetField f, Func<byte[], string> decode, Func<GffLocString, string> name) =>
        f.Kind == SheetKind.Part && node.Find(Wide(f))?.Value is uint wide ? wide.ToString(CultureInfo.InvariantCulture) : node.Find(f.Field)?.Value switch
    {
        null => f.Kind is SheetKind.Text or SheetKind.Name or SheetKind.ResRef ? "" : f.Kind == SheetKind.Colour ? "#000000" : "0",
        uint v when f.Kind == SheetKind.Colour => ColourText(v),
        GffLocString loc => name(loc),
        byte[] raw => f.Type == GffType.ResRef ? Encoding.Latin1.GetString(raw) : decode(raw),
        uint v when f.Type == GffType.Float => BitConverter.UInt32BitsToSingle(v).ToString("0.###", CultureInfo.InvariantCulture),
        uint v when f.Type == GffType.Short => unchecked((short)v).ToString(CultureInfo.InvariantCulture),
        uint v when f.Type == GffType.Char => unchecked((sbyte)v).ToString(CultureInfo.InvariantCulture),
        uint v when f.Type == GffType.Int => unchecked((int)v).ToString(CultureInfo.InvariantCulture),
        uint v => v.ToString(CultureInfo.InvariantCulture),
        _ => "",
    };

    /// <summary>The Enhanced Edition's wide field of a part number.</summary>
    public static string Wide(SheetField f) => "x" + f.Field;

    /// <summary>The highest part number: what the wide field holds.</summary>
    public const int MaxPart = ushort.MaxValue;

    /// <summary>A colour of the game (0x00BBGGRR) as #RRGGBB.</summary>
    public static string ColourText(uint bgr) => "#" + (bgr & 0xFF).ToString("X2", CultureInfo.InvariantCulture) + ((bgr >> 8) & 0xFF).ToString("X2", CultureInfo.InvariantCulture) + ((bgr >> 16) & 0xFF).ToString("X2", CultureInfo.InvariantCulture);

    /// <summary>#RRGGBB (the # may be left out) as the game keeps a colour; null when it is no colour.</summary>
    public static uint? ColourValue(string typed)
    {
        string t = typed.Trim().TrimStart('#');
        if (t.Length != 6 || !uint.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb)) return null;
        return ((rgb >> 16) & 0xFF) | (rgb & 0xFF00) | ((rgb & 0xFF) << 16);
    }

    /// <summary>
    /// The change that puts what was typed into the field, or null when the box still shows
    /// what it showed (<paramref name="was"/>). A name typed over a talk-table name takes its
    /// place. Throws <see cref="FieldEditException"/> when the text does not fit the field,
    /// <see cref="EncoderFallbackException"/> when the encoding cannot hold it.
    /// </summary>
    /// <param name="language">The language a name is written in when the field has no text yet.</param>
    public static IEditCommand? Change(GffStruct node, SheetField f, string typed, string was, TextKind encoding, Func<byte[], string> decode, uint language, string label)
    {
        if (typed == was) return null;
        var field = node.Find(f.Field);
        if (f.Kind == SheetKind.Colour)
        {
            uint bgr = ColourValue(typed) ?? throw new FieldEditException("{0} is no colour: type it as #RRGGBB.", typed);
            return field?.Value is uint had && had == bgr ? null : new SetFieldCommand(node, f.Field, GffType.Dword, bgr, label);
        }
        if (f.Kind == SheetKind.Part)
        {
            if (!int.TryParse(typed.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int part) || part < 0 || part > MaxPart)
                throw new FieldEditException("{0} is no part number: type a whole number from 0 to 65535.", typed);
            var wide = node.Find(Wide(f));
            var parts = new List<IEditCommand>();
            uint small = (uint)Math.Min(part, 255);
            if (field?.Value is not uint hadSmall || hadSmall != small || field.Type != GffType.Byte) parts.Add(new SetFieldCommand(node, f.Field, GffType.Byte, small, label));
            if ((part > 255 || wide != null) && (wide?.Value is not uint hadWide || hadWide != (uint)part || wide.Type != GffType.Word))
                parts.Add(new SetFieldCommand(node, Wide(f), GffType.Word, (uint)part, label));
            return parts.Count switch { 0 => null, 1 => parts[0], _ => new CompositeCommand(label, parts) };
        }
        if (f.Kind == SheetKind.Name)
        {
            var loc = field?.Value as GffLocString ?? new GffLocString();
            var basis = loc.StrRef != 0xFFFFFFFF ? FieldEdit.WithStrRef(loc, "-1")! : loc;
            var to = FieldEdit.WithText(basis, basis.Texts.Count > 0 ? FieldEdit.FirstLanguage(basis) : language, typed, encoding, decode)
                ?? (ReferenceEquals(basis, loc) && field != null ? null : basis);
            return to == null ? null : new SetFieldCommand(node, f.Field, GffType.LocString, to, label);
        }
        var probe = field != null && field.Type == f.Type ? field
            : new GffField { Type = f.Type, Value = f.Type is GffType.String or GffType.ResRef ? Array.Empty<byte>() : 0u };
        var value = FieldEdit.Parse(probe, typed, encoding, decode);
        return value == null && ReferenceEquals(probe, field) ? null : new SetFieldCommand(node, f.Field, f.Type, value ?? probe.Value, label);
    }
}

/// <summary>
/// A creature's sheet: its boxes, and its classes, feats and skill ranks. The fields are the
/// same in a creature blueprint (.utc) and in a creature placed in an area.
/// </summary>
public static class CreatureEdit
{
    public const string Classes = "ClassList", Feats = "FeatList", Skills = "SkillList";

    public static bool IsCreature(GffStruct node) => node.Find(Classes) != null && node.Find("Str") != null;

    static SheetField N(string field, uint type, string label, string tip) => new(field, type, SheetKind.Number, label, tip);
    static SheetField Tick(string field, string label, string tip) => new(field, GffType.Byte, SheetKind.Flag, label, tip);
    static SheetField P(string field, string label, string tip) => new(field, GffType.Byte, SheetKind.Part, label, tip);

    public static readonly SheetField[] Fields =
    [
        new("FirstName", GffType.LocString, SheetKind.Name, "First name", "The name the creature shows."),
        new("LastName", GffType.LocString, SheetKind.Name, "Last name", "Shown after the first name."),
        new("Tag", GffType.String, SheetKind.Text, "Tag", "The name scripts find the creature by."),
        new("Race", GffType.Byte, SheetKind.Choice, "Race", "The creature's kind, of racialtypes.2da.", "racialtypes"),
        new("Gender", GffType.Byte, SheetKind.Choice, "Sex", "Of gender.2da.", "gender"),
        new("Appearance_Type", GffType.Word, SheetKind.Choice, "Appearance", "The body the creature is drawn with, of appearance.2da.", "appearance", "STRING_REF"),
        N("FactionID", GffType.Word, "Faction", "The number of the creature's faction in the module's list of factions."),
        new("Conversation", GffType.ResRef, SheetKind.ResRef, "Conversation", "The conversation the creature speaks when talked to."),
        N("Str", GffType.Byte, "Strength", "The score before what the race adds."),
        N("Dex", GffType.Byte, "Dexterity", "The score before what the race adds."),
        N("Con", GffType.Byte, "Constitution", "The score before what the race adds."),
        N("Int", GffType.Byte, "Intelligence", "The score before what the race adds."),
        N("Wis", GffType.Byte, "Wisdom", "The score before what the race adds."),
        N("Cha", GffType.Byte, "Charisma", "The score before what the race adds."),
        N("HitPoints", GffType.Short, "Hit points (rolled)", "What the creature's levels gave it, before Constitution."),
        N("MaxHitPoints", GffType.Short, "Hit points (most)", "The most hit points the creature has."),
        N("CurrentHitPoints", GffType.Short, "Hit points (now)", "The hit points the creature starts with."),
        N("NaturalAC", GffType.Byte, "Natural armour", "Added to the creature's armour class."),
        N("fortbonus", GffType.Short, "Fortitude bonus", "Added to the creature's Fortitude saves."),
        N("refbonus", GffType.Short, "Reflex bonus", "Added to the creature's Reflex saves."),
        N("willbonus", GffType.Short, "Will bonus", "Added to the creature's Will saves."),
        N("GoodEvil", GffType.Byte, "Good (0 to 100)", "0 is evil, 50 neutral, 100 good."),
        N("LawfulChaotic", GffType.Byte, "Lawful (0 to 100)", "0 is chaotic, 50 neutral, 100 lawful."),
        new("ChallengeRating", GffType.Float, SheetKind.Real, "Challenge rating", "How hard the creature is to beat; encounters reckon with it."),
        Tick("Plot", "Plot", "The creature cannot be harmed."),
        Tick("IsImmortal", "Immortal", "The creature can be hurt but does not go below one hit point."),
        Tick("NoPermDeath", "Body stays", "The creature's body does not fade when it dies."),
        Tick("Disarmable", "Can be disarmed", "The creature's weapon can be struck from its hand."),
        Tick("Lootable", "Leaves a body to loot", "What the creature carried can be taken from its body."),
        // the look
        new("Phenotype", GffType.Int, SheetKind.Choice, "Build", "Normal or large, of phenotype.2da.", "phenotype"),
        new("PortraitId", GffType.Word, SheetKind.Choice, "Portrait", "The picture of the creature, of portraits.2da.", "portraits", "BaseResRef"),
        new("SoundSetFile", GffType.Word, SheetKind.Choice, "Sound set", "The voice the creature speaks and shouts with, of soundset.2da.", "soundset", "STRREF"),
        new("Tail_New", GffType.Dword, SheetKind.Choice, "Tail", "Of tailmodel.2da; row 0 is none.", "tailmodel", "LABEL"),
        new("Wings_New", GffType.Dword, SheetKind.Choice, "Wings", "Of wingmodel.2da; row 0 is none.", "wingmodel", "LABEL"),
        new("BodyBag", GffType.Byte, SheetKind.Choice, "Remains", "What is left to loot when the body is gone, of bodybag.2da.", "bodybag"),
        N("Color_Skin", GffType.Byte, "Skin colour", "A place in the skin colour palette."),
        N("Color_Hair", GffType.Byte, "Hair colour", "A place in the hair colour palette."),
        N("Color_Tattoo1", GffType.Byte, "Tattoo colour 1", "A place in the tattoo colour palette."),
        N("Color_Tattoo2", GffType.Byte, "Tattoo colour 2", "A place in the tattoo colour palette."),
        P("Appearance_Head", "Head", "The head model, for a body drawn in parts."),
        P("BodyPart_Neck", "Neck", "The model of the part, for a body drawn in parts."),
        P("BodyPart_Torso", "Chest", "The model of the part, for a body drawn in parts."),
        P("BodyPart_Belt", "Belt", "The model of the part, for a body drawn in parts."),
        P("BodyPart_Pelvis", "Pelvis", "The model of the part, for a body drawn in parts."),
        P("BodyPart_LShoul", "Left shoulder", "The model of the part, for a body drawn in parts."),
        P("BodyPart_RShoul", "Right shoulder", "The model of the part, for a body drawn in parts."),
        P("BodyPart_LBicep", "Left bicep", "The model of the part, for a body drawn in parts."),
        P("BodyPart_RBicep", "Right bicep", "The model of the part, for a body drawn in parts."),
        P("BodyPart_LFArm", "Left forearm", "The model of the part, for a body drawn in parts."),
        P("BodyPart_RFArm", "Right forearm", "The model of the part, for a body drawn in parts."),
        P("BodyPart_LHand", "Left hand", "The model of the part, for a body drawn in parts."),
        P("BodyPart_RHand", "Right hand", "The model of the part, for a body drawn in parts."),
        P("BodyPart_LThigh", "Left thigh", "The model of the part, for a body drawn in parts."),
        P("BodyPart_RThigh", "Right thigh", "The model of the part, for a body drawn in parts."),
        P("BodyPart_LShin", "Left shin", "The model of the part, for a body drawn in parts."),
        P("BodyPart_RShin", "Right shin", "The model of the part, for a body drawn in parts."),
        P("BodyPart_LFoot", "Left foot", "The model of the part, for a body drawn in parts."),
        P("BodyPart_RFoot", "Right foot", "The model of the part, for a body drawn in parts."),
        // the scripts the game runs on the creature's events
        S("ScriptSpawn", "On spawn"), S("ScriptHeartbeat", "On heartbeat"), S("ScriptOnNotice", "On perception"),
        S("ScriptDialogue", "On conversation"), S("ScriptAttacked", "On physically attacked"), S("ScriptDamaged", "On damaged"),
        S("ScriptSpellAt", "On spell cast at"), S("ScriptDisturbed", "On disturbed"), S("ScriptEndRound", "On end of combat round"),
        S("ScriptOnBlocked", "On blocked"), S("ScriptRested", "On rested"), S("ScriptDeath", "On death"), S("ScriptUserDefine", "On user defined"),
    ];

    static SheetField S(string field, string label) => new(field, GffType.ResRef, SheetKind.ResRef, label, "The script the game runs on this event.");

    public static List<GffStruct> ClassesOf(GffStruct creature) => creature.GetList(Classes);
    public static List<GffStruct> FeatsOf(GffStruct creature) => creature.GetList(Feats);
    public static int ClassOf(GffStruct entry) => unchecked((int)entry.GetUInt("Class"));
    public static int LevelOf(GffStruct entry) => unchecked((short)entry.GetUInt("ClassLevel"));
    public static int FeatOf(GffStruct entry) => (int)entry.GetUInt("Feat");

    /// <summary>Gives the creature levels of a class it has none of; null when it has the class, or the level is below 1.</summary>
    public static IEditCommand? AddClass(GffStruct creature, int cls, int level, string label)
    {
        var list = ClassesOf(creature);
        if (cls < 0 || level < 1 || level > short.MaxValue || list.Any(c => ClassOf(c) == cls)) return null;
        var entry = new GffStruct { Id = 2 };
        entry.Set("Class", GffType.Int, unchecked((uint)cls));
        entry.Set("ClassLevel", GffType.Short, (uint)level);
        return new InsertStructCommand(creature, Classes, list.Count, entry, label);
    }

    /// <summary>Another number of levels in a class; null when it has that many, there is no such entry, or the level is below 1.</summary>
    public static IEditCommand? SetLevel(GffStruct creature, int index, int level, string label)
    {
        var list = ClassesOf(creature);
        if (index < 0 || index >= list.Count || level < 1 || level > short.MaxValue || LevelOf(list[index]) == level) return null;
        return new SetFieldCommand(list[index], "ClassLevel", GffType.Short, (uint)level, label);
    }

    /// <summary>Takes a class away; null when there is no such entry or it is the creature's only class.</summary>
    public static IEditCommand? RemoveClass(GffStruct creature, int index, string label)
    {
        var list = ClassesOf(creature);
        return index < 0 || index >= list.Count || list.Count == 1 ? null : new RemoveStructCommand(creature, Classes, list[index], label);
    }

    /// <summary>Gives the creature a feat; null when it has it.</summary>
    public static IEditCommand? AddFeat(GffStruct creature, int feat, string label)
    {
        var list = FeatsOf(creature);
        if (feat < 0 || feat > ushort.MaxValue || list.Any(f => FeatOf(f) == feat)) return null;
        var entry = new GffStruct { Id = 1 };
        entry.Set("Feat", GffType.Word, (uint)feat);
        return new InsertStructCommand(creature, Feats, list.Count, entry, label);
    }

    /// <summary>Takes a feat away; null when there is no such entry.</summary>
    public static IEditCommand? RemoveFeat(GffStruct creature, int index, string label)
    {
        var list = FeatsOf(creature);
        return index < 0 || index >= list.Count ? null : new RemoveStructCommand(creature, Feats, list[index], label);
    }

    /// <summary>The ranks in a skill: the entry of the skill list at the skill's row of skills.2da.</summary>
    public static int Rank(GffStruct creature, int skill)
    {
        var list = creature.GetList(Skills);
        return skill >= 0 && skill < list.Count ? (int)list[skill].GetUInt("Rank") : 0;
    }

    /// <summary>
    /// Other ranks in a skill; null when it has them or they are not 0 to 255. A list that is
    /// too short for the skill gets entries of no ranks up to it.
    /// </summary>
    public static IEditCommand? SetRank(GffStruct creature, int skill, int rank, string label)
    {
        if (skill < 0 || skill > 2000 || rank < 0 || rank > 255 || Rank(creature, skill) == rank) return null;
        var list = creature.GetList(Skills);
        if (skill < list.Count) return new SetFieldCommand(list[skill], "Rank", GffType.Byte, (uint)rank, label);
        var parts = new List<IEditCommand>();
        for (int i = list.Count; i <= skill; i++)
        {
            var entry = new GffStruct { Id = 0 };
            entry.Set("Rank", GffType.Byte, i == skill ? (uint)rank : 0u);
            parts.Add(new InsertStructCommand(creature, Skills, i, entry, label));
        }
        return new CompositeCommand(label, parts);
    }
}

/// <summary>
/// An item's sheet: its boxes and its properties. The fields are the same in an item
/// blueprint (.uti), in an item lying in an area and in one a creature or a container holds.
/// </summary>
public static class ItemEdit
{
    public const string Properties = "PropertiesList";

    public static bool IsItem(GffStruct node) => node.Find("BaseItem") != null && (node.Find(Properties) != null || node.Find("StackSize") != null);

    public static readonly SheetField[] Fields =
    [
        new("LocalizedName", GffType.LocString, SheetKind.Name, "Name", "The name the item shows."),
        new("Tag", GffType.String, SheetKind.Text, "Tag", "The name scripts find the item by."),
        new("BaseItem", GffType.Int, SheetKind.Choice, "Kind", "What the item is, of baseitems.2da: its shape, the slot it goes in, its damage.", "baseitems"),
        new("StackSize", GffType.Word, SheetKind.Number, "Stack", "How many of the item lie in one stack."),
        new("Charges", GffType.Byte, SheetKind.Number, "Charges", "The uses left of the properties that cost charges."),
        new("Cost", GffType.Dword, SheetKind.Number, "Cost", "The item's price as the game last reckoned it."),
        new("AddCost", GffType.Dword, SheetKind.Number, "Added cost", "Gold added to the price the game reckons."),
        new("Identified", GffType.Byte, SheetKind.Flag, "Identified", "The item shows its properties without being identified first."),
        new("Plot", GffType.Byte, SheetKind.Flag, "Plot", "The item cannot be sold or destroyed."),
        new("Stolen", GffType.Byte, SheetKind.Flag, "Stolen", "Stores that do not take stolen goods refuse it."),
        new("Cursed", GffType.Byte, SheetKind.Flag, "Cursed", "The item cannot be dropped or given away."),
    ];

    /// <summary>The parts armour puts on the body in place of its own, per BioWare's item format.</summary>
    public static readonly SheetField[] ArmorFields =
    [
        new("ArmorPart_Neck", GffType.Byte, SheetKind.Part, "Neck", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_Torso", GffType.Byte, SheetKind.Part, "Chest", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_Belt", GffType.Byte, SheetKind.Part, "Belt", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_Pelvis", GffType.Byte, SheetKind.Part, "Pelvis", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_LShoul", GffType.Byte, SheetKind.Part, "Left shoulder", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_RShoul", GffType.Byte, SheetKind.Part, "Right shoulder", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_LBicep", GffType.Byte, SheetKind.Part, "Left bicep", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_RBicep", GffType.Byte, SheetKind.Part, "Right bicep", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_LFArm", GffType.Byte, SheetKind.Part, "Left forearm", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_RFArm", GffType.Byte, SheetKind.Part, "Right forearm", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_LHand", GffType.Byte, SheetKind.Part, "Left hand", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_RHand", GffType.Byte, SheetKind.Part, "Right hand", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_LThigh", GffType.Byte, SheetKind.Part, "Left thigh", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_RThigh", GffType.Byte, SheetKind.Part, "Right thigh", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_LShin", GffType.Byte, SheetKind.Part, "Left shin", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_RShin", GffType.Byte, SheetKind.Part, "Right shin", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_LFoot", GffType.Byte, SheetKind.Part, "Left foot", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_RFoot", GffType.Byte, SheetKind.Part, "Right foot", "The armour's model of the part; 0 leaves the body's own showing."),
        new("ArmorPart_Robe", GffType.Byte, SheetKind.Part, "Robe", "A robe drawn over the whole body, hiding the parts it covers; 0 for none."),
    ];

    public static readonly SheetField[] ColorFields =
    [
        new("Cloth1Color", GffType.Byte, SheetKind.Number, "Cloth colour 1", "A place in the palette of that material, for the parts of the item made of it."),
        new("Cloth2Color", GffType.Byte, SheetKind.Number, "Cloth colour 2", "A place in the palette of that material, for the parts of the item made of it."),
        new("Leather1Color", GffType.Byte, SheetKind.Number, "Leather colour 1", "A place in the palette of that material, for the parts of the item made of it."),
        new("Leather2Color", GffType.Byte, SheetKind.Number, "Leather colour 2", "A place in the palette of that material, for the parts of the item made of it."),
        new("Metal1Color", GffType.Byte, SheetKind.Number, "Metal colour 1", "A place in the palette of that material, for the parts of the item made of it."),
        new("Metal2Color", GffType.Byte, SheetKind.Number, "Metal colour 2", "A place in the palette of that material, for the parts of the item made of it."),
    ];

    public static readonly SheetField[] ModelFields =
    [
        new("ModelPart1", GffType.Byte, SheetKind.Part, "Model part 1", "A model of the item; weapons are made of three, other items of one."),
        new("ModelPart2", GffType.Byte, SheetKind.Part, "Model part 2", "A model of the item; weapons are made of three, other items of one."),
        new("ModelPart3", GffType.Byte, SheetKind.Part, "Model part 3", "A model of the item; weapons are made of three, other items of one."),
    ];

    /// <summary>The sheet's boxes for an item: the common ones, then its armour parts or models and its colours where it has them.</summary>
    public static SheetField[] FieldsOf(GffStruct item) =>
    [
        .. Fields,
        .. item.Find("ArmorPart_Torso") != null ? ArmorFields : item.Find("ModelPart1") != null ? ModelFields : [],
        .. item.Find("Cloth1Color") != null ? ColorFields : [],
    ];

    public static List<GffStruct> PropertiesOf(GffStruct item) => item.GetList(Properties);

    /// <summary>What a property is: rows of itempropdef.2da, of its subtype table, and of its cost and parameter tables.</summary>
    /// <param name="CostTable">The row of iprp_costtable.2da the property's values come from.</param>
    /// <param name="Param">The row of iprp_paramtable.2da, or 255 for none.</param>
    public readonly record struct Property(int Type, int Subtype, int CostTable, int CostValue, int Param, int ParamValue);

    public static Property Read(GffStruct entry) => new(
        (int)entry.GetUInt("PropertyName"), (int)entry.GetUInt("Subtype"), (int)entry.GetUInt("CostTable"), (int)entry.GetUInt("CostValue"),
        (int)entry.GetUInt("Param1", 255), (int)entry.GetUInt("Param1Value"));

    /// <summary>An entry of the property list.</summary>
    public static GffStruct Entry(Property p)
    {
        var entry = new GffStruct { Id = 0 };
        entry.Set("PropertyName", GffType.Word, (uint)p.Type);
        entry.Set("Subtype", GffType.Word, (uint)p.Subtype);
        entry.Set("CostTable", GffType.Byte, (uint)p.CostTable);
        entry.Set("CostValue", GffType.Word, (uint)p.CostValue);
        entry.Set("Param1", GffType.Byte, (uint)p.Param);
        entry.Set("Param1Value", GffType.Byte, (uint)p.ParamValue);
        entry.Set("ChanceAppear", GffType.Byte, 100u);
        return entry;
    }

    /// <summary>Puts a property at the end of the list; null when a number does not fit its field or the item has the same property already.</summary>
    public static IEditCommand? Add(GffStruct item, Property p, string label)
    {
        if (p.Type is < 0 or > ushort.MaxValue || p.Subtype is < 0 or > ushort.MaxValue || p.CostTable is < 0 or > 255 || p.CostValue is < 0 or > ushort.MaxValue
            || p.Param is < 0 or > 255 || p.ParamValue is < 0 or > 255) return null;
        var list = PropertiesOf(item);
        return list.Any(e => Read(e) == p) ? null : new InsertStructCommand(item, Properties, list.Count, Entry(p), label);
    }

    /// <summary>Takes a property out of the list; null when there is no such entry.</summary>
    public static IEditCommand? Remove(GffStruct item, int index, string label)
    {
        var list = PropertiesOf(item);
        return index < 0 || index >= list.Count ? null : new RemoveStructCommand(item, Properties, list[index], label);
    }
}

/// <summary>
/// A door's sheet and a placeable's: their boxes. The fields are the same in a blueprint
/// (.utd, .utp) and in a door or placeable set in an area.
/// </summary>
public static class FixtureEdit
{
    public static bool IsDoor(GffStruct node) => node.Find("LinkedToFlags") != null && node.Find("Lockable") != null;
    public static bool IsPlaceable(GffStruct node) => node.Find("Useable") != null && node.Find("Static") != null;

    static SheetField N(string field, uint type, string label, string tip) => new(field, type, SheetKind.Number, label, tip);
    static SheetField Tick(string field, string label, string tip) => new(field, GffType.Byte, SheetKind.Flag, label, tip);

    static SheetField[] Shared(string what) =>
    [
        N("Faction", GffType.Dword, "Faction", "The number of its faction in the module's list of factions."),
        new("Conversation", GffType.ResRef, SheetKind.ResRef, "Conversation", "The conversation it speaks when used."),
        N("HP", GffType.Short, "Hit points (most)", "The most hit points it has."),
        N("CurrentHP", GffType.Short, "Hit points (now)", "The hit points it starts with."),
        N("Hardness", GffType.Byte, "Hardness", "Taken off every blow that strikes it."),
        N("Fort", GffType.Byte, "Fortitude save", "Its Fortitude save."),
        N("Ref", GffType.Byte, "Reflex save", "Its Reflex save."),
        N("Will", GffType.Byte, "Will save", "Its Will save."),
        new("KeyName", GffType.String, SheetKind.Text, "Key tag", "The tag of the item that opens it."),
        N("OpenLockDC", GffType.Byte, "Unlock DC", "How hard the lock is to pick."),
        N("CloseLockDC", GffType.Byte, "Lock DC", "How hard it is to lock again."),
        new("TrapType", GffType.Byte, SheetKind.Choice, "Trap", "The trap it carries when trapped, of traps.2da.", "traps", "TrapName"),
        N("TrapDetectDC", GffType.Byte, "Trap detect DC", "How hard the trap is to find."),
        N("DisarmDC", GffType.Byte, "Trap disarm DC", "How hard the trap is to disarm."),
        Tick("Plot", "Plot", "It cannot be harmed or destroyed."),
        Tick("Locked", "Locked", "It starts locked."),
        Tick("Lockable", "Can be locked", "It can be locked again once open."),
        Tick("KeyRequired", "Needs its key", "Only the key opens it; the lock cannot be picked."),
        Tick("AutoRemoveKey", "Uses up the key", "The key is taken away when it opens the lock."),
        Tick("TrapFlag", "Trapped", "It carries the trap chosen above."),
        Tick("TrapDetectable", "Trap can be found", "The trap can be found by searching."),
        Tick("TrapDisarmable", "Trap can be disarmed", "The trap can be disarmed."),
        Tick("TrapOneShot", "Trap fires once", "The trap is gone after it goes off."),
    ];

    public static readonly SheetField[] DoorFields =
    [
        new("LocName", GffType.LocString, SheetKind.Name, "Name", "The name the door shows."),
        new("Tag", GffType.String, SheetKind.Text, "Tag", "The name scripts and other doors find the door by."),
        new("Appearance", GffType.Dword, SheetKind.Choice, "Appearance", "The door a tileset gives, of doortypes.2da; 0 for a door of the kind below.", "doortypes", "StringRefGame"),
        new("GenericType", GffType.Byte, SheetKind.Choice, "Generic door", "The door that stands free of a tileset, of genericdoors.2da.", "genericdoors"),
        new("LinkedTo", GffType.String, SheetKind.Text, "Leads to (tag)", "The tag of the door or waypoint this door takes one to."),
        N("LinkedToFlags", GffType.Byte, "Leads to (kind)", "0 nowhere, 1 a door, 2 a waypoint."),
        .. Shared("door"),
    ];

    public static readonly SheetField[] PlaceableFields =
    [
        new("LocName", GffType.LocString, SheetKind.Name, "Name", "The name the placeable shows."),
        new("Tag", GffType.String, SheetKind.Text, "Tag", "The name scripts find the placeable by."),
        new("Appearance", GffType.Dword, SheetKind.Choice, "Appearance", "What the placeable looks like, of placeables.2da.", "placeables", "StrRef"),
        .. Shared("placeable"),
        Tick("Static", "Static", "Part of the scenery: it cannot be used, harmed or reached by scripts."),
        Tick("Useable", "Usable", "It can be clicked on."),
        Tick("HasInventory", "Holds items", "It opens as a container."),
    ];
}

/// <summary>
/// What a creature wears and carries, and what a placeable holds. A blueprint names each
/// item by its blueprint (EquippedRes, InventoryRes); a creature or placeable set in an area
/// holds each item whole. A worn item's struct id is its slot.
/// </summary>
public static class HoldEdit
{
    public const string Worn = "Equip_ItemList", Carried = "ItemList", WornRes = "EquippedRes", CarriedRes = "InventoryRes";

    /// <summary>The slots a creature wears things in, by the bit that is the struct id.</summary>
    public static readonly (uint Slot, string Name)[] Slots =
    [
        (0x1, "Head"), (0x2, "Body"), (0x4, "Feet"), (0x8, "Arms"), (0x10, "Right hand"), (0x20, "Left hand"),
        (0x40, "Cloak"), (0x80, "Left ring"), (0x100, "Right ring"), (0x200, "Neck"), (0x400, "Belt"),
        (0x800, "Arrows"), (0x1000, "Bullets"), (0x2000, "Bolts"),
        (0x4000, "Creature weapon (left)"), (0x8000, "Creature weapon (right)"), (0x10000, "Creature weapon (bite)"), (0x20000, "Creature hide"),
    ];

    public static string SlotName(uint slot) => Slots.FirstOrDefault(s => s.Slot == slot).Name ?? "";

    public static List<GffStruct> WornOf(GffStruct creature) => creature.GetList(Worn);
    public static List<GffStruct> CarriedOf(GffStruct holder) => holder.GetList(Carried);

    /// <summary>
    /// True when the holder names its items by blueprint: a blueprint does. One that holds
    /// nothing yet is taken for what <paramref name="placed"/> says.
    /// </summary>
    public static bool ByBlueprint(GffStruct holder, bool placed)
    {
        foreach (var e in WornOf(holder)) return e.Find(WornRes) != null;
        foreach (var e in CarriedOf(holder)) return e.Find(CarriedRes) != null;
        return !placed;
    }

    /// <summary>The blueprint an entry is or came from; empty when it names none.</summary>
    public static byte[] ResRefOf(GffStruct entry) => entry.GetRaw(WornRes) ?? entry.GetRaw(CarriedRes) ?? entry.GetRaw("TemplateResRef") ?? [];

    /// <summary>An entry for a blueprint: the item's blueprint by name.</summary>
    public static GffStruct Named(byte[] resRef, bool worn)
    {
        var e = new GffStruct();
        e.Set(worn ? WornRes : CarriedRes, GffType.ResRef, resRef);
        return e;
    }

    /// <summary>
    /// Puts an item in a slot, in place of what is there. The list stays in the order of
    /// the slots. Null when there is no such slot.
    /// </summary>
    public static IEditCommand? Wear(GffStruct creature, uint slot, GffStruct entry, string label)
    {
        if (SlotName(slot).Length == 0) return null;
        entry.Id = slot;
        var worn = WornOf(creature);
        var parts = new List<IEditCommand>();
        int at = worn.FindIndex(e => e.Id == slot);
        if (at >= 0) parts.Add(new RemoveStructCommand(creature, Worn, worn[at], label));
        else
        {
            at = worn.FindIndex(e => e.Id > slot);
            if (at < 0) at = worn.Count;
        }
        parts.Add(new InsertStructCommand(creature, Worn, at, entry, label));
        return parts.Count == 1 ? parts[0] : new CompositeCommand(label, parts);
    }

    /// <summary>Empties a slot; null when it is empty.</summary>
    public static IEditCommand? TakeOff(GffStruct creature, uint slot, string label) =>
        WornOf(creature).FirstOrDefault(e => e.Id == slot) is { } e ? new RemoveStructCommand(creature, Worn, e, label) : null;

    /// <summary>
    /// Puts an item after the others carried or held, with its place in the grid (ten to a
    /// row). <paramref name="dropped"/>, for a creature, marks whether it is left behind
    /// when the creature dies; null leaves the mark out, as a placeable does.
    /// </summary>
    public static IEditCommand Add(GffStruct holder, GffStruct entry, bool? dropped, string label)
    {
        int count = CarriedOf(holder).Count;
        entry.Id = (uint)count;
        entry.Set("Repos_PosX", GffType.Word, (uint)(count % 10));
        entry.Set("Repos_Posy", GffType.Word, (uint)(count / 10));
        if (dropped is { } d) entry.Set("Dropable", GffType.Byte, d ? 1u : 0u);
        var insert = new InsertStructCommand(holder, Carried, count, entry, label);
        // A placeable given items opens as a container, or the items could never be taken.
        if (FixtureEdit.IsPlaceable(holder) && holder.GetUInt("HasInventory") == 0)
            return new CompositeCommand(label, [insert, new SetFieldCommand(holder, "HasInventory", GffType.Byte, 1u, label)]);
        return insert;
    }

    /// <summary>Takes a carried or held item away; null when there is no such entry.</summary>
    public static IEditCommand? Remove(GffStruct holder, int index, string label)
    {
        var list = CarriedOf(holder);
        return index < 0 || index >= list.Count ? null : new RemoveStructCommand(holder, Carried, list[index], label);
    }

    /// <summary>Marks a carried item as left behind at death, or not; null when it is so already or there is no such entry.</summary>
    public static IEditCommand? SetDropped(GffStruct holder, int index, bool on, string label)
    {
        var list = CarriedOf(holder);
        if (index < 0 || index >= list.Count || list[index].Find("Dropable") != null && (list[index].GetUInt("Dropable") != 0) == on) return null;
        return new SetFieldCommand(list[index], "Dropable", GffType.Byte, on ? 1u : 0u, label);
    }
}

/// <summary>
/// The sheets of the module (module.ifo) and of an area (its .are, and the music and sounds
/// its .git keeps in AreaProperties), as the public descriptions of the IFO, ARE and GIT
/// formats give them.
/// </summary>
public static class PlaceEdit
{
    public const string Sound = "AreaProperties";

    public static bool IsModule(GffStruct node) => node.Find("Mod_Entry_Area") != null;
    public static bool IsArea(GffStruct node) => node.Find("Tile_List") != null && node.Find("Tileset") != null;

    /// <summary>The struct of an area's .git that keeps its music and sounds; null when the file has none.</summary>
    public static GffStruct? SoundOf(GffStruct git) => git.Find(Sound)?.Value as GffStruct;

    static SheetField N(string field, uint type, string label, string tip) => new(field, type, SheetKind.Number, label, tip);
    static SheetField R(string field, string label, string tip) => new(field, GffType.Float, SheetKind.Real, label, tip);
    static SheetField S(string field, string label, string tip) => new(field, GffType.ResRef, SheetKind.ResRef, label, tip);
    static SheetField Tick(string field, string label, string tip) => new(field, GffType.Byte, SheetKind.Flag, label, tip);

    static SheetField C(string field, string label, string tip) => new(field, GffType.Dword, SheetKind.Colour, label, tip);

    public static readonly SheetField[] ModuleFields =
    [
        new("Mod_Name", GffType.LocString, SheetKind.Name, "Module name", "The name the module shows when it is chosen."),
        new("Mod_Description", GffType.LocString, SheetKind.Name, "Description", "What the module tells of itself when it is chosen."),
        new("Mod_Tag", GffType.String, SheetKind.Text, "Tag", "The name scripts find the module by."),
        S("Mod_Entry_Area", "Start area", "The area players start in."),
        R("Mod_Entry_X", "Start X", "Where in the start area players stand, east to west, in meters."),
        R("Mod_Entry_Y", "Start Y", "Where in the start area players stand, south to north, in meters."),
        R("Mod_Entry_Z", "Start Z", "How high players stand at the start, in meters."),
        R("Mod_Entry_Dir_X", "Start facing X", "The way players face at the start: east part."),
        R("Mod_Entry_Dir_Y", "Start facing Y", "The way players face at the start: north part."),
        S("Mod_StartMovie", "Opening movie", "The movie played when the module starts."),
        new("Mod_CustomTlk", GffType.String, SheetKind.Text, "Custom talk table", "The talk table (.tlk, without its extension) the module's own texts come from, in the game's tlk folder."),
        N("Mod_XPScale", GffType.Byte, "Experience (%)", "How much of the usual experience is given, from 0 to 200."),
        N("Mod_StartYear", GffType.Dword, "Start year", "The year the game's clock starts in."),
        N("Mod_StartMonth", GffType.Byte, "Start month", "The month the game's clock starts in, 1 to 12."),
        N("Mod_StartDay", GffType.Byte, "Start day", "The day the game's clock starts on, 1 to 28."),
        N("Mod_StartHour", GffType.Byte, "Start hour", "The hour the game's clock starts at, 0 to 23."),
        N("Mod_DawnHour", GffType.Byte, "Dawn hour", "The hour day begins."),
        N("Mod_DuskHour", GffType.Byte, "Dusk hour", "The hour night begins."),
        N("Mod_MinPerHour", GffType.Byte, "Minutes per hour", "How many real minutes one game hour lasts."),
        S("Mod_OnModLoad", "On module load", "The script run when the module is loaded."),
        S("Mod_OnHeartbeat", "On heartbeat", "The script run every six seconds."),
        S("Mod_OnClientEntr", "On player enter", "The script run when a player joins."),
        S("Mod_OnClientLeav", "On player leave", "The script run when a player leaves."),
        S("Mod_OnAcquirItem", "On item acquired", "The script run when someone picks up an item."),
        S("Mod_OnUnAqreItem", "On item lost", "The script run when someone loses an item."),
        S("Mod_OnActvtItem", "On item activated", "The script run when an item's unique power is used."),
        S("Mod_OnPlrEqItm", "On item equipped", "The script run when a player equips an item."),
        S("Mod_OnPlrUnEqItm", "On item unequipped", "The script run when a player takes off an item."),
        S("Mod_OnPlrDeath", "On player death", "The script run when a player dies."),
        S("Mod_OnPlrDying", "On player dying", "The script run when a player falls below 1 hit point."),
        S("Mod_OnSpawnBtnDn", "On respawn", "The script run when a dead player chooses to respawn."),
        S("Mod_OnPlrRest", "On player rest", "The script run when a player rests."),
        S("Mod_OnPlrLvlUp", "On level up", "The script run when a player gains a level."),
        S("Mod_OnUsrDefined", "On user event", "The script run on an event a script signals."),
    ];

    public static readonly SheetField[] AreaFields =
    [
        new("Name", GffType.LocString, SheetKind.Name, "Area name", "The name the area shows."),
        new("Tag", GffType.String, SheetKind.Text, "Tag", "The name scripts find the area by."),
        N("Flags", GffType.Dword, "Kind (bits)", "Add up: 1 indoors, 2 underground, 4 natural."),
        new("LightingScheme", GffType.Byte, SheetKind.Choice, "Lighting", "The lighting it starts with, of environment.2da.", "environment", "StrRef"),
        new("SkyBox", GffType.Byte, SheetKind.Choice, "Sky", "The sky over the area, of skyboxes.2da.", "skyboxes", "String_Ref"),
        new("LoadScreenID", GffType.Word, SheetKind.Choice, "Loading screen", "The picture shown while the area loads, of loadscreens.2da.", "loadscreens", "StrRef"),
        N("ChanceRain", GffType.Int, "Rain (%)", "The chance of rain."),
        N("ChanceSnow", GffType.Int, "Snow (%)", "The chance of snow."),
        N("ChanceLightning", GffType.Int, "Lightning (%)", "The chance of lightning."),
        N("WindPower", GffType.Int, "Wind", "0 none, 1 weak, 2 strong."),
        N("SunFogAmount", GffType.Byte, "Day fog", "How thick the fog is by day, 0 to 15."),
        C("SunAmbientColor", "Day ambient light", "The light that falls everywhere by day, as #RRGGBB."),
        C("SunDiffuseColor", "Day sunlight", "The light of the sun, as #RRGGBB."),
        C("SunFogColor", "Day fog colour", "The colour of the fog by day, as #RRGGBB."),
        C("MoonAmbientColor", "Night ambient light", "The light that falls everywhere by night, as #RRGGBB."),
        C("MoonDiffuseColor", "Night moonlight", "The light of the moon, as #RRGGBB."),
        C("MoonFogColor", "Night fog colour", "The colour of the fog by night, as #RRGGBB."),
        N("MoonFogAmount", GffType.Byte, "Night fog", "How thick the fog is by night, 0 to 15."),
        N("ShadowOpacity", GffType.Byte, "Shadow strength", "How dark shadows are, 0 to 100."),
        N("ModSpotCheck", GffType.Int, "Spot modifier", "Added to every Spot check in the area."),
        N("ModListenCheck", GffType.Int, "Listen modifier", "Added to every Listen check in the area."),
        N("PlayerVsPlayer", GffType.Byte, "Player fighting", "0 none, 1 party against party, 2 all, 3 as the module sets."),
        S("OnEnter", "On enter", "The script run when someone enters the area."),
        S("OnExit", "On exit", "The script run when someone leaves the area."),
        S("OnHeartbeat", "On heartbeat", "The script run every six seconds."),
        S("OnUserDefined", "On user event", "The script run on an event a script signals."),
        Tick("DayNightCycle", "Day and night", "The light follows the game's clock."),
        Tick("IsNight", "Always night", "Without day and night: it is always night."),
        Tick("NoRest", "No resting", "Players cannot rest here."),
    ];

    /// <summary>The boxes that change the AreaProperties struct of the area's .git, not its .are.</summary>
    public static readonly SheetField[] SoundFields =
    [
        new("MusicDay", GffType.Int, SheetKind.Choice, "Music (day)", "The music by day, of ambientmusic.2da.", "ambientmusic", "Description"),
        new("MusicNight", GffType.Int, SheetKind.Choice, "Music (night)", "The music by night, of ambientmusic.2da.", "ambientmusic", "Description"),
        new("MusicBattle", GffType.Int, SheetKind.Choice, "Music (battle)", "The music in a fight, of ambientmusic.2da.", "ambientmusic", "Description"),
        N("MusicDelay", GffType.Int, "Music pause", "Milliseconds of quiet between pieces."),
        new("AmbientSndDay", GffType.Int, SheetKind.Choice, "Sounds (day)", "The sounds around by day, of ambientsound.2da.", "ambientsound", "Description"),
        new("AmbientSndNight", GffType.Int, SheetKind.Choice, "Sounds (night)", "The sounds around by night, of ambientsound.2da.", "ambientsound", "Description"),
        N("AmbientSndDayVol", GffType.Int, "Sound volume (day)", "How loud, 0 to 127."),
        N("AmbientSndNitVol", GffType.Int, "Sound volume (night)", "How loud, 0 to 127."),
    ];

    public static bool IsSound(SheetField f) => Array.IndexOf(SoundFields, f) >= 0;
}

/// <summary>The sheets of a trigger, a sound and a waypoint, as the public descriptions of their formats give them.</summary>
public static class MarkerEdit
{
    public static bool IsTrigger(GffStruct node) => node.Find("TrapFlag") != null && node.Find("HighlightHeight") != null;
    public static bool IsSound(GffStruct node) => node.Find("Sounds") != null && node.Find("Looping") != null;
    public static bool IsWaypoint(GffStruct node) => node.Find("HasMapNote") != null;

    static SheetField N(string field, uint type, string label, string tip) => new(field, type, SheetKind.Number, label, tip);
    static SheetField R(string field, string label, string tip) => new(field, GffType.Float, SheetKind.Real, label, tip);
    static SheetField S(string field, string label, string tip) => new(field, GffType.ResRef, SheetKind.ResRef, label, tip);
    static SheetField Tick(string field, string label, string tip) => new(field, GffType.Byte, SheetKind.Flag, label, tip);

    public static readonly SheetField[] TriggerFields =
    [
        new("LocalizedName", GffType.LocString, SheetKind.Name, "Name", "The name the trigger shows."),
        new("Tag", GffType.String, SheetKind.Text, "Tag", "The name scripts find the trigger by."),
        N("Type", GffType.Int, "Kind", "0 a plain trigger, 1 an area transition, 2 a trap."),
        new("LinkedTo", GffType.String, SheetKind.Text, "Leads to (tag)", "For a transition: the tag of the door or waypoint it takes one to."),
        N("LinkedToFlags", GffType.Byte, "Leads to (kind)", "0 nowhere, 1 a door, 2 a waypoint."),
        N("Cursor", GffType.Byte, "Cursor", "The pointer shown over it, of cursors.2da; 0 for none."),
        R("HighlightHeight", "Highlight height", "How high its outline is drawn, in metres."),
        N("Faction", GffType.Dword, "Faction", "The number of its faction in the module's list of factions."),
        Tick("TrapFlag", "Trapped", "It is a trap of the kind below."),
        new("TrapType", GffType.Byte, SheetKind.Choice, "Trap", "The trap, of traps.2da.", "traps", "TrapName"),
        Tick("TrapDetectable", "Trap can be found", "The trap can be found by searching."),
        N("TrapDetectDC", GffType.Byte, "Trap detect DC", "How hard the trap is to find."),
        Tick("TrapDisarmable", "Trap can be disarmed", "The trap can be disarmed."),
        N("DisarmDC", GffType.Byte, "Trap disarm DC", "How hard the trap is to disarm."),
        Tick("TrapOneShot", "Trap fires once", "The trap is gone after it goes off."),
        S("ScriptOnEnter", "On enter", "The script run when someone steps in."),
        S("ScriptOnExit", "On exit", "The script run when someone steps out."),
        S("ScriptHeartbeat", "On heartbeat", "The script run every six seconds."),
        S("OnClick", "On click", "The script run when it is clicked."),
        S("OnTrapTriggered", "On trap fired", "The script run when its trap goes off."),
        S("OnDisarm", "On disarm", "The script run when its trap is disarmed."),
        S("ScriptUserDefine", "On user event", "The script run on an event a script signals."),
    ];

    public static readonly SheetField[] SoundFields =
    [
        new("LocName", GffType.LocString, SheetKind.Name, "Name", "The name the sound has in lists."),
        new("Tag", GffType.String, SheetKind.Text, "Tag", "The name scripts find the sound by."),
        Tick("Active", "Plays", "It plays from the start; else a script starts it."),
        Tick("Continuous", "Continuous", "It plays without a break."),
        Tick("Looping", "Looping", "Each sound repeats itself."),
        Tick("Positional", "From its place", "It is heard from where it stands, not everywhere in the area."),
        Tick("Random", "Random order", "Its sounds play in a random order."),
        Tick("RandomPosition", "Random place", "Each sound plays somewhere around it."),
        N("Volume", GffType.Byte, "Volume", "0 to 127."),
        N("VolumeVrtn", GffType.Byte, "Volume varies by", "How much the volume changes from one play to the next."),
        N("Interval", GffType.Dword, "Pause (ms)", "Milliseconds between sounds."),
        N("IntervalVrtn", GffType.Dword, "Pause varies by (ms)", "How much the pause changes from one to the next."),
        R("MinDistance", "Full volume within", "Metres within which it is heard at full volume."),
        R("MaxDistance", "Heard within", "Metres beyond which it is not heard."),
        R("Elevation", "Height", "Metres above the ground it plays from."),
        R("PitchVariation", "Pitch varies by", "How much the pitch changes from one play to the next."),
        N("Priority", GffType.Byte, "Priority", "Which sounds give way when too many play; lower is kept first."),
        N("Times", GffType.Byte, "When", "0 at set hours, 1 by day, 2 by night, 3 always."),
        N("Hours", GffType.Dword, "Hours", "For set hours: one bit for each hour of the day, bit 0 midnight."),
    ];

    public static readonly SheetField[] WaypointFields =
    [
        new("LocalizedName", GffType.LocString, SheetKind.Name, "Name", "The name the waypoint has."),
        new("Tag", GffType.String, SheetKind.Text, "Tag", "The name scripts, doors and transitions find the waypoint by."),
        new("Description", GffType.LocString, SheetKind.Name, "Description", "A note for the module's makers."),
        N("Appearance", GffType.Byte, "Appearance", "How the waypoint is drawn in the editor."),
        new("LinkedTo", GffType.String, SheetKind.Text, "Linked to", "A tag scripts may read."),
        Tick("HasMapNote", "Has map note", "It puts a note on the player's map."),
        Tick("MapNoteEnabled", "Map note shown", "The note is shown from the start."),
        new("MapNote", GffType.LocString, SheetKind.Name, "Map note", "The text of the note on the map."),
    ];
}
