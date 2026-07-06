@echo off
REM Publish script for AutoCapper (WPF)
REM Produces a single self-contained .exe that runs without .NET installed.

echo Publishing...
dotnet publish AutoCapper.csproj -c Release -r win-x64 --self-contained true ^
    -p:PublishSingleFile=true ^
    -p:IncludeNativeLibrariesForSelfExtract=true ^
    -o publish

echo.
echo Done. Executable is at publish\AutoCapper.exe
pause