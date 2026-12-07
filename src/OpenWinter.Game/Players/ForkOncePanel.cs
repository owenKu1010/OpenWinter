using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Players;

/// <summary>Request 747: the status row that declares a kept bonus (guidance) for the next roll, or takes the declaration back.</summary>
public sealed class ForkOncePanel : IWorldSystem
{
    public const string Act = "once-declare";

    readonly World _world;
    bool _added;

    public ForkOncePanel(World world) { _world = world; }

    public int Order => 103;

    public void Step(float dt)
    {
        if (_added) return;
        _added = true;
        var status = _world.System<ForkStatus>();
        status.Add(Rows);
        status.OnAction(Act, (pc, _, _) =>
        {
            ForkOnceEffect.DeclareBonus(_world, pc, !ForkOnceEffect.Declarable(_world, pc).Declared);
            status.Soon(pc);
        });
    }

    public static IEnumerable<StatusRow> Rows(World w, Creature pc)
    {
        var (count, best, declared) = ForkOnceEffect.Declarable(w, pc);
        if (count == 0) return [];
        return [new StatusRow
        {
            Id = "once/declare", Kind = StatusKind.Action, Icon = "once", Act = Act,
            Title = declared ? "+{0} will be used on your next roll" : "Use +{0} on your next roll", TitleArgs = [best.ToString()],
            Detail = [declared ? "Click again to keep it for later." : "Declare it before the roll it should count for."],
        }];
    }
}
