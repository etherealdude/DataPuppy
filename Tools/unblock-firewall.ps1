# Undoes the browsers-only script: every app gets its internet access back,
# except the ones you switched off in DataPuppy, which stay off.

$ErrorActionPreference = 'Stop'

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
    Start-Process powershell.exe -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    exit
}

$group  = 'Browsers Only'
$puppy  = 'DataPuppy', 'DataHound'      # DataHound was DataPuppy's first name
$folder = Join-Path $env:ProgramData 'BrowsersOnly'
$backup = Join-Path $folder 'firewall-backup.wfw'
$safety = Join-Path $folder 'before-unblock.wfw'

function Get-PuppyRules {
    foreach ($g in $puppy) { Get-NetFirewallRule -Group $g -ErrorAction SilentlyContinue }
}

function Unblock-Everything {
    # Remember what is switched off in DataPuppy. Its "allow" rules were only needed while the block was on.
    $keep = @(foreach ($r in Get-PuppyRules) {
        if ("$($r.Action)" -ne 'Block' -or "$($r.Enabled)" -ne 'True') { continue }
        @{
            DisplayName = $r.DisplayName
            Description = $r.Description
            Group       = $r.Group
            Direction   = "$($r.Direction)"
            Action      = 'Block'
            Profile     = 'Any'
            Program     = ($r | Get-NetFirewallApplicationFilter).Program
            Service     = ($r | Get-NetFirewallServiceFilter).Service
        }
    })

    if (-not (Test-Path $folder)) { New-Item -ItemType Directory -Path $folder | Out-Null }
    if (Test-Path $safety) { Remove-Item $safety }
    netsh advfirewall export "$safety" | Out-Null
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $safety)) { throw 'Could not save a safety copy. Nothing was changed.' }

    try {
        $hadBackup = Test-Path $backup
        if ($hadBackup) {
            netsh advfirewall import "$backup" | Out-Null
            if ($LASTEXITCODE -ne 0) { throw 'Windows would not load the firewall backup.' }
        }
        Get-NetFirewallRule -Group $group -ErrorAction SilentlyContinue | Remove-NetFirewallRule

        foreach ($p in Get-NetFirewallProfile) {
            if ("$($p.DefaultOutboundAction)" -eq 'Block') { Set-NetFirewallProfile -Name $p.Name -DefaultOutboundAction Allow }
        }

        Get-PuppyRules | Remove-NetFirewallRule
        foreach ($rule in $keep) { New-NetFirewallRule @rule | Out-Null }
    } catch {
        Write-Host 'Something failed, so I am putting the firewall back as it was a moment ago.' -ForegroundColor Red
        netsh advfirewall import "$safety" | Out-Null
        throw
    }

    if ($hadBackup) { Remove-Item $backup }    # so the block script takes a fresh one next time
    Write-Host "`nDone. Everything can get online again." -ForegroundColor Green
    if (-not $hadBackup) { Write-Host 'There was no backup to restore, so I removed the block directly.' }
    $names = @($keep | ForEach-Object { if ($_.Service -and $_.Service -ne 'Any') { $_.Service } else { Split-Path $_.Program -Leaf } } | Sort-Object -Unique)
    if ($names.Count -gt 0) { Write-Host "Still switched off in DataPuppy: $($names -join ', ')" -ForegroundColor Yellow }
}

try {
    Write-Host 'This gives every app its internet access back, apart from the ones switched off in DataPuppy.'
    if ((Read-Host 'Type YES to continue') -eq 'YES') { Unblock-Everything } else { Write-Host 'Cancelled. Nothing was changed.' }
} catch {
    Write-Host "Error: $($_.Exception.Message)" -ForegroundColor Red
}
Read-Host 'Press Enter to close' | Out-Null
