. ./build.ps1
& "$fx\csc.exe" @appArgs /main:SeekRunner /out:SeekTest.exe @sources SeekTest.cs
if ($LASTEXITCODE) {throw "Seek test build failed"}
