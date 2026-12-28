@echo off
rem Builds DataPuppy.exe with the C# compiler that is already part of Windows.
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 /win32icon:DataPuppy.ico /resource:Logo.png,Logo.png /resource:LogoAbout.png,LogoAbout.png /out:DataPuppy.exe *.cs
pause
