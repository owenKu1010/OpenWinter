namespace OpenWinter.Client.Preferences;

/// <summary>现代界面皮肤在设置里的代号。放在设置模型里：测试项目只编译这一层，不带 Godot 的 UI。</summary>
public static class SkinIds
{
    public const string Original = "original", Handbook = "handbook", Stone = "stone";
    public const string Default = Handbook;

    /// <summary>不认得的代号退回默认。</summary>
    public static string Normalize(string? id) => id is Original or Handbook or Stone ? id : Default;
}
