using OpenWinter.Game.AiDm;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>AiDmReady (pops 1 when a ruling can be asked of the AI Dungeon Master now): request 764.</summary>
    [NwnxFunc("OpenWinter", "AiDmReady")]
    static void AiDmReady(NwnxCall n) => n.Push(n.World.System<AiDmSystem>().RulingReady ? 1 : 0);

    /// <summary>
    /// AiDmAsk (push the player, the kind, the words, the caster level and the script; pops 1 taken, 0 no ruling to be had now,
    /// 2 one is waiting already, 3 not a player or no words): request 764. See <see cref="AiDmSystem.AskRuling"/>.
    /// </summary>
    [NwnxFunc("OpenWinter", "AiDmAsk")]
    static void AiDmAsk(NwnxCall n)
    {
        string script = n.PopString();
        int level = n.PopInt();
        string words = n.PopString();
        string kind = n.PopString();
        var pc = n.PopObject<Creature>();
        n.Push(pc == null ? AiDmSystem.RulingBad : n.World.System<AiDmSystem>().AskRuling(pc, kind, words, level, script));
    }
}
