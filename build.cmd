@echo off
rem Builds ScrollFix.exe with the C# compiler that ships with Windows.
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:ScrollFix.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll ScrollFix.cs
