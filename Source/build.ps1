param([switch]$Tests)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$flags = @('/nologo','/unsafe','/platform:x64','/optimize+','/codepage:65001','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
$wpf = Join-Path (Split-Path $compiler) 'WPF'
$flags += @('/r:System.Xaml.dll',"/r:$wpf\WindowsBase.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\PresentationFramework.dll","/r:$wpf\WindowsFormsIntegration.dll")
$source = (Get-ChildItem -LiteralPath . -Filter '*.cs' -File).FullName
New-Item -ItemType Directory -Force bin | Out-Null
& $compiler @flags /target:winexe /win32icon:clip.ico /out:bin/ShadowClip.exe $source
if ($LASTEXITCODE) {throw 'Compilation failed'}
if ($Tests) {
    & $compiler @flags /main:ShadowClip.SpeedTest /out:bin/SpeedTest.exe (Resolve-Path tests/SpeedTest.cs).Path $source
    if ($LASTEXITCODE) {throw 'Speed test compilation failed'}
    & $compiler @flags /define:TEST_PORTABLE /main:ShadowClip.TrimWindow /out:bin/ParallelTest.exe (Resolve-Path tests/ParallelTest.cs).Path $source
    if ($LASTEXITCODE) {throw 'Parallel test compilation failed'}
    & $compiler @flags /main:ShadowClip.TrimWindow /out:bin/TrimTest.exe (Resolve-Path tests/TrimTest.cs).Path $source
    if ($LASTEXITCODE) {throw 'Trim test compilation failed'}
    & $compiler @flags /main:Trial /out:bin/Trial.exe (Resolve-Path tests/Trial.cs).Path $source
    if ($LASTEXITCODE) {throw 'Trial compilation failed'}
    & $compiler @flags /out:bin/Perf.exe (Resolve-Path tests/Perf.cs).Path
    if ($LASTEXITCODE) {throw 'Perf compilation failed'}
    & $compiler @flags /target:winexe /out:bin/ClipFixture.exe (Resolve-Path tests/ClipFixture.cs).Path
    if ($LASTEXITCODE) {throw 'Fixture compilation failed'}
    & $compiler @flags /define:TEST_PORTABLE /main:ShadowClip.FormatTest /out:bin/FormatTest.exe (Resolve-Path tests/FormatTest.cs).Path $source
    if ($LASTEXITCODE) {throw 'Format test compilation failed'}
    $video = @((Resolve-Path Video.cs).Path,(Resolve-Path VideoFormat.cs).Path,(Resolve-Path WindowTarget.cs).Path)
    & $compiler @flags /target:winexe /out:bin/WindowFixture.exe (Resolve-Path tests/WindowFixture.cs).Path
    if ($LASTEXITCODE) {throw 'Window fixture compilation failed'}
    & $compiler @flags /define:TEST_PORTABLE /main:WindowTest /out:bin/WindowTest.exe (Resolve-Path tests/WindowTest.cs).Path $video
    if ($LASTEXITCODE) {throw 'Window selection test compilation failed'}
    & $compiler @flags /define:CAPTURE_FIXTURE /out:bin/Restart.exe (Resolve-Path tests/Restart.cs).Path $video
    if ($LASTEXITCODE) {throw 'Restart test compilation failed'}
    New-Item -ItemType Directory -Force bin/legacy | Out-Null
    & $compiler @flags /target:winexe /out:bin/legacy/ClipFixture.exe (Resolve-Path tests/LegacyFixture.cs).Path
    if ($LASTEXITCODE) {throw 'Direct3D fixture compilation failed'}
    & $compiler @flags /define:CAPTURE_FIXTURE /out:bin/legacy/LegacyTest.exe (Resolve-Path tests/LegacyTest.cs).Path $video
    if ($LASTEXITCODE) {throw 'Direct3D capture test compilation failed'}
}
if (Test-Path -LiteralPath '..\ffmpeg.exe') {
    Copy-Item -LiteralPath '..\ffmpeg.exe' -Destination 'bin\ffmpeg.exe'
} else {
    Write-Output 'Copy ffmpeg.exe from the portable package to bin before running.'
}
Write-Output 'Built bin\ShadowClip.exe'
} finally { Pop-Location }
