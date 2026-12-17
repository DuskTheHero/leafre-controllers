@echo off
rem Builds LeafreControllers.exe from the code in this folder, with the C# compiler that
rem comes with Windows (the .NET Framework 4). Nothing is downloaded and nothing is installed.
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo The C# compiler of the .NET Framework 4 was not found on this computer.
  pause
  exit /b 1
)
"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 /out:LeafreControllers.exe /win32icon:icon.ico /win32manifest:app.manifest /resource:logo.png,logo.png /resource:icon.ico,icon.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll LeafreControllers.cs
if errorlevel 1 (
  echo The build failed.
) else (
  echo Built LeafreControllers.exe in this folder. Open it like the one from the site.
)
pause
