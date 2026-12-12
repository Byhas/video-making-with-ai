param([switch]$Extended)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & ./build.ps1
    $app = Join-Path $PWD 'dist/AI Film Studio.exe'
    function Run-Studio([string]$mode, [string]$projectDir) {
        $arguments = if ($projectDir) { "$mode ""$projectDir""" } else { $mode }
        $process = Start-Process -FilePath $app -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
        if ($process.ExitCode -ne 0) {
            if ($projectDir -and (Test-Path -LiteralPath (Join-Path $projectDir 'error.log'))) {
                Get-Content -LiteralPath (Join-Path $projectDir 'error.log')
            }
            throw "$mode failed with exit code $($process.ExitCode)"
        }
    }

    $sample = Join-Path $PWD 'projects/The Last Beacon'
    $dub = Join-Path $PWD ('projects/validation/dubbing-' + [Guid]::NewGuid().ToString('N'))
    $test = Join-Path $PWD 'projects/validation/editor'
    New-Item -ItemType Directory -Force $dub | Out-Null
    Run-Studio '--sample' $sample
    & ./verify_export.ps1 -Path (Join-Path $sample 'export.mp4')
    Run-Studio '--gui-smoke' ''
    & ./verify_export.ps1 -Path (Join-Path $test 'export.mp4') -Width 270 -Height 480 -Seconds 15
    if (!(Select-String -LiteralPath (Join-Path $test 'narration.srt') -Pattern '00:00:00,000 --> 00:00:06,000' -SimpleMatch)) {
        throw 'The storyboard did not use the requested six-second scene time.'
    }
    $project = Get-Content -LiteralPath (Join-Path $test 'project.json') -Raw | ConvertFrom-Json
    $project.Interpolate = $true
    $project.Upscale = $true
    $project.MusicPath = Join-Path $sample 'scene-01-score.wav'
    $project | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $dub 'project.json') -Encoding utf8
    Run-Studio '--render' $dub
    $visuals = @(Get-ChildItem -LiteralPath $dub -Filter '*-motion.mkv' | ForEach-Object LastWriteTimeUtc)
    if ($visuals.Count -ne 2) { throw 'Expected two reusable motion assets.' }
    foreach ($language in @('Arabic', 'German')) {
        $project.Language = $language
        $project | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $dub 'project.json') -Encoding utf8
        Run-Studio '--render' $dub
        $tracks = if ($language -eq 'Arabic') { @('ara','deu','eng') } else { @('deu','ara','eng') }
        & ./verify_export.ps1 -Path (Join-Path $dub 'export.mp4') -Width 270 -Height 480 -Seconds 15 -Languages $tracks
        Copy-Item -LiteralPath (Join-Path $dub 'export.mp4') -Destination (Join-Path $dub ($language + '.mp4'))
        $newVisuals = @(Get-ChildItem -LiteralPath $dub -Filter '*-motion.mkv' | ForEach-Object LastWriteTimeUtc)
        if (Compare-Object $visuals $newVisuals) { throw 'Dubbing regenerated visual assets.' }
    }
    Run-Studio '--render' $dub
    $reused = @(Get-Content -LiteralPath (Join-Path $dub 'production.log') | Select-String 'Reusing scene')
    if ($reused.Count -ne 2) { throw 'The render did not reuse both scene checkpoints.' }
    'Completed editor, render, dubbing, and checkpoint checks.'
    if ($Extended) {
        $extendedDir = Join-Path $PWD ('projects/validation/extended-' + [Guid]::NewGuid().ToString('N'))
        $project.Language = $project.SourceLanguage
        $project.Interpolate = $false
        $project.Upscale = $false
        $project.MusicPath = $null
        $project.GenerateArt = $false
        $project.Aspect = '16:9'
        $project.Resolution = 2160
        $project.Fps = 60
        $project.Duration = 15
        $project.Scenes = @(@{ Narration=''; Prompt='An alpine valley at dawn'; Seconds=0 })
        New-Item -ItemType Directory -Force $extendedDir | Out-Null
        $project | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $extendedDir 'project.json') -Encoding utf8
        Run-Studio '--render' $extendedDir
        & ./verify_export.ps1 -Path (Join-Path $extendedDir 'export.mp4') -Width 3840 -Height 2160 -Seconds 15 -Fps 60 -Languages @()
        $extendedDir = Join-Path $PWD ('projects/validation/long-' + [Guid]::NewGuid().ToString('N'))
        $project.Resolution = 480
        $project.Fps = 24
        $project.Duration = 1800
        $project.Scenes = @(1..10 | ForEach-Object { @{ Narration=''; Prompt="Alpine valley scene $_"; Seconds=180 } })
        New-Item -ItemType Directory -Force $extendedDir | Out-Null
        $project | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $extendedDir 'project.json') -Encoding utf8
        Run-Studio '--render' $extendedDir
        & ./verify_export.ps1 -Path (Join-Path $extendedDir 'export.mp4') -Width 852 -Height 480 -Seconds 1800 -Languages @()
    }
} finally {
    Pop-Location
}
