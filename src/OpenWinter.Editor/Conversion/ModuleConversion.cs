using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Conversion;

/// <summary>Where a module's installed files are looked up: each gives the file's path for its name, or null.</summary>
/// <param name="BaseTable">The original game's table of that name, or null; without it tables cannot be merged.</param>
public sealed record InstalledFiles(Func<string, string?> Hak, Func<string, string?> Tlk, Func<string, string?> Erf, Func<string, byte[]?>? BaseTable = null);

/// <summary>A finding and which step met it, for the words shown to the player.</summary>
/// <param name="FromPrc8">Met while installing PRC8, not while turning the pack on or off.</param>
/// <param name="Pack">The pack was being turned on (false: off).</param>
public sealed record Noted(Finding Finding, bool FromPrc8, bool Pack);

public enum ConversionStep { InstallPrc8, PackOn, PackOff }

/// <summary>What converting one module comes to. Nothing is written by this; the caller saves.</summary>
public sealed class ConversionOutcome
{
    /// <summary>The module as it was before anything was changed.</summary>
    public required ModuleCheck Before;
    public readonly List<Noted> Notes = new();
    /// <summary>The steps applied to the module in memory.</summary>
    public readonly List<ConversionStep> Steps = new();
    /// <summary>What changed, one line each.</summary>
    public readonly List<string> Changes = new();
    /// <summary>Files to put in the user's folders before the module is saved: it will name them.</summary>
    public readonly List<MergedFile> Files = new();
    /// <summary>The step that could not be done; the module must not be saved.</summary>
    public ConversionStep? StoppedAt;
    /// <summary>Force would not have let the stopped step through.</summary>
    public bool StopIsFinal;

    public bool Stopped => StoppedAt != null;
    /// <summary>The module already is what was asked for.</summary>
    public bool Already => !Stopped && Steps.Count == 0;
    /// <summary>There is something to save.</summary>
    public bool Ready => !Stopped && Steps.Count > 0;
}

/// <summary>
/// The converter's two options in order: install PRC8, then turn the class and race pack on or off.
/// A module is converted whole or not at all: when a step cannot be done the outcome says so and the
/// caller must not save.
/// </summary>
public static class ModuleConversion
{
    /// <summary>
    /// Checks the module and applies what was asked to it in memory.
    /// <paramref name="pack"/>: true turns the pack on, false off, null leaves it.
    /// </summary>
    public static ConversionOutcome Run(ModuleFile module, bool prc8, bool? pack, bool force, InstalledFiles files)
    {
        var first = Prc8Install.Inspect(module, files.Hak, files.Tlk, files.Erf);
        bool install = prc8 && !first.Done;
        bool packAfter = pack ?? first.Kind == ModuleKind.Pack;
        bool packChanges = !install && pack is { } p && p != (first.Kind == ModuleKind.Pack) && first.Kind != ModuleKind.Plain;

        // A CEP talk table merges with ours; a module merged before is merged again for the rules it gets now.
        string? cepTlk = install ? (CepMerge.IsCepTlk(first.Tlk) ? first.Tlk : null) : packChanges ? CepMerge.CepOf(first.Tlk) : null;
        if (cepTlk != null && (files.Tlk(cepTlk) == null || files.Tlk(packAfter ? PackSwap.PackTlk : PackSwap.BaseTlk) == null)) cepTlk = null;
        MergedHak? hak = null;
        bool lacking = false;
        if (install || (packChanges && first.Haks.Any(CepMerge.IsMergedHak)))
            hak = CepMerge.BuildHak(CepMerge.OwnHaks(first.Haks), packAfter, files.Hak, files.BaseTable, out lacking);
        var told = new List<Finding>();
        if (cepTlk != null) told.Add(new Finding(FindingKind.MergedTlk, cepTlk, [CepMerge.TlkName(cepTlk, packAfter)]));
        if (hak != null) told.Add(new Finding(FindingKind.MergedTables, hak.Name, hak.Tables, hak.Conflicts, hak.LostRows));
        // What the merge takes care of is no longer in the way.
        bool Settled(Finding f) => f.Kind switch
        {
            FindingKind.OwnTlk => cepTlk != null,
            FindingKind.OtherTlk => cepTlk != null && CepMerge.CepOf(f.Subject) != null,
            FindingKind.Hidden => hak != null,
            FindingKind.Shadowed => hak != null && CepMerge.IsMergedHak(f.Subject),
            _ => false,
        };

        if (install) first = first with { Findings = first.Findings.Where(f => !Settled(f)).Concat(told).ToList() };
        var outcome = new ConversionOutcome { Before = first };
        if (install)
        {
            foreach (var f in first.Findings) outcome.Notes.Add(new Noted(f, true, packAfter));
            if (first.Blocked(force)) return Stop(outcome, ConversionStep.InstallPrc8, first);
            outcome.Changes.AddRange(Prc8Install.Apply(module, files.Erf(Prc8Install.AreaErf)));
            outcome.Steps.Add(ConversionStep.InstallPrc8);
        }
        if (pack is { } want)
        {
            var check = PackSwap.Inspect(module, want, files.Hak, files.Tlk);
            check = check with { Findings = check.Findings.Where(f => !Settled(f)).Concat(install ? [] : told).ToList() };
            // A hak the module needs and the player lacks was already said when PRC8 was looked at.
            foreach (var f in check.Findings.Where(f => f.Kind != FindingKind.MissingHak || first.Done))
                outcome.Notes.Add(new Noted(f, false, want));
            if (check.Done) return Merged(outcome, module, install, cepTlk, hak, !lacking, packAfter, files);
            var step = want ? ConversionStep.PackOn : ConversionStep.PackOff;
            if (check.Blocked(force)) return Stop(outcome, step, check);
            outcome.Changes.AddRange(PackSwap.Apply(module, want));
            outcome.Steps.Add(step);
        }
        return Merged(outcome, module, outcome.Steps.Count > 0, cepTlk, hak, !lacking, packAfter, files);
    }

    /// <summary>After the steps: the merged talk table and hak go into the module and onto the list of files to write.</summary>
    static ConversionOutcome Merged(ConversionOutcome outcome, ModuleFile module, bool changed, string? cepTlk, MergedHak? hak, bool haks, bool pack, InstalledFiles files)
    {
        if (!changed) return outcome;
        string? tlk = cepTlk == null ? null : CepMerge.TlkName(cepTlk, pack);
        outcome.Changes.AddRange(CepMerge.Apply(module, tlk, hak?.Name, haks));
        if (tlk != null)
        {
            string ours = files.Tlk(pack ? PackSwap.PackTlk : PackSwap.BaseTlk)!, theirs = files.Tlk(cepTlk!)!;
            outcome.Files.Add(new MergedFile("tlk", tlk + ".tlk", () => CepMerge.MergeTlk(File.ReadAllBytes(ours), File.ReadAllBytes(theirs))));
        }
        if (hak != null) outcome.Files.Add(new MergedFile("hak", hak.Name + ".hak", () => hak.Data));
        return outcome;
    }

    /// <summary>Writes the files the conversion made into the user's folders; <paramref name="folder"/> gives the folder for "tlk" or "hak".</summary>
    public static void WriteFiles(ConversionOutcome outcome, Func<string, string> folder)
    {
        foreach (var file in outcome.Files)
        {
            string dir = folder(file.Folder), target = Path.Combine(dir, file.Name), temp = target + ".tmp";
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(temp, file.Data());
            File.Move(temp, target, overwrite: true);
        }
    }

    static ConversionOutcome Stop(ConversionOutcome outcome, ConversionStep step, ModuleCheck check)
    {
        outcome.StoppedAt = step;
        outcome.StopIsFinal = check.Findings.Any(f => f.Blocks && !f.CanForce);
        return outcome;
    }
}

/// <summary>The converter's words for players, in Chinese: the command and the game's menu say the same.</summary>
public static class ConversionText
{
    public static string Kind(ModuleKind kind) => kind switch
    {
        ModuleKind.Pack => "PRC8 + 拓展包",
        ModuleKind.Prc8 => "PRC8（没有拓展包）",
        _ => "原版规则（没有 PRC8）",
    };

    public static string Step(ConversionStep step) => step switch
    {
        ConversionStep.InstallPrc8 => "装 PRC8",
        ConversionStep.PackOn => "开启拓展包",
        _ => "关闭拓展包",
    };

    public static string Steps(IEnumerable<ConversionStep> steps) => string.Join("、", steps.Select(Step));

    /// <summary>"问题：" for what stops the conversion, "提示：" for the rest, then the finding.</summary>
    public static string Line(Noted n) => (n.Finding.Blocks ? "问题：" : "提示：") + Finding(n);

    public static string Finding(Noted n)
    {
        var f = n.Finding;
        return f.Kind switch
        {
            FindingKind.NotPrc8 => "这个模组没有用 PRC8（hak 列表里没有 prc8_2das）。拓展包是接在 PRC8 上的：请同时装 PRC8（命令行加 --prc8），或者用这个模组现成的 PRC8 版本。",
            FindingKind.OtherTlk => $"模组用的是自己合并过的文本表 {f.Subject}.tlk，不是 PRC8 的 {PackSwap.BaseTlk}.tlk。{(n.Pack ? "照转的话文本表不会换，拓展包的职业、种族、专长名称和说明会显示成空白或错字。" : "文本表不会动。")}",
            FindingKind.Shadowed => $"排在前面的 {f.Subject}.hak 自带 {f.Tables.Count} 张拓展包改过的表（{Tables(f)}），游戏会用它的版本：拓展包在这些表里加的内容不会生效，可能和别的表对不上。",
            FindingKind.OwnTlk => $"模组有自己的文本表 {f.Subject}.tlk。一个模组只能用一个文本表，要装 PRC8 得先把它和 PRC8 的文本表合并成一个；本工具只会合并 CEP 的文本表（文件名以 cep 开头，并且装在 tlk 文件夹或创意工坊里）。",
            FindingKind.Hidden => $"模组自己的 {f.Subject}.hak 带了 {f.Tables.Count} 张 PRC8 也有的表（{Tables(f)}）。PRC8 的 hak 排在最前面，游戏会用 PRC8 的版本：模组在这些表里加的东西（外观、物品、专长等）可能不见或对不上。",
            FindingKind.MissingFile => $"没有找到 {f.Subject}。{(n.FromPrc8 ? "请先装好 PRC8（hak 放进 hak 文件夹、tlk 放进 tlk 文件夹、erf 放进 erf 文件夹）" : n.Pack ? "请先装好拓展包（把 hak 放进 hak 文件夹、tlk 放进 tlk 文件夹）" : "请先装好 PRC8")}，否则转出来的模组开不了。",
            FindingKind.MergedTlk => $"模组的文本表 {f.Subject}.tlk 是 CEP 的：会和 {(n.Pack ? "拓展包" : "PRC8")} 的文本表合并成 {f.Tables[0]}.tlk（写进你的 tlk 文件夹），模组改用它。",
            FindingKind.MergedTables => $"模组自己的 hak 和 {(n.Pack ? "PRC8、拓展包" : "PRC8")} 都带的 {f.Tables.Count} 张表（{Tables(f)}）会合并成 {f.Subject}.hak（写进你的 hak 文件夹），排在最前面。"
                + (f.Conflicts > 0 ? $"有 {f.Conflicts} 格两边改得不一样，用了 PRC8 这边的。" : "")
                + (f.LostRows > 0 ? $"有 {f.LostRows} 行两边撞在一起（占了同一个行号，或做了同名的种族、职业），留了 PRC8 这边的：模组在这些行加的东西（外观、物品、陷阱等）会不见或对不上。" : ""),
            FindingKind.MissingHak => $"模组本来就要的 {f.Subject}.hak 没有找到（和这次转换无关，但缺了它模组内容会不全）。",
            _ => f.Kind.ToString(),
        };
    }

    static string Tables(Finding f) => string.Join("、", f.Tables.Take(12)) + (f.Tables.Count > 12 ? " 等" : "");
}
