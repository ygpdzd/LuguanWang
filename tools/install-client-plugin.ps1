param(
  [string]$HearthstoneDir = 'D:\xxxy\Hearthstone'
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\HearthstonePlugin\LuguanWang.BepInEx.csproj'
dotnet build $project -c Release -p:HearthstoneDir=$HearthstoneDir
$source = Join-Path $PSScriptRoot '..\HearthstonePlugin\bin\Release\net472\LuguanWang.BepInEx.dll'
$targetDir = Join-Path $HearthstoneDir 'BepInEx\plugins'
New-Item -ItemType Directory -Force $targetDir | Out-Null
Copy-Item $source (Join-Path $targetDir 'LuguanWang.BepInEx.dll') -Force
New-Item -ItemType Directory -Force (Join-Path $targetDir 'LuguanWang\Assets') | Out-Null
Copy-Item (Join-Path $PSScriptRoot '..\Assets\wood.png') (Join-Path $targetDir 'LuguanWang\Assets\wood.png') -Force
Copy-Item (Join-Path $PSScriptRoot '..\Assets\goldbtn.png') (Join-Path $targetDir 'LuguanWang\Assets\goldbtn.png') -Force
Write-Host "Installed $targetDir\LuguanWang.BepInEx.dll"
