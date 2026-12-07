using System.Numerics;
using System.Text.Json.Nodes;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Scripting;

/// <summary>An effect (EffectX constructors produce these; ApplyEffectToObject consumes them).</summary>
public sealed partial class Effect
{
    public int Type;
    public int SubType;
    public int DurationType;
    public float Duration;
    public uint Creator = GameObject.InvalidId;
    public int SpellId = -1;
    /// <summary>The energy type Energy Substitution gives the damage, when a delayed command of the spell made the effect (0: none).</summary>
    public int SwapEnergy;
    /// <summary>The spell cast that made it, when that cast changes what it does (null: none known).</summary>
    internal Spells.SpellSystem.ImpactCtx? Cast;
    /// <summary>Made by a script of an area of effect.</summary>
    internal bool OfArea;
    public int CasterLevel;
    public string Tag = "";
    public int[] Ints = new int[8];
    public float[] Floats = new float[4];
    public string[] Strings = new string[4] { "", "", "", "" };
    public uint[] Objects = new uint[4] { GameObject.InvalidId, GameObject.InvalidId, GameObject.InvalidId, GameObject.InvalidId };
    public Vector3[] Vectors = new Vector3[2];
    public bool IgnoreImmunity;
    public bool IsLinked => Linked.Count > 0;
    public readonly List<Effect> Linked = new();
    /// <summary>Game time (seconds) the effect expires, for temporary effects.</summary>
    public double ExpiresAt;
    public long UniqueId;

    public Effect Clone()
    {
        var e = (Effect)MemberwiseClone();
        e.Ints = (int[])Ints.Clone();
        e.Floats = (float[])Floats.Clone();
        e.Strings = (string[])Strings.Clone();
        e.Objects = (uint[])Objects.Clone();
        e.Vectors = (Vector3[])Vectors.Clone();
        return e;
    }
}

/// <summary>A script event (EventUserDefined, EventSpellCastAt, ...).</summary>
public sealed class ScriptEvent
{
    public int Type;
    public int UserDefinedNumber;
    public uint Caster = GameObject.InvalidId;
    public int SpellId;
    public bool Harmful;
    public uint Target = GameObject.InvalidId;
    public Vector3 Position;
    public Location Location = Location.Invalid;
}

public sealed class Talent
{
    public int Type;
    public int Id;
    public int Category;
    /// <summary>A potion talent's item and cast-spell property (GetCreatureTalent* found it in the inventory).</summary>
    public uint Item = GameObject.InvalidId;
    public ItemProperty? Property;
    /// <summary>Metamagic of the memorised slot a spell talent came from.</summary>
    public int Meta;
    public bool Valid => Type >= 0;
}

public sealed class ItemProperty
{
    /// <summary>A script variable's starting value, never set: two of them are equal (<see cref="ScriptHost.EngineEquals"/>).</summary>
    internal bool Unset;
    public int Type = -1;
    public int SubType;
    public int CostTable;
    public int CostTableValue;
    public int Param1;
    public int Param1Value;
    public int DurationType;
    public float Duration;
    public double ExpiresAt;
    public int ChanceToAppear = 100;
    public bool Useable = true;
    public int UsesPerDay = 255;
    public string Tag = "";
    public uint Creator = GameObject.InvalidId;
    /// <summary>The spell that made the property (NWNX_ItemProperty), or -1.</summary>
    public int SpellId = -1;
    /// <summary>
    /// What overcomes a damage reduction property by the book (<see cref="Rules.ReductionBypass.Parse"/>), set by a script
    /// (NWNX OpenWinter.ReductionBypass); empty goes by its power. Saved as the property's OW_Bypass.
    /// </summary>
    public string Bypass = "";
    public const string BypassField = "OW_Bypass";
    /// <summary>The caster level of the spell that made it (0: not known), who cast it by name, and which cast (ForkCasts; 0: none).</summary>
    public int CasterLevel;
    public string CreatorName = "";
    public int CastId;
    /// <summary>Stored on an item (loaded with it or added by AddItemProperty), not just a script's value.</summary>
    public bool OnItem;
    /// <summary>
    /// Identity kept by copies: a property added to an item shares it with the script's variable, so
    /// RemoveItemProperty works with either, but not with an equal property built separately.
    /// </summary>
    public long Id = System.Threading.Interlocked.Increment(ref _nextId);
    static long _nextId;
    public bool Valid => Type >= 0;

    public ItemProperty Clone() => (ItemProperty)MemberwiseClone();
}

/// <summary>A prepared SQL statement handle (sqlquery).</summary>
public sealed class SqlQuery
{
    public object? Statement;
    public string Error = "";
    /// <summary>The object whose database it reads (SqlPrepareQueryObject), and what was bound to @varname: see ForkCheat.CastsLeft.</summary>
    public Objects.GameObject? Owner;
    public string VarName = "";
    /// <summary>The SQL text and database name, for error messages.</summary>
    public string Sql = "", Db = "(unknown db)";
    /// <summary>Stepped since it was prepared or reset (binding is then refused).</summary>
    public bool Executed;
    /// <summary>The last step returned no row: further steps return false until a reset.</summary>
    public bool Done;
}

/// <summary>Constraint solver handle (cassowary). Minimal for now.</summary>
public sealed class Cassowary
{
    public readonly Dictionary<string, float> Values = new();
}

/// <summary>json values wrap System.Text.Json nodes; null node is JSON null.</summary>
public sealed class JsonValue
{
    public JsonNode? Node;
    public string Error = "";
    public JsonValue(JsonNode? node) { Node = node; }
    public static JsonValue Null => new(null);
}
