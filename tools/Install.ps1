<#
Installs Keyboard Light to Program Files with a Start menu shortcut, an entry in Settings > Apps
and a scheduled task that lets it start with admin rights without a prompt. Run again to update. -Uninstall removes all
of that and keeps your settings and designs.
Uses the ready-made app next to it if there is one (the release download), and otherwise builds from source.
#>
param([switch]$Uninstall, [string]$Source, [string]$User)
$ErrorActionPreference = 'Stop'
$target = Join-Path $env:ProgramFiles 'KeyboardLight'
$shortcut = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\Keyboard Light.lnk'
$appKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\KeyboardLight'
$tasks = 'KeyboardLight', 'KeyboardLight at sign-in'
$me = [Security.Principal.WindowsIdentity]::GetCurrent()
$admin = ([Security.Principal.WindowsPrincipal]$me).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $admin) {
    $extra = '-Uninstall'
    if (-not $Uninstall) {
        $build = Join-Path $PSScriptRoot '..\app'
        if (-not (Test-Path (Join-Path $build 'KeyboardLight.exe'))) {
            if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Building from source needs the .NET 10 SDK. Or download the ready-made release instead.' }
            $build = Join-Path $PSScriptRoot '..\artifacts\publish'
            Write-Host 'Building...'
            if (Test-Path $build) { Remove-Item $build -Recurse -Force } # our own build output; stale files must not be installed
            dotnet publish (Join-Path $PSScriptRoot '..\src\KeyboardLight.App') -c Release -r win-x64 --self-contained false -o $build -v q --nologo
            if ($LASTEXITCODE -ne 0) { throw 'The build failed, so nothing was installed.' }
        }
        $extra = "-Source `"$((Resolve-Path $build).Path)`""
    }
    $p = Start-Process powershell.exe -Verb RunAs -PassThru -Wait -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" $extra -User `"$($me.Name)`""
    if ($p.ExitCode -ne 0) { throw 'Installation did not finish.' }
    if ($Uninstall) { Write-Host 'Uninstalled. Your settings and designs were kept in %AppData%\KeyboardLight.' }
    else {
        Write-Host 'Installed. Starting Keyboard Light; you can also find it in the Start menu.'
        Start-Process (Join-Path $target 'KeyboardLight.exe')
    }
    return
}

try {
    if ($User -and $User -ne $me.Name) { throw "Please approve the prompt as $User, not as another account." }
    if (-not $Uninstall -and -not $Source) { throw 'Run Install.cmd from a normal, non-admin window.' }

    # Close a running copy so its files can be replaced and the lights are handed back.
    $exe = Join-Path $target 'KeyboardLight.exe'
    if (Get-Process KeyboardLight -ErrorAction SilentlyContinue) {
        $quitter = if ($Source) { Join-Path $Source 'KeyboardLight.exe' } else { $exe }
        if (Test-Path $quitter) { Start-Process $quitter '--quit' -Wait }
        Get-Process KeyboardLight -ErrorAction SilentlyContinue | Wait-Process -Timeout 20
    }

    if ($Uninstall) {
        foreach ($t in $tasks) { Unregister-ScheduledTask -TaskName $t -Confirm:$false -ErrorAction SilentlyContinue }
        if (Test-Path $shortcut) { Remove-Item $shortcut }
        if (Test-Path $appKey) { Remove-Item $appKey -Recurse }
        if (Test-Path $target) { Remove-Item $target -Recurse -Force }
        exit 0
    }

    if (-not (Test-Path (Join-Path $Source 'KeyboardLight.exe'))) { throw 'The build is incomplete, so nothing was changed.' }
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    Copy-Item $Source $target -Recurse
    Copy-Item $PSCommandPath (Join-Path $target 'Uninstall.ps1')
    # Files from a downloaded zip are marked as coming from the web, which can stop the launch task from starting them.
    Get-ChildItem $target -Recurse -File | Unblock-File
    $link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
    $link.TargetPath = $exe
    $link.WorkingDirectory = $target
    $link.Save()

    if (-not (Test-Path $appKey)) { New-Item $appKey | Out-Null }
    $entry = @{
        DisplayName = 'Keyboard Light'; DisplayIcon = $exe; InstallLocation = $target
        DisplayVersion = (Get-Item $exe).VersionInfo.FileVersion -replace '\.0$', ''
        UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$target\Uninstall.ps1`" -Uninstall"
    }
    foreach ($k in $entry.Keys) { Set-ItemProperty $appKey $k $entry[$k] }
    foreach ($k in 'NoModify', 'NoRepair') { Set-ItemProperty $appKey $k 1 -Type DWord }
    $size = [int]((Get-ChildItem $target -Recurse -File | Measure-Object Length -Sum).Sum / 1KB)
    Set-ItemProperty $appKey 'EstimatedSize' $size -Type DWord

    $p = Start-Process $exe '--install-tasks' -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw 'The launch task could not be created.' }
    exit 0
}
catch {
    Write-Host $_ -ForegroundColor Red
    Read-Host 'Press Enter to close'
    exit 1
}
