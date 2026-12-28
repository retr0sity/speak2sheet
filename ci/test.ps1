# Runs the same checks as GitHub on this computer. With -Unity also runs the tests inside Unity,
# which takes longer and needs the project to be closed in the editor.
param([switch]$Unity)

$root = Split-Path $PSScriptRoot
$failed = @()

node "$PSScriptRoot/check-repo.js"
if ($LASTEXITCODE -ne 0) { $failed += 'repository check' }

dotnet test "$PSScriptRoot/LogicTests"
if ($LASTEXITCODE -ne 0) { $failed += 'logic tests' }

if ($Unity) {
    $project = Join-Path $root 'Speak2Sheet'
    $version = (Get-Content "$project/ProjectSettings/ProjectVersion.txt" -TotalCount 1) -replace 'm_EditorVersion: ', ''
    $folders = @("$env:ProgramFiles/Unity/Hub/Editor")
    $setting = "$env:APPDATA/UnityHub/secondaryInstallPath.json"
    if (Test-Path $setting) { $folders += Get-Content $setting -Raw | ConvertFrom-Json }
    $editor = $folders | Where-Object { $_ } | ForEach-Object { "$_/$version/Editor/Unity.exe" } | Where-Object { Test-Path $_ } | Select-Object -First 1

    if (-not $editor) { Write-Host "Unity $version is not installed"; $failed += 'Unity tests' }
    else {
        $results = Join-Path ([IO.Path]::GetTempPath()) 'speak2sheet-tests.xml'
        if (Test-Path $results) { Remove-Item $results }
        $arguments = "-batchmode -nographics -projectPath `"$project`" -runTests -testPlatform EditMode -testResults `"$results`" -logFile `"$results.log`""
        Start-Process $editor $arguments -Wait
        if (Test-Path $results) {
            $run = ([xml](Get-Content $results -Raw -Encoding UTF8)).'test-run'
            Write-Host "Unity: $($run.passed) of $($run.total) tests passed"
            if ($run.result -ne 'Passed') { $failed += 'Unity tests' }
        }
        else { Write-Host "Unity did not run the tests. Is the project open? See $results.log"; $failed += 'Unity tests' }
    }
}

if ($failed) { Write-Host "FAILED: $($failed -join ', ')" -ForegroundColor Red; exit 1 }
Write-Host 'Everything passed' -ForegroundColor Green
