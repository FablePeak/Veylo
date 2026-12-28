<#
.SYNOPSIS
    Installs, updates and uninstalls Veylo, and checks what is on the computer after each step.
.DESCRIPTION
    For a throwaway machine only, such as a runner of GitHub Actions: it erases Veylo's data of the signed-in user.
#>
param(
    [Parameter(Mandatory)] [string] $Setup,
    [Parameter(Mandatory)] [string] $Version
)

$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'This erases the Veylo data of the signed-in user. It runs on GitHub Actions only.' }

$folder = Join-Path $env:LOCALAPPDATA 'Programs/Veylo'
$program = Join-Path $folder 'Veylo.Desktop.exe'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Veylo.lnk'
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Veylo.lnk'
$entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{8D0C6B5E-6B0F-4C2B-9A53-2F1D7E94A6C1}_is1'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$data = Join-Path $env:APPDATA 'Veylo'
$quiet = '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'

function Assert-That([bool] $Condition, [string] $Otherwise) { if (-not $Condition) { throw $Otherwise } }

function Wait-Until([scriptblock] $Condition, [string] $Otherwise) {
    $limit = [DateTime]::UtcNow.AddSeconds(30)
    while (-not (& $Condition)) {
        if ([DateTime]::UtcNow -gt $limit) { throw $Otherwise }
        Start-Sleep -Milliseconds 250
    }
}

function Install-Veylo {
    $installing = Start-Process $Setup $quiet -PassThru -Wait
    Assert-That ($installing.ExitCode -eq 0) "The installer ended with $($installing.ExitCode)."
    Assert-That (Test-Path $program) 'The program was not installed.'
}

Install-Veylo
Assert-That (Test-Path $shortcut) 'There is no entry in the Start menu.'
Assert-That (Test-Path $desktop) 'There is no icon on the desktop.'
Assert-That ((Get-Item $program).VersionInfo.FileDescription -eq 'Veylo') 'Windows shows the program under another name.'
Assert-That ((Get-ItemPropertyValue $entry DisplayVersion) -eq $Version) 'The list of installed apps has another version.'

# An update from within the app: the running file is renamed, and the new version waits for the old one to close.
Set-ItemProperty $entry DisplayVersion '0.0.0'
$old = Start-Process $program '--demo' -PassThru
Wait-Until { $old.Refresh(); $old.MainWindowHandle -ne 0 } 'The installed program opened no window.'
$left = "$program.01234567.old"
# Something else, such as a virus scanner, may hold the new file for a moment.
Wait-Until { try { Rename-Item $program (Split-Path $left -Leaf); $true } catch [IO.IOException] { $false } } 'The running program could not be renamed.'
Copy-Item $left $program
$new = Start-Process $program "--after-update $($old.Id)" -PassThru
Start-Sleep -Seconds 2
$new.Refresh()
Assert-That ($new.MainWindowHandle -eq 0) 'The new version did not wait for the old one.'
$null = $old.CloseMainWindow()
Wait-Until { $new.Refresh(); $new.MainWindowHandle -ne 0 } 'The new version opened no window.'
Assert-That (-not (Test-Path $left)) 'The old file was left behind.'
Assert-That ((Get-ItemPropertyValue $entry DisplayVersion) -eq $Version) 'The list of installed apps kept the old version.'

# With Veylo open, nothing is uninstalled.
$refused = Start-Process (Join-Path $folder 'unins000.exe') $quiet -PassThru -Wait
Assert-That ((Test-Path $program) -and $refused.ExitCode -ne 0) 'Veylo was uninstalled while it ran.'
$null = $new.CloseMainWindow()
Assert-That ($new.WaitForExit(10000)) 'The program did not close.'

# Uninstalling takes the registrations back and keeps the vault data.
if (-not (Test-Path $run)) { $null = New-Item $run }
Set-ItemProperty $run Veylo "`"$program`""
Assert-That (Test-Path (Join-Path $data 'settings.json')) 'The program saved no settings.'
Start-Process (Join-Path $folder 'unins000.exe') $quiet -Wait
Wait-Until { -not (Test-Path $folder) } "The folder was left: $((Get-ChildItem $folder -ErrorAction Ignore).Name -join ', ')"
Assert-That (-not (Test-Path $shortcut)) 'The entry in the Start menu was left.'
Assert-That (-not (Test-Path $desktop)) 'The icon on the desktop was left.'
Assert-That (-not (Test-Path $entry)) 'The entry in the list of installed apps was left.'
Assert-That ($null -eq (Get-ItemProperty $run).Veylo) 'The start at sign-in was left.'
Assert-That (Test-Path (Join-Path $data 'settings.json')) 'The data was erased without being asked.'

# What the uninstaller starts when the user chooses to delete the data too.
Install-Veylo
$account = Join-Path $data 'Accounts/0123456789abcdef'
$null = New-Item -ItemType Directory -Force $account
Set-Content (Join-Path $account 'vault.json') '{}'
$null = cmdkey /generic:AwAUI:Veylo.Desktop:refresh.0123456789abcdef /user:check /pass:made-up
$erasing = Start-Process $program '--clean-up --erase' -PassThru -Wait
Assert-That ($erasing.ExitCode -eq 0) "Erasing ended with $($erasing.ExitCode)."
Assert-That (-not (Test-Path $data)) 'Data was left.'
Assert-That (-not ((cmdkey /list) -match 'Veylo')) 'A saved sign-in was left.'
Start-Process (Join-Path $folder 'unins000.exe') $quiet -Wait
Wait-Until { -not (Test-Path $folder) } 'The second uninstall left the folder.'
Write-Host 'Installing, updating and uninstalling work.'
