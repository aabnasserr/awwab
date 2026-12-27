# Tries the built exe on this machine: takes a picture of every window, then installs it, checks what the
# installation left, and removes it. Meant for GitHub's Windows machines.
param([Parameter(Mandatory)] [string] $Exe, [Parameter(Mandatory)] [string] $Shots)
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path
New-Item -ItemType Directory -Force $Shots | Out-Null
$Shots = (Resolve-Path $Shots).Path
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
try { Set-DisplayResolution -Width 1600 -Height 1200 -Force } catch { Write-Host "Keeping the screen size: $_" }

function Save-Screen($name) {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = [System.Drawing.Bitmap]::new($b.Width, $b.Height)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
    $bmp.Save("$Shots/$name.png")
}
# Start-Process -Wait would also wait for the installed copy, which stays open.
function Run-ToEnd($file, $arguments) {
    $p = [System.Diagnostics.Process]::Start($file, $arguments)
    if (-not $p.WaitForExit(60000)) { throw "FAILED: $file $arguments did not finish" }
}
function Assert($what, $ok) { if ($ok) { Write-Host "ok   $what" } else { throw "FAILED: $what" } }

foreach ($state in 'peek', 'adhan', 'iqama', 'reminder', 'adhkar', 'panel-morning', 'panel-evening', 'settings-0', 'settings-1', 'settings-2', 'settings-3') {
    $p = Start-Process $Exe "--demo $state" -PassThru
    Start-Sleep 6
    Assert "$state is showing" (-not $p.HasExited)
    Save-Screen $state
    Stop-Process $p
}

$dir = "$env:LOCALAPPDATA\Programs\Awwab"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$apps = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Awwab'

# A copy from before the app was renamed, with settings to take over.
$old = "$env:LOCALAPPDATA\Programs\Salah"
New-Item -ItemType Directory -Force $old, "$env:APPDATA\Salah" | Out-Null
Set-Content "$old\Salah.exe" 'old'
Set-Content "$env:APPDATA\Salah\settings.json" '{"HijriOffset":1,"AutoLocation":false}'

Run-ToEnd $Exe ''
Start-Sleep 8
Assert 'the installed copy is running' (Get-Process Awwab -ErrorAction SilentlyContinue | Where-Object Path -eq "$dir\Awwab.exe")
Assert 'it starts with Windows' ((Get-ItemProperty $run).Awwab -like "*$dir\Awwab.exe*")
Assert 'it is listed in Installed apps' ((Get-ItemProperty $apps).DisplayVersion -eq '3.1.0')
foreach ($place in 'Programs', 'DesktopDirectory') {
    Assert "it has a shortcut in $place" (Test-Path "$([Environment]::GetFolderPath($place))\أوّاب.lnk")
}
Assert 'the old copy is gone' (-not (Test-Path $old))
Assert 'the old settings came along' ((Get-Content "$env:APPDATA\Awwab\settings.json" | ConvertFrom-Json).HijriOffset -eq 1)
Save-Screen 'installed'

# Opening it again shows the panel of the copy that is already running.
Start-Process "$dir\Awwab.exe"
Start-Sleep 3
Assert 'only one copy is running' (@(Get-Process Awwab).Count -eq 1)
Save-Screen 'opened-again'

# The first run downloads the adhan and the iqama. archive.org can be slow or down, so this only warns.
$audio = "$env:APPDATA\Awwab\adhan"
for ($i = 0; $i -lt 40 -and -not ((Test-Path "$audio\khoja.mp3") -and (Test-Path "$audio\iqama.mp3")); $i++) { Start-Sleep 3 }
if ((Test-Path "$audio\khoja.mp3") -and (Test-Path "$audio\iqama.mp3")) { Write-Host 'ok   the adhan and iqama were downloaded' }
else { Write-Host '::warning::The recordings did not arrive within two minutes' }
Assert 'it is still running' (Get-Process Awwab -ErrorAction SilentlyContinue)

Run-ToEnd "$dir\Awwab.exe" '--uninstall --quiet'
Start-Sleep 5
Assert 'uninstalling removed it' (-not (Test-Path "$dir\Awwab.exe") -and -not (Test-Path $apps) -and -not (Get-ItemProperty $run).Awwab)
