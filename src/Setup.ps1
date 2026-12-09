# Xifez - installieren, aktualisieren, deinstallieren. Keine Fragen, keine Adminrechte.
param(
    [string]$Origin = '',     # entpackter Download-Ordner, wird nach Erfolg aufgeraeumt
    [string]$Temp = '',       # Kopie im Temp-Ordner, wird am Schluss geloescht
    [switch]$Update,
    [switch]$Uninstall,
    [switch]$Quiet            # fuer den automatischen Test: keine Meldungsfenster
)
$ErrorActionPreference = 'Stop'
$Name      = 'Xifez'
$Dir       = Join-Path $env:LOCALAPPDATA "Programs\$Name"
$Data      = Join-Path $env:LOCALAPPDATA $Name
$Exe       = Join-Path $Dir 'Xifez.exe'
$Key       = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\loaleoXifez'
$RunKey    = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$Links     = @('Programs', 'Desktop') | ForEach-Object { Join-Path ([Environment]::GetFolderPath($_)) "$Name.lnk" }
$SrcFiles  = 'App.cs', 'Acts.cs', 'Rules.cs', 'Zeiten.cs', 'Bridge.cs', 'erweiterung/manifest.json', 'erweiterung/background.js', 'erweiterung/icon.png', 'Setup.ps1', 'xifez.png', 'gesicht.png', 'xifez.ico', 'seiten.txt'
$ZipFiles  = @('Install.cmd', 'README.md') + ($SrcFiles | ForEach-Object { "src/$_" })

# Vor 1.2 hiess die App "Kreuz": Einstellungen mitnehmen, alte App entfernen
function Move-OldApp {
    $oldDir = Join-Path $env:LOCALAPPDATA 'Programs\Kreuz'
    $oldData = Join-Path $env:LOCALAPPDATA 'Kreuz'
    $oldExe = Join-Path $oldDir 'Kreuz.exe'
    if (-not (Test-Path -LiteralPath $oldExe)) { return }
    Get-Process -Name 'Kreuz' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $oldExe } | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 500
    if ((Test-Path -LiteralPath $oldData) -and -not (Test-Path -LiteralPath $Data)) { Copy-Item -LiteralPath $oldData -Destination $Data -Recurse -Force }
    if (Get-ItemProperty -Path $RunKey -Name 'Kreuz' -ErrorAction SilentlyContinue) {
        Set-ItemProperty -Path $RunKey -Name $Name -Value "`"$Exe`" --still"
        Remove-ItemProperty -Path $RunKey -Name 'Kreuz' -ErrorAction SilentlyContinue
    }
    foreach ($f in 'Programs', 'Desktop') { Remove-Retry (Join-Path ([Environment]::GetFolderPath($f)) 'Kreuz.lnk') }
    Remove-Item -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\loaleoKreuz' -Recurse -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $Data) { Remove-Retry $oldData -Recurse }
    Remove-Retry $oldDir -Recurse
}

function Show-Error([string]$Text) {
    if ($Quiet) { Write-Output $Text; return }
    Add-Type -AssemblyName System.Windows.Forms
    [void][System.Windows.Forms.MessageBox]::Show($Text, $Name)
}

function Stop-App {
    Get-Process -Name 'Xifez' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $Exe } | ForEach-Object {
        $_ | Stop-Process -Force -ErrorAction SilentlyContinue
        try { [void]$_.WaitForExit(5000) } catch { }
    }
}

function Remove-Retry([string]$Path, [switch]$Recurse) {
    for ($i = 0; $i -lt 10 -and (Test-Path -LiteralPath $Path); $i++) {
        try { Remove-Item -LiteralPath $Path -Force -Recurse:$Recurse -ErrorAction Stop } catch { Start-Sleep -Seconds 1 }
    }
}

# nur unsere eigenen Temp-Ordner loeschen
function Remove-Temp {
    if (-not $Temp) { return }
    $full = [IO.Path]::GetFullPath($Temp).TrimEnd('\')
    $leaf = Split-Path $full -Leaf
    if ($leaf -notlike 'Xifez-Setup-*' -and $leaf -notlike 'Xifez-Update-*') { return }
    Set-Location $env:SystemRoot
    Remove-Retry $full -Recurse
}

function Build-App {
    $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    if (-not (Test-Path -LiteralPath "$fw\csc.exe")) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
    $new = Join-Path $Dir 'Xifez.new.exe'
    $opt = @('/nologo', '/target:winexe', '/optimize+', '/codepage:65001', "/win32icon:$Dir\xifez.ico", "/out:$new", "/lib:$fw\WPF",
             '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:Microsoft.CSharp.dll',
             '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll',
             '/r:UIAutomationClient.dll', '/r:UIAutomationTypes.dll', '/r:WindowsBase.dll',
             "$Dir\App.cs", "$Dir\Acts.cs", "$Dir\Rules.cs", "$Dir\Zeiten.cs", "$Dir\Bridge.cs")
    $out = & "$fw\csc.exe" $opt
    if ($LASTEXITCODE -ne 0) { throw (@($out | Where-Object { $_ -match 'error' }) | Select-Object -First 1) }
    Stop-App
    Remove-Retry $Exe
    Move-Item -LiteralPath $new -Destination $Exe -Force
}

# ZIP am Inhalt erkennen: nur Dateien von Xifez, sonst nichts
function Test-XifezZip([string]$Path) {
    try {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $z = [IO.Compression.ZipFile]::OpenRead($Path)
        try { $n = @($z.Entries | ForEach-Object { $_.FullName -replace '\\', '/' } | Where-Object { -not $_.EndsWith('/') }) } finally { $z.Dispose() }
        return ($n -contains 'Install.cmd') -and ($n -contains 'src/Acts.cs') -and (@($n | Where-Object { ($ZipFiles + 'src/kreuz.png' + 'src/kreuz.ico') -notcontains $_ }).Count -eq 0)
    } catch { return $false }
}

function Clear-Download {
    if (-not $Origin) { return }
    $root = [IO.Path]::GetFullPath($Origin).TrimEnd('\')
    if (Test-Path -LiteralPath "$root\.git") { return }              # Quellcode-Ordner
    $downloads = Join-Path $env:USERPROFILE 'Downloads'
    $never = @($env:USERPROFILE, $downloads, [Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('MyDocuments')) |
             Where-Object { $_ } | ForEach-Object { $_.TrimEnd('\') }
    foreach ($f in $ZipFiles) { Remove-Retry (Join-Path $root ($f -replace '/', '\')) }
    foreach ($d in "$root\src\erweiterung", "$root\src", $root) {
        if ($d.Length -le 3 -or $never -contains $d -or -not (Test-Path -LiteralPath $d)) { continue }
        if (@(Get-ChildItem -LiteralPath $d -Force).Count -eq 0) { Remove-Retry $d }
    }
    foreach ($d in @($root, (Split-Path $root -Parent), $downloads) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -Unique) {
        Get-ChildItem -LiteralPath $d -Filter '*.zip' -File -ErrorAction SilentlyContinue |
            Where-Object { Test-XifezZip $_.FullName } | ForEach-Object { Remove-Retry $_.FullName }
    }
    if ($root.Length -gt 3 -and $never -notcontains $root -and (Test-Path -LiteralPath $root) -and @(Get-ChildItem -LiteralPath $root -Force).Count -eq 0) { Remove-Retry $root }
}

if ($Uninstall) {
    Set-Location $env:SystemRoot
    Stop-App
    $Links | ForEach-Object { Remove-Retry $_ }
    Remove-ItemProperty -Path $RunKey -Name $Name -ErrorAction SilentlyContinue
    Remove-Item -Path $Key -Recurse -ErrorAction SilentlyContinue
    Remove-Retry $Data -Recurse
    Remove-Retry $Dir -Recurse
    # gemeinsame Zeiten mit Etsik: nur weg, wenn Etsik nicht installiert ist
    if (-not (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Programs\Etsik\etsik.exe'))) { Remove-Retry (Join-Path $env:LOCALAPPDATA 'loaleo\zeiten.ini') }
    exit 0
}

try {
    New-Item -ItemType Directory -Path $Dir, (Join-Path $Dir 'erweiterung') -Force | Out-Null
    foreach ($f in $SrcFiles) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $f) -Destination (Join-Path $Dir $f) -Force }
    Get-ChildItem -LiteralPath $Dir -File -Recurse | Unblock-File
    Build-App
    Move-OldApp

    $shell = New-Object -ComObject WScript.Shell
    foreach ($l in $Links) {
        if ($Update -and -not (Test-Path -LiteralPath $l)) { continue }   # geloeschte Verknuepfung bleibt geloescht
        $s = $shell.CreateShortcut($l)
        $s.TargetPath = $Exe; $s.WorkingDirectory = $Dir; $s.IconLocation = "$Exe,0"
        $s.Save()
    }

    $version = [regex]::Match((Get-Content -LiteralPath "$Dir\App.cs" -Raw), 'const string Version = "([0-9.]+)"').Groups[1].Value
    New-Item -Path $Key -Force | Out-Null
    $ps = "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
    $props = @{
        DisplayName = $Name; DisplayVersion = $version; Publisher = 'loaleo'; DisplayIcon = "$Exe,0"; InstallLocation = $Dir
        UninstallString = "`"$ps`" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$Dir\Setup.ps1`" -Uninstall"
    }
    foreach ($p in $props.GetEnumerator()) { Set-ItemProperty -Path $Key -Name $p.Key -Value $p.Value }
    foreach ($p in 'NoModify', 'NoRepair') { Set-ItemProperty -Path $Key -Name $p -Value 1 -Type DWord }

    Start-Process -FilePath $Exe -WorkingDirectory $Dir
} catch {
    Show-Error "Xifez konnte nicht installiert werden.`n`n$($_.Exception.Message)"
    Remove-Temp
    exit 1
}
try { Clear-Download } catch { }
try { Remove-Temp } catch { }
exit 0
