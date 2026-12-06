using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What a true dragon looks like at its age (request 410). fork_dragon.2da's optional columns Appearance (an appearance.2da row)
/// and Scale (percent; 100 is as the model is) belong to the row of the dragon's present age (<see cref="ForkDragons"/>). A
/// layer of the age: it is put on while the dragon isn't polymorphed or in a form (ForkForms) that has an appearance of its own,
/// is put back when that ends or a script or an item overwrites the appearance, and the look before it (the one the player chose
/// or the blueprint had) comes back when the age has none. Size is not touched (the Size column's, set by the racial script).
/// The look before is kept in the creature int <see cref="WasLocal"/> (+1) while the age's is on; nothing else is saved.
/// </summary>
public sealed class ForkDragonLook : IWorldSystem
{
    public const string WasLocal = "OW_DRAGON_LOOK_WAS";
    const int ScaleAll = 10;     // OBJECT_VISUAL_TRANSFORM_SCALE
    const float Interval = 1f;

    readonly World _w;
    float _timer;
    /// <summary>The age row and whether it was polymorphed, last time the scale was set: only a change of either sets it again.</summary>
    readonly Dictionary<uint, (int Row, bool Away)> _seen = new();

    public ForkDragonLook(World w) => _w = w;
    public int Order => 104;

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0) return;
        _timer = Interval;
        if (_w.Resources.TwoDA(ForkDragons.Table).RowCount == 0) return;
        foreach (var area in _w.Areas.ToArray())
            foreach (var o in area.Objects.ToArray())
                if (o is Creature c && !c.IsDead) Refresh(c);
    }

    /// <summary>Puts the look of the age on the dragon, or takes it off (what a step does for each creature).</summary>
    public void Refresh(Creature c)
    {
        var (row, away) = ForkDragons.LookRow(_w, c);
        if (row < 0 && !c.Locals.Ints.ContainsKey(WasLocal) && !_seen.ContainsKey(c.Id)) return;
        var t = _w.Resources.TwoDA(ForkDragons.Table);
        bool hasLook = row >= 0 && !t.IsEmpty(row, "Appearance") && t.GetInt(row, "Appearance", -1) >= 0;
        int want = hasLook ? t.GetInt(row, "Appearance", -1) : -1;
        bool changed = false;
        if (!away)
        {
            if (want >= 0)
            {
                if (!c.Locals.Ints.ContainsKey(WasLocal)) c.Locals.Ints[WasLocal] = c.AppearanceType + 1;
                if (c.AppearanceType != want) { c.AppearanceType = want; changed = true; }
            }
            else if (c.Locals.Ints.Remove(WasLocal, out int was))
            {
                if (c.AppearanceType != was - 1) { c.AppearanceType = was - 1; changed = true; }
            }
        }
        if (changed) _w.MarkChanged(c);

        if (away) { if (_seen.TryGetValue(c.Id, out var s)) _seen[c.Id] = (s.Row, true); return; }
        if (_seen.TryGetValue(c.Id, out var before) && before == (row, false)) return;
        bool had = _seen.TryGetValue(c.Id, out var prev) && prev.Row >= 0 && !t.IsEmpty(prev.Row, "Scale");
        _seen[c.Id] = (row, false);
        if (row >= 0 && t.GetInt(row, "Scale", 0) is > 0 and var percent) Scale(c, percent / 100f);
        else if (had) Scale(c, 1f);
        if (row < 0) _seen.Remove(c.Id);
    }

    /// <summary>Sets the creature's scale as SetObjectVisualTransform does.</summary>
    void Scale(Creature c, float value)
    {
        c.VisualTransforms ??= new();
        float old = c.VisualTransforms.TryGetValue((0, ScaleAll), out var was) ? was.ValueAt(_w.Time) : WorldObjects.VisualTransform.Default(ScaleAll);
        if (old == value) return;
        c.VisualTransforms[(0, ScaleAll)] = new() { From = old, To = value, PauseWithGame = true, StartTime = _w.Time };
        _w.Output?.Notify("visual-transform", c, new { transform = ScaleAll, scope = 0, from = old, value, lerp = 0, duration = 0f, pauseWithGame = true, behavior = 0, repeats = 0 });
    }
}
