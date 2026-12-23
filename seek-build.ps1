. ./build.ps1
& "$fx\csc.exe" /nologo /codepage:65001 @refs /main:SeekRunner /out:SeekTest.exe Dock.cs Logic.cs Media.cs Controls.cs Extras.cs Island.cs SeekTest.cs
if ($LASTEXITCODE) {throw "Seek test build failed"}
