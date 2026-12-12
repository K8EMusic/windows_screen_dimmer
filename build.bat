@echo off
rem Builds ScreenDimmer.exe using the C# compiler that ships with Windows 10.
rem No Visual Studio or .NET SDK required.
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo Could not find the .NET Framework 4 C# compiler ^(csc.exe^).
    echo It is part of Windows 10; try enabling ".NET Framework 4.8 Advanced Services"
    echo under "Turn Windows features on or off".
    pause
    exit /b 1
)

"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu ^
    /out:ScreenDimmer.exe ^
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
    ScreenDimmer.cs

if errorlevel 1 (
    echo.
    echo Build FAILED - see errors above.
    pause
    exit /b 1
)

echo.
echo Built ScreenDimmer.exe - double-click it to start.
pause
