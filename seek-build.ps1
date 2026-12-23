. ./build.ps1
& "$fx\csc.exe" /nologo /codepage:65001 @refs /resource:Dock.xaml /resource:assets\AralShyq.png,Brand.png /win32icon:assets\AralShyq.ico /r:System.Drawing.dll /define:SEEK_TEST /main:SeekRunner /out:SeekTest.exe Dock.cs Logic.cs Media.cs Controls.cs Extras.cs Island.cs Artwork.cs Spectrum.cs SeekTest.cs
if ($LASTEXITCODE) {throw "Seek test build failed"}
