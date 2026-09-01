@echo off
setlocal
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%NET%\csc.exe" set NET=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
"%NET%\csc.exe" /nologo /target:winexe /optimize+ /platform:anycpu ^
  /lib:"%NET%";"%NET%\WPF" ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /r:System.Xaml.dll /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll ^
  /out:"%~dp0NoteDock.exe" "%~dp0NoteDock.cs"
if errorlevel 1 (echo. & echo BUILD FAILED & pause & exit /b 1)
echo Built: %~dp0NoteDock.exe
endlocal
