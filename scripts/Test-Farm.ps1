<#
.SYNOPSIS
Checks that every web server is healthy and running the same version.
.EXAMPLE
.\Test-Farm.ps1 -Url http://web1, http://web2
#>
param([Parameter(Mandatory)][string[]]$Url)

$results = foreach ($server in $Url) {
    try {
        $health = Invoke-RestMethod "$server/health" -TimeoutSec 10
        [pscustomobject]@{ Server = $server; Status = $health.status; Version = $health.version }
    }
    catch {
        [pscustomobject]@{ Server = $server; Status = 'Failed'; Version = '' }
    }
}

$results | Format-Table -AutoSize | Out-String | Write-Host

$unhealthy = @($results | Where-Object Status -ne 'Healthy')
$versions = @($results | Select-Object -ExpandProperty Version -Unique)
if ($unhealthy.Count -gt 0) { Write-Host "$($unhealthy.Count) server(s) not healthy."; exit 1 }
if ($versions.Count -gt 1) { Write-Host "The servers are on different versions."; exit 1 }
Write-Host 'All servers are healthy and on the same version.'
exit 0
