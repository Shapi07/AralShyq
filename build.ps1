Set-Location $PSScriptRoot
$ErrorActionPreference = 'Stop'
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs = @("/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\WindowsBase.dll","/r:System.Xaml.dll","/r:System.Windows.Forms.dll")
& "$fx\csc.exe" /nologo /optimize+ /codepage:65001 @refs /out:Checks.exe Checks.cs Logic.cs Spectrum.cs
if ($LASTEXITCODE) { throw 'Compile checks' }
.\Checks.exe
if ($LASTEXITCODE) { throw 'Tests failed' }
$gac="$env:windir/Microsoft.NET/assembly/GAC_MSIL"
$refs+=@("/r:$fx/System.Runtime.WindowsRuntime.dll","/r:$gac/System.Runtime/v4.0_4.0.0.0__b03f5f7f11d50a3a/System.Runtime.dll","/r:$gac/System.Threading.Tasks/v4.0_4.0.0.0__b03f5f7f11d50a3a/System.Threading.Tasks.dll")
foreach($name in 'Media','Foundation','Storage'){ $refs+="/r:$env:windir/System32/WinMetadata/Windows.$name.winmd" }
& "$fx\csc.exe" /nologo /optimize+ /codepage:65001 @refs /resource:Dock.xaml /resource:assets\AralShyq.png,Brand.png /r:System.Drawing.dll /resource:assets\AralShyq.ico,Brand.ico /win32icon:assets\AralShyq.ico /target:winexe /out:AralShyq.next.exe Dock.cs Settings.cs Desktop.cs DockApps.cs Taskbar.cs Player.cs Tray.cs Logic.cs Media.cs Controls.cs Extras.cs Island.cs Artwork.cs Spectrum.cs
if ($LASTEXITCODE) { throw 'Build failed' }
.\AralShyq.next.exe --test | Out-Host
if ($LASTEXITCODE) { throw 'Window test failed' }
Write-Output 'Panel OK'



try { Copy-Item AralShyq.next.exe AralShyq.exe -Force }
catch [System.IO.IOException] { Write-Warning "Close AralShyq to replace it. New build is AralShyq.next.exe" }
