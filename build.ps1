$ErrorActionPreference = 'Stop'
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs = @("/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\WindowsBase.dll","/r:System.Xaml.dll","/r:System.Windows.Forms.dll")
& "$fx\csc.exe" /nologo /codepage:65001 @refs /out:Checks.exe Checks.cs Logic.cs
if ($LASTEXITCODE) { throw 'Compile checks' }
.\Checks.exe
if ($LASTEXITCODE) { throw 'Tests failed' }
& "$fx\csc.exe" /nologo /codepage:65001 @refs /resource:Dock.xaml /target:winexe /out:PulseDock.exe Dock.cs Logic.cs
if ($LASTEXITCODE) { throw 'Build failed' }
.\PulseDock.exe --test | Out-Host
if ($LASTEXITCODE) { throw 'Window test failed' }
Write-Output 'Panel OK'
