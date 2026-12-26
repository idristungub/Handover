<#
.SYNOPSIS
Copies a published build to each web server in turn, so the others keep the website running.
.DESCRIPTION
IIS stops the website while a file called app_offline.htm is in its folder, which also unlocks the files.
If a server is not healthy after the copy, its old files are put back and the remaining servers are left alone.
.PARAMETER ServerList
A CSV file with the columns Folder and Url, one row for each server.
.EXAMPLE
.\Deploy-Farm.ps1 -Build .\publish -ServerList .\servers.csv -Version 1.1.0
#>
param(
    [Parameter(Mandatory)][string]$Build,
    [Parameter(Mandatory)][string]$ServerList,
    [Parameter(Mandatory)][string]$Version,
    [int]$WaitSeconds = 60
)

$ErrorActionPreference = 'Stop'

function Copy-Site([string]$From, [string]$To) {
    # /MIR also removes files that are no longer needed, so never point it at the wrong folder.
    robocopy $From $To /MIR /XF app_offline.htm /R:5 /W:2 /NFL /NDL /NJH /NJS /NP | Out-Null
    # Robocopy uses 0 to 7 for success and 8 or more for failure.
    if ($LASTEXITCODE -ge 8) { throw "Copying to $To failed (robocopy code $LASTEXITCODE)." }
}

function Wait-Healthy([string]$Url, [string]$ExpectedVersion) {
    $giveUpAt = (Get-Date).AddSeconds($WaitSeconds)
    while ((Get-Date) -lt $giveUpAt) {
        try {
            $health = Invoke-RestMethod "$Url/health" -TimeoutSec 5
            if ($health.status -eq 'Healthy' -and (-not $ExpectedVersion -or $health.version -eq $ExpectedVersion)) { return $true }
        }
        catch { } # Not ready yet.
        Start-Sleep -Seconds 1
    }
    return $false
}

function Set-Offline([string]$Folder) {
    Set-Content (Join-Path $Folder 'app_offline.htm') '<p>Handover is being updated. Please try again in a minute.</p>'
    Start-Sleep -Seconds 2 # Gives IIS time to stop the website and let go of its files.
}

function Set-Online([string]$Folder) { Remove-Item (Join-Path $Folder 'app_offline.htm') -Force }

if (-not (Test-Path (Join-Path $Build 'Handover.Web.dll'))) { throw "$Build does not contain a published build of Handover." }
$servers = @(Import-Csv $ServerList)
foreach ($server in $servers) {
    # Stops a mistake in the list from wiping some other folder.
    if (-not (Test-Path (Join-Path $server.Folder 'Handover.Web.dll'))) { throw "$($server.Folder) is not a Handover website." }
}

foreach ($server in $servers) {
    $folder = $server.Folder
    $backup = Join-Path ([IO.Path]::GetTempPath()) "handover-$([guid]::NewGuid().ToString('N'))"
    Write-Host "$($server.Url): updating"
    Copy-Site $folder $backup

    $problem = $null
    try {
        Set-Offline $folder
        Copy-Site $Build $folder
        Set-Online $folder
        if (-not (Wait-Healthy $server.Url $Version)) { $problem = "not healthy on version $Version after $WaitSeconds seconds" }
    }
    catch { $problem = $_.Exception.Message }

    if ($problem) {
        Write-Host "$($server.Url): $problem. Putting the old version back."
        Set-Offline $folder
        Copy-Site $backup $folder
        Set-Online $folder
        if (Wait-Healthy $server.Url '') { Write-Host "$($server.Url): old version is running again." }
        else { Write-Host "$($server.Url): STILL NOT HEALTHY. The backup is in $backup" ; exit 2 }
        Remove-Item $backup -Recurse -Force
        exit 1
    }

    Remove-Item $backup -Recurse -Force
    Write-Host "$($server.Url): done"
}

Write-Host "All $($servers.Count) server(s) are on version $Version."
exit 0
