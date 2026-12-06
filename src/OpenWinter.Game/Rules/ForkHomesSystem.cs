namespace OpenWinter.Game.Rules;

/// <summary>
/// The upkeep of player homes, on the world clock. <see cref="ForkHomes.Sweep"/> sends out whoever stands in a home that
/// is not theirs and closes the copies nobody is in, saving a home first when its owner can no longer be asked; only a
/// tick can run it when no player action would.
/// <para>
/// It is a system rather than a timer so that it runs in single player and on the server without a script asking for
/// it, and it is late in the order so the sweep sees where things ended up this step rather than where they were going.
/// </para>
/// </summary>
public sealed class ForkHomesSystem : IWorldSystem
{
    /// <summary>
    /// How often the sweep runs: soon enough that a home is closed not long after its owner leaves, seldom enough that
    /// stepping in and out does not cost a save every few frames. A home the owner walked out of is closed by
    /// <see cref="ForkHomes.Leave"/> at once; this pass is for the ones nobody announced.
    /// </summary>
    public const float Interval = 20f;

    readonly World _world;
    float _since;
    int _sweeps;

    /// <summary>Every this many sweeps the homes somebody is standing in are written out too (a minute at 20 s).</summary>
    public const int SaveEvery = 3;

    public ForkHomesSystem(World world) => _world = world;

    /// <summary>After the systems that move creatures and place objects, before persistence writes at the end.</summary>
    public int Order => 900;

    public void Step(float dt)
    {
        _since += dt;
        if (_since < Interval) return;
        _since = 0;
        _sweeps++;
        ForkHomes.Sweep(_world, _sweeps % SaveEvery == 0);
    }
}
