# OpenWinter-ZH：用上游同版本的发行包，换上本分支编译的 .NET 组件，做出中文版。
# 用法（在仓库根目录）：
#   powershell -File build\zh\make-release.ps1 -Upstream <上游 OpenWinter-x.y.z-windows-x64.zip> -Out <输出文件夹>
# 需要 .NET 10 SDK（dotnet 在 PATH 上，或用 -Dotnet 指定）。
param(
  [Parameter(Mandatory)][string]$Upstream,
  [Parameter(Mandatory)][string]$Out,
  [string]$Dotnet = "dotnet",
  [string]$GameRoot = "",
  [string]$UserRoot = ""
)
$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path

& $Dotnet build (Join-Path $root "client\OpenWinter.Client.csproj") -c ExportRelease --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "build failed" }

if (Test-Path -LiteralPath $Out) { throw "$Out already exists" }
Expand-Archive -LiteralPath $Upstream -DestinationPath $Out
$app = Join-Path $Out "OpenWinter"
$data = Get-ChildItem -LiteralPath $app -Directory -Filter "data_OpenWinter.Client_*" | Select-Object -First 1
if (-not $data) { throw "upstream zip has no data_OpenWinter.Client_* folder" }

Copy-Item (Join-Path $root "client\.godot\mono\temp\bin\ExportRelease\OpenWinter.Client.dll") $data.FullName -Force
foreach ($p in "Aurora", "Content", "Net", "Game", "Net.Nwn", "Editor") {
  Copy-Item (Join-Path $root "src\OpenWinter.$p\bin\ExportRelease\net10.0\OpenWinter.$p.dll") $data.FullName -Force
}

# 上游的 deps.json 没有本分支新增的 OpenWinter.Editor，运行时会找不到：补上登记。
$depsFile = Join-Path $data.FullName "OpenWinter.Client.deps.json"
$deps = [System.IO.File]::ReadAllText($depsFile)
if ($deps -notmatch '"OpenWinter.Editor/') {
  $own = '"OpenWinter.Net.Nwn": "([^"]+)"'
  $version = [regex]::Match($deps, $own).Groups[1].Value
  if (-not $version) { throw "deps.json has no OpenWinter.Net.Nwn" }
  $deps = [regex]::Replace($deps, $own, "`"OpenWinter.Editor`": `"$version`", `$0", 1)
  $entry = "`"OpenWinter.Editor/$version`": { `"dependencies`": { `"OpenWinter.Aurora`": `"$version`" }, `"runtime`": { `"OpenWinter.Editor.dll`": {} } }, "
  $library = "`"OpenWinter.Editor/$version`": { `"type`": `"project`", `"serviceable`": false, `"sha512`": `"`" }, "
  $name = "`"OpenWinter.Net.Nwn/$version`": {"
  $first = $deps.IndexOf($name); $last = $deps.LastIndexOf($name)
  if ($first -lt 0 -or $first -eq $last) { throw "deps.json: unexpected layout" }
  $deps = $deps.Insert($last, $library).Insert($first, $entry)
  $null = $deps | ConvertFrom-Json
  [System.IO.File]::WriteAllText($depsFile, $deps, (New-Object System.Text.UTF8Encoding($false)))
}

# 本分支新增的第三方 NuGet 包（如 Anthropic、Microsoft.Extensions.AI.Abstractions）：上游包没有，
# 要把 DLL 复制进去，并在 deps.json 登记（targets、libraries，及 OpenWinter.Game 的依赖），否则运行时找不到。
$builtDir = Join-Path $root "client\.godot\mono\temp\bin\ExportRelease"
$builtDeps = [System.IO.File]::ReadAllText((Join-Path $builtDir "OpenWinter.Client.deps.json")) | ConvertFrom-Json
$upDeps = [System.IO.File]::ReadAllText($depsFile) | ConvertFrom-Json
$added = @()
foreach ($utName in @($upDeps.targets.PSObject.Properties.Name)) {
  $bt = if ($builtDeps.targets.PSObject.Properties[$utName]) { $utName } else { ($builtDeps.targets.PSObject.Properties | Select-Object -First 1).Name }
  $ut = $utName
  foreach ($lib in $builtDeps.libraries.PSObject.Properties) {
    if ($lib.Value.type -ne "package") { continue }
    if ($upDeps.libraries.PSObject.Properties[$lib.Name]) { if ($added -notcontains $lib.Name) { continue } }
    $entry = $builtDeps.targets.$bt.PSObject.Properties[$lib.Name].Value
    if (-not $entry) { continue }
    $upDeps.targets.$ut | Add-Member -NotePropertyName $lib.Name -NotePropertyValue $entry -Force
    if (-not $upDeps.libraries.PSObject.Properties[$lib.Name]) {
      $upDeps.libraries | Add-Member -NotePropertyName $lib.Name -NotePropertyValue $lib.Value
    }
    if ($entry.runtime) {
      foreach ($rt in $entry.runtime.PSObject.Properties) {
        $src = Join-Path $builtDir (Split-Path $rt.Name -Leaf)
        if (-not (Test-Path -LiteralPath $src)) { throw "missing $src for $($lib.Name)" }
        Copy-Item $src $data.FullName -Force
      }
    }
    if ($added -notcontains $lib.Name) { $added += $lib.Name }
  }
  foreach ($proj in $builtDeps.targets.$bt.PSObject.Properties | Where-Object { $_.Name -like "OpenWinter.*" }) {
    if (-not $proj.Value.dependencies) { continue }
    $target = $upDeps.targets.$ut.PSObject.Properties[$proj.Name]
    if (-not $target) { continue }
    foreach ($d in $proj.Value.dependencies.PSObject.Properties) {
      if ($added -notcontains "$($d.Name)/$($d.Value)") { continue }
      if (-not $target.Value.dependencies) { $target.Value | Add-Member -NotePropertyName dependencies -NotePropertyValue ([pscustomobject]@{}) }
      if (-not $target.Value.dependencies.PSObject.Properties[$d.Name]) {
        $target.Value.dependencies | Add-Member -NotePropertyName $d.Name -NotePropertyValue $d.Value
      }
    }
  }
}
if ($added.Count -gt 0) {
  [System.IO.File]::WriteAllText($depsFile, ($upDeps | ConvertTo-Json -Depth 100), (New-Object System.Text.UTF8Encoding($false)))
  Write-Host "added third-party packages: $($added -join ', ')"
}

# 模组转换：在游戏主菜单的「模组转换」里（OpenWinter.Editor.dll，上面已复制）。说明放在包的根目录。
Copy-Item (Join-Path $root "docs\MODULE_CONVERTER.zh.md") (Join-Path $app "模组转换工具说明.md") -Force

# 界面译文表（OpenWinter 自己写死的英文）
Copy-Item (Join-Path $root "localization") $app -Recurse -Force

# 便利性调整标记：只让「选项 → 便利性调整」页出现；页内开关仍默认全关。
# 发行包必须保留这个文件，否则玩家看不到这一页。
$mods = Join-Path $root "mods"
if (Test-Path -LiteralPath $mods) {
  $target = Join-Path $app "mods"
  New-Item -ItemType Directory -Force $target | Out-Null
  Copy-Item (Join-Path $mods "*") $target -Recurse -Force
}

# 语言设为 cn：读 lang\cn\data 的 dialog.tlk 与 ovr 里的中文字体。路径留空则由 OpenWinter 自动寻找。
$cfg = [ordered]@{ language = "cn" }
if ($GameRoot) { $cfg.gameRoot = $GameRoot }
if ($UserRoot) { $cfg.userRoot = $UserRoot }
New-Item -ItemType Directory -Force (Join-Path $app "config") | Out-Null
$json = $cfg | ConvertTo-Json
[System.IO.File]::WriteAllText((Join-Path $app "config\local.json"), $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "done: $app"
