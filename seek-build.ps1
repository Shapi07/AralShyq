. ./build.ps1
& "$fx\csc.exe" /nologo /optimize+ /codepage:65001 @refs /resource:Dock.xaml /resource:assets\AralShyq.png,Brand.png /r:System.Drawing.dll /resource:assets\AralShyq.ico,Brand.ico /win32icon:assets\AralShyq.ico /main:SeekRunner /out:SeekTest.exe Dock.cs Settings.cs Desktop.cs DockApps.cs Taskbar.cs Player.cs Tray.cs Logic.cs Media.cs Controls.cs Extras.cs Island.cs Artwork.cs Spectrum.cs SeekTest.cs
if ($LASTEXITCODE) {throw "Seek test build failed"}
