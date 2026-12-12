$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    New-Item -ItemType Directory -Force dist | Out-Null
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 '/out:dist/AI Film Studio.exe' /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Web.dll /r:System.Net.Http.dll /r:System.Security.dll /r:Microsoft.CSharp.dll Studio.cs Production.cs LocalWriter.cs YouTube.cs CharacterLibrary.cs
    if ($LASTEXITCODE -ne 0) { throw 'Studio compilation failed.' }
    & $compiler /nologo /target:winexe /main:StudioSetup /platform:x64 /optimize+ /codepage:65001 '/out:dist/Film Studio Setup.exe' /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll Setup.cs Production.cs CharacterLibrary.cs
    if ($LASTEXITCODE -ne 0) { throw 'Setup compilation failed.' }
} finally {
    Pop-Location
}
