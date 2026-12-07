namespace OpenWinter.Game.Rules;

/// <summary>
/// The eldritch blast of the native invocations, worked out before it is thrown (CAr p.7, p.130–136; CM; DrM): its dice,
/// equivalent spell level and DC with the essence and shape on it, what it deals, who saves against what, and the shape's
/// reach. The essences and shapes are rows of fork_inv_blast.2da (Label Kind Damage Save Effect Amount Rounds Living Mind
/// IgnoreSR Area Feet; optional PerDie VsRace VsEvil Native, request 624: an essence that adds PerDie to each die against creatures of the racial types in VsRace
/// (";" between) or, with VsEvil 1, against evil outsiders; Native 1 says the native blast throws this essence, though it is not one of the built-in ones). Throwing it waits on request 621 (spells handled by C#); this part has no side effects.
/// </summary>
public static class ForkInvocationsBlast
{
    public const string Table = "fork_inv_blast";

    /// <summary>One essence or shape row.</summary>
    public sealed record Part(string Label, ForkInvocations.Kind Kind, string Damage, string Save, string Effect, string Amount,
        int Rounds, bool Living, bool Mind, bool IgnoreSR, string Area, int Feet, int PerDie = 0, string VsRace = "", bool VsEvil = false, bool Native = false, bool Ghost = false, bool VsOpposed = false, int EssentiaLoss = 0);

    /// <summary>
    /// The blast as thrown. <see cref="EffectSave"/> is the essence's save against its effect, <see cref="DamageSave"/> the
    /// shape's save for half damage (Reflex for cone, line and doom); both use <see cref="Dc"/>.
    /// </summary>
    public sealed record Plan(int Dice, int SpellLevel, int Dc, string Damage, string EffectSave, string Effect, string Amount,
        int EffectRounds, bool Living, bool Mind, bool IgnoreSR, string Area, int Feet, int ChainTargets, string DamageSave,
        int PerDie = 0, string VsRace = "", bool VsEvil = false, bool Ghost = false, bool VsOpposed = false, int EssentiaLoss = 0);

    public static Part? Row(World w, string label)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Label").Equals(label, StringComparison.OrdinalIgnoreCase)) return RowAt(w, r);
        return null;
    }

    public static Part? RowAt(World w, int row)
    {
        var t = w.Resources.TwoDA(Table);
        if (row < 0 || row >= t.RowCount) return null;
        string S(string col) => t.Get(row, col) is { Length: > 0 } v && v != "****" ? v : "";
        return new Part(S("Label"), (ForkInvocations.Kind)t.GetInt(row, "Kind", 0), S("Damage"), S("Save"), S("Effect"), S("Amount"),
            t.GetInt(row, "Rounds", 0), t.GetInt(row, "Living", 0) != 0, t.GetInt(row, "Mind", 0) != 0, t.GetInt(row, "IgnoreSR", 0) != 0,
            S("Area"), t.GetInt(row, "Feet", 0), t.GetInt(row, "PerDie", 0), S("VsRace"), t.GetInt(row, "VsEvil", 0) != 0, t.GetInt(row, "Native", 0) != 0, t.GetInt(row, "Ghost", 0) != 0,
            t.GetInt(row, "VsOpposed", 0) != 0, t.GetInt(row, "EssentiaLoss", 0));
    }

    /// <summary>
    /// Puts the blast together (pure). An essence row of the wrong kind, or a shape row of the wrong kind, is refused (null):
    /// one essence and one shape at most (CAr p.130). Rounds of -5 become one round per five invoker levels.
    /// </summary>
    public static Plan? Build(int invokerLevel, int charismaModifier, Part? essence, int essenceLevel, Part? shape, int shapeLevel, bool abilityFocus = false)
    {
        if (essence is { Kind: not ForkInvocations.Kind.Essence } || shape is { Kind: not ForkInvocations.Kind.Shape }) return null;
        int level = ForkInvocations.BlastSpellLevel(essence == null ? 0 : essenceLevel, shape == null ? 0 : shapeLevel);
        int rounds = essence?.Rounds ?? 0;
        if (rounds < 0) rounds = Math.Max(1, invokerLevel / -rounds);
        string area = shape?.Area is { Length: > 0 } a ? a : "Ray";
        int feet = shape?.Feet is > 0 and var f ? f : ForkInvocations.BlastRangeFeet;
        // Eldritch chain: one more target for every five caster levels (CAr p.133)
        int chain = area.Equals("Chain", StringComparison.OrdinalIgnoreCase) ? invokerLevel / 5 : 0;
        bool half = shape?.Effect.Equals("Half", StringComparison.OrdinalIgnoreCase) == true;
        return new Plan(ForkInvocations.BlastDice(invokerLevel), level, ForkInvocations.SaveDc(level, charismaModifier, abilityFocus),
            essence?.Damage ?? "", essence?.Save ?? "", essence?.Effect ?? "", essence?.Amount ?? "", rounds,
            essence?.Living ?? false, essence?.Mind ?? false, essence?.IgnoreSR ?? false, area, feet, chain, half ? shape!.Save : "",
            essence?.PerDie ?? 0, essence?.VsRace ?? "", essence?.VsEvil ?? false, essence?.Ghost ?? false,
            essence?.VsOpposed ?? false, essence?.EssentiaLoss ?? 0);
    }
}
