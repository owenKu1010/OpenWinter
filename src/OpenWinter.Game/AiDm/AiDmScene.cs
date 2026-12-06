using System.Globalization;
using System.Numerics;
using System.Text;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.AiDm;

/// <summary>
/// What the AI Dungeon Master is shown for one call: where the party is, who is near, what was just said and why it
/// is being called. Plain data, so <see cref="Render"/> can be tested without a world.
/// </summary>
public sealed class AiDmScene
{
    /// <summary>Someone in the scene. <see cref="Kind"/> is player, npc or hostile; <see cref="Scripted"/> marks an NPC with its own conversation file.</summary>
    public sealed record Being(uint Id, string Name, string Kind, string Detail, int HpPercent, float Metres, bool InCombat, bool Scripted);

    public string Area = "";
    /// <summary>Indoors, outdoors or underground, so the model does not invent the wrong surroundings.</summary>
    public string Place = "";
    public int Hour, Minute;
    public bool Night;
    public List<Being> Party = [];
    public List<Being> Nearby = [];
    /// <summary>Oldest first: "name: words" lines and short event notes.</summary>
    public List<string> Recent = [];
    /// <summary>What the capability cards add about this moment, "card: fact".</summary>
    public List<string> Facts = [];
    /// <summary>Memory passages retrieved for this moment.</summary>
    public List<string> Remembered = [];
    /// <summary>Why the DM is called now, e.g. what a player just asked.</summary>
    public string Now = "";

    static string Line(Being b)
    {
        var s = new StringBuilder();
        s.Append("- #").Append(b.Id.ToString("x", CultureInfo.InvariantCulture)).Append(' ').Append(b.Name).Append(" (").Append(b.Kind);
        if (b.Detail.Length > 0) s.Append(", ").Append(b.Detail);
        s.Append(", ").Append(b.HpPercent).Append("% hp");
        if (b.Kind != "player") s.Append(", ").Append(b.Metres.ToString("0", CultureInfo.InvariantCulture)).Append(" m away");
        if (b.InCombat) s.Append(", fighting");
        if (b.Kind == "npc") s.Append(b.Scripted ? ", scripted: speaks only its own module dialogue, npc_say on it is refused" : ", yours to voice with npc_say");
        return s.Append(')').ToString();
    }

    /// <summary>The scene as the model reads it. The newest material is last, so clipping from the front loses the least.</summary>
    public string Render()
    {
        var s = new StringBuilder();
        s.Append("Area: ").Append(Area).Append(Place.Length > 0 ? " (" + Place + ")" : "").Append(". Time: ").Append(Hour.ToString("00", CultureInfo.InvariantCulture)).Append(':')
            .Append(Minute.ToString("00", CultureInfo.InvariantCulture)).Append(Night ? " (night)" : " (day)").Append('\n');
        s.Append("Party:\n");
        foreach (var b in Party) s.Append(Line(b)).Append('\n');
        s.Append(Nearby.Count > 0 ? "Nearby:\n" : "Nobody else is near.\n");
        foreach (var b in Nearby) s.Append(Line(b)).Append('\n');
        if (Facts.Count > 0)
        {
            s.Append("Also true here:\n");
            foreach (var f in Facts) s.Append("- ").Append(f).Append('\n');
        }
        if (Remembered.Count > 0)
        {
            s.Append("From your notes:\n");
            foreach (var m in Remembered) s.Append("- ").Append(m).Append('\n');
        }
        if (Recent.Count > 0)
        {
            s.Append("Recently:\n");
            foreach (var r in Recent) s.Append(r).Append('\n');
        }
        s.Append("Now: ").Append(Now).Append('\n');
        return s.ToString();
    }

    /// <summary>How far the DM looks around the party for other creatures, in metres.</summary>
    public const float Radius = 15f;
    /// <summary>The most creatures listed; the nearest are kept.</summary>
    public const int MaxNearby = 12;

    /// <summary>Reads the scene around <paramref name="party"/> (the players in one area; the first is the one the call is about).</summary>
    public static AiDmScene Read(World w, IReadOnlyList<Creature> party)
    {
        var scene = new AiDmScene { Hour = w.Clock.Hour, Minute = w.Clock.Minute };
        scene.Night = w.Clock.Hour < w.Clock.DawnHour || w.Clock.Hour >= w.Clock.DuskHour;
        if (party.Count == 0 || party[0].Area is not { } area) return scene;
        var tlk = w.Resources.Talk;
        scene.Area = area.Name.Resolve(tlk) is { Length: > 0 } n ? n : area.Tag;
        scene.Place = (area.IsUnderground ? "underground" : area.IsInterior ? "indoors" : "outdoors") + (area.IsNatural ? ", wild" : ", built");
        Being Of(Creature c, string kind, float metres)
        {
            string detail = c.Classes.Count == 0 ? "" : ProgressionRules.RaceName(w, c.Race) + " " +
                string.Join("/", c.Classes.Select(k => ProgressionRules.ClassName(w, k.Class) + " " + k.Level.ToString(CultureInfo.InvariantCulture)));
            int hp = c.MaxHitPoints > 0 ? Math.Clamp(c.CurrentHitPoints * 100 / c.MaxHitPoints, 0, 100) : 0;
            return new Being(c.Id, c.DisplayName(tlk), kind, detail.Trim(), hp, metres, c.InCombat, kind != "player" && c.Conversation.Length > 0);
        }
        foreach (var pc in party) scene.Party.Add(Of(pc, "player", 0));
        var others = new List<(float D, Creature C)>();
        foreach (var c in area.ObjectsOf<Creature>())
        {
            if (c.IsDead || party.Contains(c)) continue;
            float d = party.Min(pc => Vector3.Distance(pc.Position, c.Position));
            if (d <= Radius) others.Add((d, c));
        }
        foreach (var (d, c) in others.OrderBy(o => o.D).Take(MaxNearby))
            scene.Nearby.Add(Of(c, w.Factions.IsEnemy(c, party[0]) ? "hostile" : "npc", d));
        return scene;
    }
}
