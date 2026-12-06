using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;

namespace OpenWinter.Game.Rules
{

/// <summary>What the oracle answered.</summary>
public enum OracleAnswer { Yes, YesBut, No, NoAnd }

/// <summary>An oracle roll: the answer, the d100 and the number it was held to, the likelihood asked at, and a twist word (index into the twist table, -1 for none).</summary>
public sealed record OracleResult(OracleAnswer Answer, int Roll, int Target, int Likelihood, int Twist, string TwistWord)
{
    /// <summary>The answer as plain English, for a model's tool result.</summary>
    public string English => Answer switch { OracleAnswer.Yes => "yes", OracleAnswer.YesBut => "yes, but at a cost", OracleAnswer.No => "no", _ => "no, and it gets worse" };
}

/// <summary>
/// Request 496 (<c>world.Oracle</c>): the things a storyteller should not decide on its own (is there a guard behind the door, will the merchant
/// lower the price) are rolled by the engine: <see cref="Ask"/> with a likelihood, a d100 against it, and the answer yes, no, yes but at a cost
/// or no and it gets worse. A double (11, 22 … 99) also draws a twist word. The roll and its answer, never the question, are shown to the players
/// who are there. The tables are the engine's own, written for this game.
/// <para><b>fork_oracle.2da</b> (Label Yes Costly Worse; the row is the likelihood, 0 the least likely): a d100 of Yes or less is a yes, and the
/// top Costly of those rolls a yes with a cost; the rest a no, and the highest Worse of the whole die a no that gets worse. Without the file the
/// engine's nine rows count. <b>fork_oracle_twist.2da</b> (Word, optional Zh): the twist words, drawn by row.</para>
/// </summary>
public sealed class Oracle
{
    public const string Table = "fork_oracle", TwistTable = "fork_oracle_twist";

    const string BuiltInText = """
        2DA V2.0

             Label            Yes  Costly  Worse
        0    Impossible       5    1       10
        1    VeryUnlikely     15   4       15
        2    Unlikely         30   8       15
        3    SomewhatUnlikely 40   10      15
        4    EvenOdds         50   12      15
        5    SomewhatLikely   60   15      15
        6    Likely           70   15      15
        7    VeryLikely       85   15      10
        8    NearlyCertain    95   10      5
        """;
    static readonly TwoDA BuiltIn = TwoDA.Parse(Encoding.ASCII.GetBytes(BuiltInText));

    static readonly (string En, string Zh)[] BuiltInTwists =
    {
        ("Betrayal", "背叛"), ("Reinforcements", "援兵"), ("Sudden weather", "天气突变"), ("A hidden way", "暗道"), ("An unexpected ally", "意外的盟友"),
        ("A lie uncovered", "谎言被揭穿"), ("A rumour", "传闻"), ("An old debt", "旧债"), ("Disaster", "灾祸"), ("A windfall", "意外之财"),
        ("Pursuit", "追兵"), ("A secret", "秘密"), ("An omen", "预兆"), ("A rival", "对手"), ("Sickness", "疾病"),
        ("Theft", "失窃"), ("An old acquaintance", "旧识"), ("A trap", "陷阱"), ("Mercy", "宽恕"), ("A delay", "耽搁"),
    };

    readonly World _world;
    public Oracle(World world) => _world = world;

    TwoDA Rows() => _world.Resources.TwoDA(Table) is { RowCount: > 0 } t ? t : BuiltIn;

    /// <summary>How many likelihoods there are (0 to this minus 1).</summary>
    public int Likelihoods => Rows().RowCount;

    /// <summary>The label of a likelihood, for a prompt.</summary>
    public string Label(int likelihood) { var t = Rows(); return t.Get(Math.Clamp(likelihood, 0, t.RowCount - 1), "Label"); }

    /// <summary>
    /// Roll the oracle. <paramref name="near"/>: the players in its area see the roll (all players when null); <paramref name="show"/> false rolls in
    /// secret. The dice are the combat dice, so a test can script them.
    /// </summary>
    public OracleResult Ask(int likelihood, Creature? near = null, bool show = true)
    {
        var t = Rows();
        int level = Math.Clamp(likelihood, 0, t.RowCount - 1);
        int yes = Math.Clamp(t.GetInt(level, "Yes", 50), 0, 100), costly = Math.Clamp(t.GetInt(level, "Costly", 0), 0, yes), worse = Math.Clamp(t.GetInt(level, "Worse", 0), 0, 100 - yes);
        var dice = _world.System<Combat.CombatSystem>().Dice;
        int roll = dice.Roll(100);
        var answer = roll <= yes ? (roll > yes - costly ? OracleAnswer.YesBut : OracleAnswer.Yes) : (roll > 100 - worse ? OracleAnswer.NoAnd : OracleAnswer.No);
        int twist = -1; string word = "", zh = "";
        if (roll < 100 && roll % 11 == 0)
        {
            var words = _world.Resources.TwoDA(TwistTable);
            if (words.RowCount > 0)
            {
                twist = dice.Roll(words.RowCount) - 1;
                word = words.Get(twist, "Word");
                zh = Array.IndexOf(words.Columns, "Zh") >= 0 ? words.Get(twist, "Zh") : "";
            }
            else
            {
                twist = dice.Roll(BuiltInTwists.Length) - 1;
                (word, zh) = BuiltInTwists[twist];
            }
        }
        var result = new OracleResult(answer, roll, yes, level, twist, word);
        if (show) Show(result, zh.Length > 0 ? zh : word, near);
        return result;
    }

    void Show(OracleResult r, string twist, Creature? near)
    {
        string text = $"【神谕】掷骰 {r.Roll}（≤{r.Target}为是）：" + r.Answer switch
        {
            OracleAnswer.Yes => "是", OracleAnswer.YesBut => "是，但有代价", OracleAnswer.No => "否", _ => "否，而且更糟",
        } + (r.Twist >= 0 ? "　转折：" + twist : "");
        foreach (var pc in FamiliarPossession.Players(_world))
            if (near?.Area == null || pc.Area == near.Area) _world.Output?.SendMessage(pc, text);
    }
}
}

namespace OpenWinter.Game
{
public sealed partial class World
{
    /// <summary>Request 496: the oracle for server-side systems.</summary>
    public Rules.Oracle Oracle => _oracle ??= new Rules.Oracle(this);
    Rules.Oracle? _oracle;
}
}
