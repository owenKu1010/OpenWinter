using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Scripting;

/// <summary>
/// Amounts the engine adds to creatures' locals while a script runs (what PRC's scripts read a spell's bonuses from). Of nested
/// scripts only the innermost one's amount counts; what the module itself keeps in the local stays. A command the script
/// delays, assigns or queues (<see cref="Capture"/>) runs with the same amounts.
/// </summary>
public sealed class ShownLocals
{
    readonly Dictionary<(uint Creature, string Local), int> _shown = new();

    /// <summary>The amounts in force now; null when there are none.</summary>
    public IReadOnlyList<(uint Creature, string Local, int Amount)>? Capture() =>
        _shown.Count == 0 ? null : _shown.Select(s => (s.Key.Creature, s.Key.Local, s.Value)).ToList();

    /// <summary>Shows an amount instead of the one in force, until disposed.</summary>
    public IDisposable Show(Creature c, string local, int amount) => new Scope(_shown, c, local, amount);

    /// <summary>Shows captured amounts again.</summary>
    public IDisposable? Show(World w, IReadOnlyList<(uint Creature, string Local, int Amount)>? captured) =>
        captured == null ? null : new All(captured.Where(s => w.Get(s.Creature) is Creature).Select(s => Show((Creature)w.Get(s.Creature)!, s.Local, s.Amount)).ToList());

    sealed class All(List<IDisposable> scopes) : IDisposable
    {
        public void Dispose() { for (int i = scopes.Count - 1; i >= 0; i--) scopes[i].Dispose(); }
    }

    sealed class Scope : IDisposable
    {
        readonly Dictionary<(uint, string), int> _shown; readonly (uint, string) _key; readonly int _before; IDisposable? _local;
        public Scope(Dictionary<(uint, string), int> shown, Creature c, string local, int amount)
        {
            (_shown, _key, _before) = (shown, (c.Id, local), shown.GetValueOrDefault((c.Id, local)));
            if (amount == _before) return;
            _local = CreatureRules.AddToLocal(c, local, amount - _before);
            Keep(amount);
        }
        void Keep(int amount) { if (amount != 0) _shown[_key] = amount; else _shown.Remove(_key); }
        public void Dispose()
        {
            if (_local == null) return;
            _local.Dispose();
            _local = null;
            Keep(_before);
        }
    }
}
