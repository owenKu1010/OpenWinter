using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI.DM;

/// <summary>
/// 城主名單的共用快取：最後一次的 <c>dm-players</c>／<c>dm-limbo</c> 回應。工具台各分頁、判斷「這個目標是不是玩家」
/// 都讀這裡，不各自發請求；<see cref="Request"/> 在短時間內重複呼叫只會送一次（force 除外，動作後要立刻看到結果時用）。
/// </summary>
public sealed class DmLists
{
    /// <summary>同一種名單兩次自動請求的最短間隔（毫秒）。</summary>
    const ulong MinGapMs = 1500;

    readonly ClientSession _session;
    ulong _lastPlayers, _lastLimbo;
    bool _hasPlayers, _hasLimbo;

    /// <summary>最後一次的玩家名單（每項：id、name、player、area、dm、muted）；還沒收過就是 null。</summary>
    public JsonElement? Players { get; private set; }
    /// <summary>最後一次的 Limbo 名單（每項：id、name）。</summary>
    public JsonElement? Limbo { get; private set; }
    /// <summary>名單裡所有玩家角色的物件 Id，用來分辨目標是 PC 還是 NPC。</summary>
    public HashSet<uint> PlayerIds { get; } = new();

    public event Action? PlayersChanged;
    public event Action? LimboChanged;

    public DmLists(ClientSession session)
    {
        _session = session;
        session.NotifyReceived += OnNotify;
    }

    public bool IsPlayer(uint id) => PlayerIds.Contains(id);

    public void Request(string kind, bool force = false)
    {
        ulong now = Time.GetTicksMsec();
        if (kind == "dm-players")
        {
            if (!force && _hasPlayers && now - _lastPlayers < MinGapMs) return;
            _lastPlayers = now; _hasPlayers = true;
        }
        else if (kind == "dm-limbo")
        {
            if (!force && _hasLimbo && now - _lastLimbo < MinGapMs) return;
            _lastLimbo = now; _hasLimbo = true;
        }
        _session.Request(kind, new { });
    }

    void OnNotify(NotifyMessage m)
    {
        switch (m.Kind)
        {
            case "dm-players":
            {
                var list = JsonDocument.Parse(m.Json).RootElement.GetProperty("players").Clone();
                Players = list;
                PlayerIds.Clear();
                foreach (var e in list.EnumerateArray()) PlayerIds.Add(e.GetProperty("id").GetUInt32());
                PlayersChanged?.Invoke();
                break;
            }
            case "dm-limbo":
                Limbo = JsonDocument.Parse(m.Json).RootElement.GetProperty("creatures").Clone();
                LimboChanged?.Invoke();
                break;
        }
    }
}
