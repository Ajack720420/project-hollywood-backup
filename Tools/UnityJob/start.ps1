# Starts a Unity job script detached from whatever launched it, so the job keeps going if the Claude session dies.
#   powershell -File Tools/UnityJob/start.ps1 fh-chain.sh <label> <steps...>
param([Parameter(Mandatory = $true)][string]$Script, [Parameter(ValueFromRemainingArguments = $true)][string[]]$Rest)
$path = Join-Path $PSScriptRoot $Script
$arguments = @("`"$path`"") + $Rest
Start-Process -FilePath "C:\Program Files\Git\bin\bash.exe" -ArgumentList $arguments -WindowStyle Hidden
Write-Output "started $Script $Rest"
