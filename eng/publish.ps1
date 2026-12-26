<#
.SYNOPSIS
    Publishes Veylo with Native AOT, checks the result and packs it into a zip file.
.DESCRIPTION
    Used by the GitHub workflows. Runs the same way on a developer's machine.
#>
param(
    [string] $Version = '0.0.0-dev',
    [string] $Output = 'artifacts'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$Output = [IO.Path]::GetFullPath($Output, $PWD.Path)
$name = "Veylo-$Version-win-x64"
$folder = Join-Path $Output $name
$zip = "$folder.zip"
$log = Join-Path $Output 'publish.log'

if (Test-Path $folder) { throw "$folder is there already. Remove it or choose another version." }
New-Item -ItemType Directory -Force $Output | Out-Null

dotnet publish (Join-Path $root 'src/Veylo.Desktop') -c Release -r win-x64 -o $folder "-p:Version=$Version" |
    Tee-Object $log
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }

# One trimming warning is known (see AGENTS.md). The same warning for another assembly would not fail the build.
$other = Select-String $log -Pattern 'warning [A-Z]+\d+' |
    Where-Object Line -NotMatch "IL2104: Assembly 'AwAUI\.Controls\.DataGrid'"
if ($other) { throw "Unexpected warnings:`n$($other.Line -join "`n")" }

# Problems of trimming only show in the published program. The demo uses no network and writes no file.
$app = Start-Process (Join-Path $folder 'Veylo.Desktop.exe') '--demo' -PassThru
try {
    $limit = [DateTime]::UtcNow.AddSeconds(30)
    while (-not $app.HasExited -and $app.MainWindowHandle -eq 0 -and [DateTime]::UtcNow -lt $limit) {
        Start-Sleep -Milliseconds 250
        $app.Refresh()
    }

    if ($app.HasExited) { throw "The program ended on its own with exit code $($app.ExitCode)." }
    if ($app.MainWindowHandle -eq 0) { throw 'The program opened no window within 30 seconds.' }

    Start-Sleep -Seconds 3
    if ($app.HasExited) { throw "The program ended on its own with exit code $($app.ExitCode)." }
    $null = $app.CloseMainWindow()
    if (-not $app.WaitForExit(10000)) { throw 'The program did not close within 10 seconds.' }
    if ($app.ExitCode -ne 0) { throw "The program closed with exit code $($app.ExitCode)." }
}
finally {
    if (-not $app.HasExited) { $app.Kill() }
}

Get-ChildItem $folder -Filter *.pdb | Remove-Item
'LICENSE', 'THIRD_PARTY_NOTICES.md', 'README.md' | ForEach-Object { Copy-Item (Join-Path $root $_) $folder }
Compress-Archive -Path $folder -DestinationPath $zip -Force
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$zip.sha256", "$hash  $name.zip`n")
Write-Host "$zip ($([Math]::Round((Get-Item $zip).Length / 1MB, 1)) MB, SHA-256 $hash)"
