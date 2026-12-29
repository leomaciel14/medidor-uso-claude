@echo off
rem Usa o compilador C# que ja vem no Windows (.NET Framework 4).
cd /d "%~dp0"
if not exist dist mkdir dist
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ /win32manifest:src\app.manifest /win32icon:src\icone.ico /r:System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll /out:"dist\Medidor Claude.exe" src\MedidorClaude.cs
if errorlevel 1 exit /b 1
powershell -NoProfile -Command "Compress-Archive -LiteralPath 'dist\Medidor Claude.exe','LEIA-ME.txt','LICENSE' -DestinationPath 'dist\Medidor.Claude.zip' -Force"
