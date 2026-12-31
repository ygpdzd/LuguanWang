param(
  [string]$HearthstoneDir = 'D:\xxxy\Hearthstone'
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\HearthstonePlugin\LuguanWang.BepInEx.csproj'
$targetDir = Join-Path $HearthstoneDir 'BepInEx\plugins'
$target = Join-Path $targetDir 'LuguanWang.BepInEx.dll'
if (!(Test-Path -LiteralPath (Join-Path $HearthstoneDir 'BepInEx\core\BepInEx.dll'))) {
  throw 'BepInEx is missing from the selected Hearthstone directory.'
}
dotnet build $project -c Release "-p:HearthstoneDir=$HearthstoneDir"
if ($LASTEXITCODE -ne 0) { throw 'Client plugin build failed. Installation cancelled.' }
$source = Join-Path $PSScriptRoot '..\HearthstonePlugin\bin\Release\net472\LuguanWang.BepInEx.dll'
$hash = (Get-FileHash -LiteralPath $source).Hash
if (Get-Process -Name Hearthstone,HearthstoneBeta -ErrorAction SilentlyContinue) {
  throw 'Close Hearthstone before replacing the client plugin.'
}
New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
if ((Test-Path -LiteralPath $target) -and (Get-FileHash -LiteralPath $target).Hash -eq $hash) {
  Write-Host "Already installed: $target"
  return
}
$staging = "$target.$([guid]::NewGuid().ToString('N')).tmp"
try {
  Copy-Item -LiteralPath $source -Destination $staging
  if ((Get-FileHash -LiteralPath $staging).Hash -ne $hash) { throw 'Staged DLL hash mismatch.' }
  if (Test-Path -LiteralPath $target) {
    $backup = "$target.$(Get-Date -Format yyyyMMddHHmmssfff).bak"
    [System.IO.File]::Replace($staging, $target, $backup)
    Write-Host "Backup: $backup"
  } else {
    Move-Item -LiteralPath $staging -Destination $target
  }
  Write-Host "Installed: $target SHA256=$hash"
} finally {
  if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging }
}
