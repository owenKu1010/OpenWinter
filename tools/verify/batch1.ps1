# L line, batch 1: a gallery of races and classes, then ten characters taken to level 5 (total table rows 2, 8, 9).
$run = Join-Path $PSScriptRoot 'run.ps1'
function Invoke-Case([string]$name, [string]$clientArgs) {
    for ($i = 0; $i -lt 80; $i++) {
        $o = & powershell -NoProfile -ExecutionPolicy Bypass -File $run -Name $name -TimeoutSec 300 -ClientArgs $clientArgs
        if ($LASTEXITCODE -ne 97) { break }
        Start-Sleep 15
    }
    Write-Output "$name :: $($o -join ' | ')"
}
Invoke-Case 'gallery' '--capture-verify {out} --verify-races 98,210,226,242,247,256,260,265,266,274,278,279,282,287,292 --verify-classes 10,62,94,265,302,372,353,414,509,518,521,539,543,545'
$cases = @(
    @(1, 10), @(256, 509), @(260, 518), @(282, 4), @(265, 521), @(292, 543), @(242, 62), @(98, 256), @(274, 541), @(266, 536))
foreach ($c in $cases) {
    Invoke-Case "r$($c[0])c$($c[1])" "--capture-verify {out} --verify-race $($c[0]) --verify-class $($c[1]) --verify-xp 10000 --verify-levels 4"
}
