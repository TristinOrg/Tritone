#Requires -Version 7.4
param(
    [Parameter(Mandatory)]
    [string] $UnityPath
)

$ErrorActionPreference = 'Stop'
$unity = (Resolve-Path -LiteralPath $UnityPath).Path
$node = (Get-Command node.exe -CommandType Application | Select-Object -First 1).Source
$root = Split-Path -Parent $PSScriptRoot
$id = [guid]::NewGuid().ToString('N')
$run = Join-Path ([System.IO.Path]::GetTempPath()) "TritoneSceneTests-$id"
$project = Join-Path $run 'Project'
$saveRoot = Join-Path $env:USERPROFILE 'AppData/LocalLow/TritoneSceneTests'
$results = Join-Path $run 'PlayMode.xml'
$services = @()

function Invoke-SceneEditor([string] $Stage, [string[]] $Options) {
    $log = Join-Path $run "$Stage.log"
    $arguments = @('-batchmode', '-nographics', '-projectPath', ('"{0}"' -f $project), '-logFile', ('"{0}"' -f $log))
    $editor = Start-Process -FilePath $unity -ArgumentList ($arguments + $Options) -WindowStyle Hidden -Wait -PassThru
    if (($Stage -eq 'Setup' -and $editor.ExitCode -ne 0) -or
        ($Stage -eq 'PlayMode' -and !(Test-Path -LiteralPath $results))) {
        if (Test-Path -LiteralPath $log) {
            Get-Content -LiteralPath $log -Tail 30 | Out-Host
        }
        throw "Unity $Stage failed or returned no results (exit $($editor.ExitCode)). See $log"
    }
    return $editor.ExitCode
}

function Remove-SceneDirectory([string] $Parent, [string] $Name) {
    $target = Join-Path $Parent $Name
    if (!(Test-Path -LiteralPath $target -PathType Container)) { return }
    $directory = Get-Item -LiteralPath $target -Force
    if ($directory.LinkType -or $directory.Parent.FullName -ne [System.IO.Path]::GetFullPath($Parent) -or $directory.Name -ne $Name) {
        throw "Unexpected test directory '$target'."
    }
    Remove-Item -LiteralPath $directory.FullName -Recurse -Force
}

New-Item -ItemType Directory -Path $run | Out-Null
Write-Host "Scene test logs and results will be kept in $run"
try {
    foreach ($folder in 'Assets', 'Packages', 'ProjectSettings') {
        New-Item -ItemType Directory -Path (Join-Path $project $folder) | Out-Null
    }
    Copy-Item -LiteralPath "$PSScriptRoot/TestProject/ProjectSettings/ProjectVersion.txt" -Destination "$project/ProjectSettings"
    $manifest = Get-Content -LiteralPath "$PSScriptRoot/TestProject/Packages/manifest.json" -Raw | ConvertFrom-Json
    $manifest.dependencies.'com.tristinwen.tritone' = 'file:' + $root.Replace('\', '/')
    $manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath "$project/Packages/manifest.json" -Encoding utf8

    & "$PSScriptRoot/Prepare-Sample.ps1" -ProjectPath $project
    $sample = Join-Path $project 'Assets/AfterHours'
    $tests = New-Item -ItemType Directory -Path "$sample/Tests/PlayMode"
    Get-ChildItem -LiteralPath "$PSScriptRoot/SceneTests" -File |
        Where-Object { $_.Extension -in '.cs', '.asmdef' } |
        Copy-Item -Destination $tests.FullName

    @"
using UnityEditor;

namespace AfterHours.Editor
{
    public static class TritoneSmokeSetup
    {
        public static void Run()
        {
            PlayerSettings.companyName = "TritoneSceneTests";
            PlayerSettings.productName = "$id";
            AfterHoursSceneSetup.RegisterSampleScenes();
            AfterHoursPlayModePreparation.PrepareProviders();
            AssetDatabase.SaveAssets();
        }
    }
}
"@ | Set-Content -LiteralPath "$sample/Editor/TritoneSmokeSetup.cs" -Encoding utf8

    Write-Host 'Preparing scenes, Addressables and local bundles...'
    Invoke-SceneEditor 'Setup' @('-executeMethod', 'AfterHours.Editor.TritoneSmokeSetup.Run', '-quit') | Out-Null

    $environment = @{
        AFTER_HOURS_RELAY_PORT = '27831'
        AFTER_HOURS_CONTENT_PORT = '27832'
        AFTER_HOURS_CONTENT_ROOT = Join-Path $project 'ContentBuilds/AfterHours/Current'
        AFTER_HOURS_CORRUPT_FIRST_BUNDLE = '0'
    }
    foreach ($name in 'relay', 'content-host') {
        $log = Join-Path $run "$name.log"
        $errors = Join-Path $run "$name.err"
        $options = @{
            FilePath = $node
            ArgumentList = "Assets/AfterHours/LocalServices/$name.js"
            WorkingDirectory = $project
            WindowStyle = 'Hidden'
            Environment = $environment
            RedirectStandardOutput = $log
            RedirectStandardError = $errors
            PassThru = $true
        }
        $service = Start-Process @options
        $services += $service
        $deadline = [DateTime]::UtcNow.AddSeconds(15)
        while (!(Select-String -LiteralPath $log -SimpleMatch 'listening on' -Quiet)) {
            if ($service.HasExited -or [DateTime]::UtcNow -ge $deadline) {
                throw "The $name service did not start. Check ports 27831 and 27832 and see $errors."
            }
            Start-Sleep -Milliseconds 100
        }
    }

    Write-Host 'Running all 25 feature scenes...'
    $code = Invoke-SceneEditor 'PlayMode' @('-runTests', '-testPlatform', 'PlayMode',
        '-testFilter', 'AfterHours.Tests.PlayMode', '-testResults', ('"{0}"' -f $results))
    $report = [xml](Get-Content -LiteralPath $results -Raw)
    $summary = $report.'test-run'
    foreach ($case in $report.SelectNodes('//test-case')) {
        Write-Host "$($case.result)  $($case.name)"
        if ($case.failure) {
            Write-Host $case.failure.message.InnerText
            Write-Host $case.failure.'stack-trace'.InnerText
        }
    }
    Write-Host "$($summary.passed)/$($summary.total) passed, $($summary.failed) failed, $($summary.skipped) skipped. See $results"
    if ($code -ne 0 -or $summary.result -ne 'Passed' -or $summary.total -ne 25 -or $summary.passed -ne 25) {
        throw "The scene suite must pass all 25 cases (Unity exit $code)."
    }
}
finally {
    foreach ($service in $services) {
        if (!$service.HasExited) {
            Stop-Process -InputObject $service -Force -ErrorAction SilentlyContinue
            $service.WaitForExit()
        }
        $service.Dispose()
    }
    Remove-SceneDirectory $run 'Project'
    Remove-SceneDirectory $saveRoot $id
}
