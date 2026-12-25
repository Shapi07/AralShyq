param([switch]$Benchmark)
Set-Location $PSScriptRoot
$ErrorActionPreference = 'Stop'
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs = @("/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\WindowsBase.dll","/r:System.Xaml.dll","/r:System.Windows.Forms.dll")
& "$fx\csc.exe" /nologo /platform:x86 /optimize+ /codepage:65001 @refs /out:Checks.exe Checks.cs Logic.cs Spectrum.cs
if ($LASTEXITCODE) { throw 'Compile checks' }
.\Checks.exe
if ($LASTEXITCODE) { throw 'Tests failed' }
$gac="$env:windir/Microsoft.NET/assembly/GAC_MSIL"
$refs+=@("/r:$fx/System.Runtime.WindowsRuntime.dll","/r:$gac/System.Runtime/v4.0_4.0.0.0__b03f5f7f11d50a3a/System.Runtime.dll","/r:$gac/System.Threading.Tasks/v4.0_4.0.0.0__b03f5f7f11d50a3a/System.Threading.Tasks.dll")
$refs+="/r:$gac/System.Runtime.InteropServices.WindowsRuntime/v4.0_4.0.0.0__b03f5f7f11d50a3a/System.Runtime.InteropServices.WindowsRuntime.dll"
foreach($name in 'Media','Foundation','Storage','Devices'){ $refs+="/r:$env:windir/System32/WinMetadata/Windows.$name.winmd" }
$appArgs = @('/nologo','/r:System.Web.Extensions.dll','/r:System.Net.Http.dll','/platform:x86','/optimize+','/codepage:65001','/resource:Dock.xaml',
    '/resource:assets\AralShyq.png,Brand.png','/r:System.Drawing.dll','/resource:assets\AralShyq.ico,Brand.ico',
    '/win32icon:assets\AralShyq.ico') + $refs
$sources='Dock.cs Lyrics.cs MusicPlus.cs Widgets.cs Features.cs Settings.cs Desktop.cs DockApps.cs Taskbar.cs Player.cs Tray.cs Logic.cs Media.cs Controls.cs Extras.cs Island.cs Artwork.cs Spectrum.cs'.Split(' ')
if ($Benchmark) {
    & "$fx\csc.exe" @appArgs /main:Bench /out:Bench.exe @sources PlaybackBench.cs
    if ($LASTEXITCODE) { throw 'Benchmark build failed' }
    .\Bench.exe
    if ($LASTEXITCODE) { throw 'Playback benchmark failed' }
    return
}
& "$fx\csc.exe" @appArgs /target:winexe /out:AralShyq.next.exe @sources
if ($LASTEXITCODE) { throw 'Build failed' }
.\AralShyq.next.exe --test | Out-Host
if ($LASTEXITCODE) { throw 'Window test failed' }
Write-Output 'Panel OK'



try { Copy-Item AralShyq.next.exe AralShyq.exe -Force }
catch [System.IO.IOException] { Write-Warning "Close AralShyq to replace it. New build is AralShyq.next.exe" }
