param(
    [Parameter(Mandatory)][string]$Path,
    [int]$Width = 1920,
    [int]$Height = 1080,
    [int]$Fps = 24,
    [int]$Seconds = 60,
    [string[]]$Languages = @('eng', 'ara', 'deu')
)
$ErrorActionPreference = 'Stop'
$file = (Resolve-Path -LiteralPath $Path).Path
$probe = Join-Path $PSScriptRoot 'dependencies/ffmpeg-static/ffprobe.exe'
if (!(Test-Path -LiteralPath $probe)) { $probe = (Get-Command ffprobe).Source }
$raw = & $probe -v error -count_frames -show_streams -show_format -of json $file
if ($LASTEXITCODE -ne 0) { throw 'FFprobe could not decode the export.' }
$metadata = $raw | ConvertFrom-Json
$video = @($metadata.streams | Where-Object codec_type -eq 'video')
$audio = @($metadata.streams | Where-Object codec_type -eq 'audio')
$subtitles = @($metadata.streams | Where-Object codec_type -eq 'subtitle')
if ($video.Count -ne 1 -or $video[0].codec_name -ne 'h264' -or
    $video[0].width -ne $Width -or $video[0].height -ne $Height -or
    $video[0].r_frame_rate -ne "$Fps/1" -or [int]$video[0].nb_read_frames -ne ($Fps * $Seconds)) {
    throw 'Video stream disagrees with the requested dimensions, frame count, or codec.'
}
if ($audio.Count -ne 1 -or $audio[0].codec_name -ne 'aac') { throw 'An AAC audio stream is required.' }
if ($subtitles.Count -ne $Languages.Count -or ($Languages.Count -gt 0 -and
    (Compare-Object @($subtitles.tags.language | Sort-Object) @($Languages | Sort-Object)))) {
    throw 'Subtitle languages disagree with the expected tracks.'
}
if ([Math]::Abs([double]$metadata.format.duration - $Seconds) -gt (1.0 / $Fps)) {
    throw 'Container duration disagrees with the requested duration.'
}
Write-Output ("Verified " + $metadata.format.filename + " · " + $Width + "x" + $Height +
    " · " + $video[0].nb_read_frames + " frames · " + $metadata.format.duration + " s · " +
    ($subtitles.tags.language -join ', '))
