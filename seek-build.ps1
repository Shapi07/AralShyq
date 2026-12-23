. ./build.ps1
& "$fx\csc.exe" /nologo /codepage:65001 @refs /resource:Dock.xaml /r:System.Drawing.dll /main:SeekRunner /out:SeekTest.exe Dock.cs Logic.cs Media.cs Controls.cs Extras.cs Island.cs Artwork.cs Spectrum.cs SeekTest.cs
if ($LASTEXITCODE) {throw "Seek test build failed"}
