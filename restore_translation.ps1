param([Parameter(Mandatory)][string]$PythonWithPip)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$translation = Join-Path $PSScriptRoot 'dependencies/translation'
$runtime = Join-Path $translation 'python'
$models = Join-Path $translation 'models'
New-Item -ItemType Directory -Force $runtime,$models | Out-Null
if (!(Test-Path -LiteralPath (Join-Path $runtime 'python.exe'))) {
    $runtimeZip = Join-Path $translation 'python.zip'
    Invoke-WebRequest 'https://www.python.org/ftp/python/3.12.10/python-3.12.10-embed-amd64.zip' -OutFile $runtimeZip -TimeoutSec 120
    Expand-Archive -LiteralPath $runtimeZip -DestinationPath $runtime -Force
}
$sitePackages = Join-Path $runtime 'Lib/site-packages'
Set-Content -LiteralPath (Join-Path $runtime 'python312._pth') -Encoding ascii -Value @('python312.zip','.','Lib/site-packages','import site')
if (!(Test-Path -LiteralPath (Join-Path $sitePackages 'ctranslate2'))) {
    & $PythonWithPip -m pip --disable-pip-version-check install --only-binary=:all: --target $sitePackages ctranslate2==4.6.0 sentencepiece==0.2.1 numpy==2.2.6 setuptools==80.9.0 pyyaml==6.0.4
    if ($LASTEXITCODE -ne 0) { throw 'Installing the translation runtime failed.' }
}
if (!(Test-Path -LiteralPath (Join-Path $sitePackages 'pkg_resources'))) {
    & $PythonWithPip -m pip --disable-pip-version-check install --only-binary=:all: --target $sitePackages --upgrade setuptools==80.9.0
    if ($LASTEXITCODE -ne 0) { throw 'Repairing the translation runtime failed.' }
}
foreach ($pair in @('en_ar', 'ar_en', 'en_de', 'de_en')) {
    $codes = $pair.Split('_')
    $installed = Get-ChildItem -LiteralPath $models -Recurse -Filter metadata.json -File | Where-Object {
        $info = Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json
        $info.from_code -eq $codes[0] -and $info.to_code -eq $codes[1]
    } | Select-Object -First 1
    if ($installed) { continue }
    $version = if ($pair -match 'ar') { '1_0' } else { '1_3' }
    $filename = "translate-$pair-$version.argosmodel"
    $zip = Join-Path $translation ($filename + '.zip')
    Invoke-WebRequest "https://argos-net.com/v1/$filename" -OutFile $zip -TimeoutSec 300 -Resume
    Expand-Archive -LiteralPath $zip -DestinationPath $models -Force
}
