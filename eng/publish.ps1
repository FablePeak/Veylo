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
# The host a browser starts, beside the app.
dotnet publish (Join-Path $root 'src/Veylo.BrowserHost') -c Release -r win-x64 -o $folder "-p:Version=$Version" |
    Tee-Object $log -Append
if ($LASTEXITCODE -ne 0) { throw "dotnet publish of the browser host failed with exit code $LASTEXITCODE." }

# The program and the browser host, with nothing else beside them and no need for the Visual C++ runtime, which not
# every computer has.
$program = Join-Path $folder 'Veylo.Desktop.exe'
$hostProgram = Join-Path $folder 'Veylo.BrowserHost.exe'
$beside = Get-ChildItem $folder -Recurse -File |
    Where-Object { $_.Extension -ne '.pdb' -and $_.FullName -ne $program -and $_.FullName -ne $hostProgram }
if ($beside) { throw "Unexpected files: $($beside.Name -join ', ')" }
foreach ($file in $program, $hostProgram) {
    $needed = [regex]::Matches([Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($file)),
        '(?i)\b(vcruntime|msvcp)[\w-]*\.dll').Value | Sort-Object -Unique
    if ($needed) { throw "$(Split-Path $file -Leaf) needs $($needed -join ', ')." }
}

# The published host, asked as a browser asks it: with no app beside it listening, it says the app is not running.
$question = [Text.Encoding]::UTF8.GetBytes('{"command":"match","url":"https://example.com/"}')
$start = [Diagnostics.ProcessStartInfo]::new($hostProgram)
$start.ArgumentList.Add('chrome-extension://publish-check/')
$start.RedirectStandardInput = $true
$start.RedirectStandardOutput = $true
$asked = [Diagnostics.Process]::Start($start)
try {
    $asked.StandardInput.BaseStream.Write([BitConverter]::GetBytes([int]$question.Length))
    $asked.StandardInput.BaseStream.Write($question)
    $asked.StandardInput.Close()
    $answer = [IO.MemoryStream]::new()
    $copy = $asked.StandardOutput.BaseStream.CopyToAsync($answer)
    if (-not $asked.WaitForExit(20000) -or -not $copy.Wait(5000)) { throw 'The browser host did not answer.' }
    $bytes = $answer.ToArray()
    if ($asked.ExitCode -ne 0 -or $bytes.Length -le 4 -or [BitConverter]::ToInt32($bytes) -ne $bytes.Length - 4) {
        throw "The browser host answered with exit code $($asked.ExitCode) and $($bytes.Length) bytes."
    }
    $reply = [Text.Encoding]::UTF8.GetString($bytes, 4, $bytes.Length - 4) | ConvertFrom-Json
    if ($reply.code -ne 'app_not_running') { throw "The browser host answered: $($reply.error)" }
}
finally {
    if (-not $asked.HasExited) { $asked.Kill() }
}

# The tests read QR codes with a DLL. This does it as the published program does, with the linked library.
$check = Join-Path $Output 'aot-check'
dotnet publish (Join-Path $root 'tests/Veylo.AotCheck') -c Release -r win-x64 -o $check | Tee-Object $log -Append
if ($LASTEXITCODE -ne 0) { throw "dotnet publish of the check failed with exit code $LASTEXITCODE." }
if (Get-ChildItem $check -Recurse -Filter *.dll) { throw 'The check was published with a DLL.' }
& (Join-Path $check 'Veylo.AotCheck.exe')
if ($LASTEXITCODE -ne 0) { throw "The Native AOT check found $LASTEXITCODE problems." }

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
