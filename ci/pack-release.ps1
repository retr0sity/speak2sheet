# Turns finished builds into the files of a GitHub release:
#   Win_Build.zip, Linux_Build.zip   the whole app, for new users
#   Win_Update.zip                   what the app downloads to update itself, without the large speech model
# Usage: ci/pack-release.ps1 -Builds <folder with Win_Build and/or Linux_Build>
param([Parameter(Mandatory)][string]$Builds)

$ErrorActionPreference = 'Stop'
$tar = "$env:SystemRoot/System32/tar.exe"
$Builds = (Resolve-Path $Builds).Path

function Compress-Build([string]$zip, [string[]]$arguments) {
    $path = Join-Path $Builds $zip
    if (Test-Path $path) { Remove-Item $path }
    & $tar -a -c -f $path @arguments
    if ($LASTEXITCODE -ne 0) { throw "$zip could not be made" }
    '{0}  {1}  {2:n0} MB' -f (Get-FileHash $path).Hash.ToLower(), $zip, ((Get-Item $path).Length / 1e6)
}

foreach ($build in @(@{ Name = 'Win_Build'; Other = 'linux' }, @{ Name = 'Linux_Build'; Other = 'win' })) {
    $folder = Join-Path $Builds $build.Name
    if (-not (Test-Path $folder)) { continue }

    # Not for users: Unity's debug information and the speech engine of the other system
    Get-ChildItem $folder -Directory -Filter '*_DoNotShip' | Remove-Item -Recurse
    $engine = "$folder/Speak2Sheet_Data/StreamingAssets/$($build.Other)"
    if (Test-Path $engine) { Remove-Item $engine -Recurse }

    $models = @(Get-ChildItem "$folder/Speak2Sheet_Data/StreamingAssets/models" -Filter '*.gguf')
    if ($models.Count -eq 0) { throw "$($build.Name) has no speech model" }

    Compress-Build "$($build.Name).zip" @('-C', $Builds, $build.Name)
    if ($build.Name -ne 'Win_Build') { continue }

    # The list lets the app notice when a new version needs a model that the user does not have yet
    $list = Join-Path $Builds 'needed.txt'
    $models | ForEach-Object { "$($_.Length) Speak2Sheet_Data/StreamingAssets/models/$($_.Name)" } | Set-Content $list -Encoding ASCII
    Compress-Build 'Win_Update.zip' (@('--exclude', '*.gguf', '-C', $folder) + (Get-ChildItem $folder).Name + @('-C', $Builds, 'needed.txt'))
    Remove-Item $list
}
