param([switch]$CoreOnly)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$deps = Join-Path $PSScriptRoot 'dependencies'
function Install-Archive([string]$Url, [string]$Destination, [string]$Check) {
    $folder = Join-Path $deps $Destination
    New-Item -ItemType Directory -Force $folder | Out-Null
    if (Get-ChildItem -LiteralPath $folder -Recurse -Filter $Check -File | Select-Object -First 1) { return }
    $archive = Join-Path $folder 'restore.zip'
    Invoke-WebRequest $Url -OutFile $archive -TimeoutSec 300
    Expand-Archive -LiteralPath $archive -DestinationPath $folder -Force
}

$ffmpegFolder = Join-Path $deps 'ffmpeg-static'
New-Item -ItemType Directory -Force $ffmpegFolder | Out-Null
foreach ($tool in @('ffmpeg', 'ffprobe')) {
    $file = Join-Path $ffmpegFolder ($tool + '.exe')
    if (!(Test-Path -LiteralPath $file) -or (Get-Item -LiteralPath $file).Length -lt 1000000) {
        Invoke-WebRequest "https://github.com/eugeneware/ffmpeg-static/releases/download/b6.0/$tool-win32-x64" -OutFile ($file + '.tmp') -TimeoutSec 300
        Move-Item -LiteralPath ($file + '.tmp') -Destination $file -Force
    }
}
if ($CoreOnly) { return }

Install-Archive 'https://github.com/nihui/rife-ncnn-vulkan/releases/download/20221029/rife-ncnn-vulkan-20221029-windows.zip' 'rife' 'rife-ncnn-vulkan.exe'
Install-Archive 'https://github.com/xinntao/Real-ESRGAN/releases/download/v0.2.5.0/realesrgan-ncnn-vulkan-20220424-windows.zip' 'realesrgan' 'realesrgan-ncnn-vulkan.exe'
Install-Archive 'https://github.com/leejet/stable-diffusion.cpp/releases/download/master-1202-825c96f/sd-master-825c96f-bin-win-vulkan-x64.zip' 'sd' 'sd-cli.exe'
Install-Archive 'https://github.com/ggml-org/llama.cpp/releases/download/b13026/llama-b13026-bin-win-cpu-x64.zip' 'writer' 'llama-completion.exe'

$speech = Join-Path $deps 'speech'
New-Item -ItemType Directory -Force $speech | Out-Null
if (!(Get-ChildItem -LiteralPath $speech -Recurse -Filter 'espeak-ng.exe' | Select-Object -First 1)) {
    $msi = Join-Path $speech 'espeak-ng.msi'
    Invoke-WebRequest 'https://github.com/espeak-ng/espeak-ng/releases/download/1.52.0/espeak-ng.msi' -OutFile $msi -TimeoutSec 120
    if ((Get-FileHash -LiteralPath $msi).Hash -ne '7F673C709EA5DD579D3B5EBB98688CC575328A6AB7438D2BC405B88CEDAEAFB9') {
        throw 'Unexpected eSpeak NG installer hash.'
    }
    $portable = Join-Path $speech 'portable'
    $process = Start-Process msiexec.exe -ArgumentList "/a ""$msi"" TARGETDIR=""$portable"" /qn" -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "eSpeak NG extraction failed with exit code $($process.ExitCode)." }
}
