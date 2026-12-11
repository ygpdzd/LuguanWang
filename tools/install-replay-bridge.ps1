param(
  [string]$HearthstoneDir = 'D:\xxxy\Hearthstone'
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\ReplayBridge\ReplayBridge.csproj'
dotnet build $project -c Release -p:HearthstoneDir=$HearthstoneDir
$target = Join-Path $HearthstoneDir 'BepInEx\plugins\LuguanWang.ReplayBridge.dll'
Copy-Item (Join-Path $PSScriptRoot '..\ReplayBridge\bin\Release\net472\LuguanWang.ReplayBridge.dll') $target -Force
Write-Host "Installed $target"
