using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Voice mimicry (request 695; MM 3.5 blue dragon, Draconomicon p.116): one with the creature int local ZH_VOICE_MIMICRY or
/// OW_VOICE_MIMICRY above 0 may speak in the voice of one it has heard. Each listener makes one Will save for as long as that
/// voice is kept (DC 10 + half the speaker's hit dice + its Charisma modifier): failing it sees the other's name, making it sees
/// the speaker's own name and whom it imitates. The voices heard (the last <see cref="Kept"/>) and the voice worn are not saved.
/// </summary>
public sealed class ForkVoiceMimicry(World w) : IWorldSystem
{
    public void Step(float dt) { }

    public const string Local = "ZH_VOICE_MIMICRY", OwnLocal = "OW_VOICE_MIMICRY";
    public const int Kept = 20;

    sealed class Voice
    {
        public required uint Target;
        public required string Name;
        public Dictionary<uint, bool> Saw = [];
    }

    readonly Dictionary<uint, List<(uint Id, string Name)>> _heard = [];
    readonly Dictionary<uint, Voice> _worn = [];

    public static bool Able(Creature c) => c.Locals.Ints.GetValueOrDefault(Local) > 0 || c.Locals.Ints.GetValueOrDefault(OwnLocal) > 0;

    string NameOf(GameObject o) => o.Name.Resolve(w.Resources.Talk);

    /// <summary>The voices this creature has heard, the latest first.</summary>
    public IReadOnlyList<(uint Id, string Name)> Heard(Creature c) => _heard.TryGetValue(c.Id, out var l) ? l : [];

    /// <summary>The one whose voice this creature is using, or 0; a voice whose power is gone is let go here.</summary>
    public uint Wearing(Creature c)
    {
        if (!_worn.TryGetValue(c.Id, out var v)) return 0;
        if (Able(c)) return v.Target;
        _worn.Remove(c.Id);
        w.Output?.SendMessage(c, "〔声音模仿〕能力结束，你恢复了自己的嗓音。");
        return 0;
    }

    /// <summary>Words said aloud: those in earshot remember the voice (a borrowed voice is not remembered as the speaker's).</summary>
    public void Spoke(GameObject speaker, int volume)
    {
        if (speaker is not Creature c || c.Area is not { } area || volume is not (0 or 1 or 2) || Wearing(c) != 0) return;
        float range = volume == 1 ? SocietyService.WhisperRange : volume == 2 ? float.MaxValue : SocietyService.TalkRange;
        string? name = null;
        foreach (var listener in area.Objects.OfType<Creature>())
        {
            if (listener == c || listener.IsDestroyed || ForkUnaware.Of(listener, c.Id)) continue;
            if (volume != 2 && System.Numerics.Vector3.Distance(listener.Position, c.Position) > range) continue;
            if (!_heard.TryGetValue(listener.Id, out var list)) _heard[listener.Id] = list = [];
            list.RemoveAll(x => x.Id == c.Id);
            list.Insert(0, (c.Id, name ??= NameOf(c)));
            if (list.Count > Kept) list.RemoveAt(list.Count - 1);
        }
    }

    /// <summary>Takes up the voice of one heard, or (0) the speaker's own again. False: no such power, or never heard.</summary>
    public bool Wear(Creature c, uint target)
    {
        if (target == 0)
        {
            if (_worn.Remove(c.Id)) w.Output?.SendMessage(c, "〔声音模仿〕你恢复了自己的嗓音。");
            return true;
        }
        if (!Able(c)) return false;
        var found = Heard(c).FirstOrDefault(x => x.Id == target);
        if (found.Id == 0) return false;
        if (_worn.GetValueOrDefault(c.Id)?.Target != target) _worn[c.Id] = new Voice { Target = found.Id, Name = found.Name };
        w.Output?.SendMessage(c, $"〔声音模仿〕你现在用{found.Name}的嗓音说话。");
        return true;
    }

    /// <summary>The chat command <c>/mimic name</c> or <c>/mimic off</c>.</summary>
    public void Command(Creature c, string rest)
    {
        rest = rest.Trim();
        if (rest.Equals("off", StringComparison.OrdinalIgnoreCase)) { Wear(c, 0); return; }
        if (!Able(c)) { w.Output?.SendMessage(c, "〔声音模仿〕你现在没有这个能力。"); return; }
        var heard = Heard(c);
        var found = rest.Length == 0 ? default : heard.FirstOrDefault(x => x.Name.Equals(rest, StringComparison.OrdinalIgnoreCase));
        if (found.Id == 0 && rest.Length > 0) found = heard.FirstOrDefault(x => x.Name.StartsWith(rest, StringComparison.OrdinalIgnoreCase));
        if (found.Id != 0) { Wear(c, found.Id); return; }
        w.Output?.SendMessage(c, heard.Count == 0 ? "〔声音模仿〕你还没听过任何人说话。"
            : "〔声音模仿〕用法：/mimic 名字、/mimic off。听过的人：" + string.Join("、", heard.Select(x => x.Name)));
    }

    /// <summary>
    /// The name a listener sees on the speaker's words, or null when the speaker uses its own voice. The speaker itself and
    /// a Dungeon Master (<paramref name="knows"/>) always see through it.
    /// </summary>
    public string? NameFor(GameObject speaker, Creature? listener, bool knows = false)
    {
        if (speaker is not Creature c || Wearing(c) == 0) return null;
        var v = _worn[c.Id];
        string through = $"{NameOf(c)}（模仿{v.Name}）";
        if (knows || listener == null || listener == c) return through;
        if (!v.Saw.TryGetValue(listener.Id, out bool saw))
        {
            int dc = 10 + c.TotalLevel / 2 + CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha);
            v.Saw[listener.Id] = saw = CreatureRules.RollSave(w, listener, 3, dc, versus: c) != CreatureRules.SaveFailed;
        }
        return saw ? through : v.Name;
    }
}
