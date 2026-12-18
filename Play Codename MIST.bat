@echo off
rem Runs the first test of Codename MIST (builds it first if needed). Godot 4.8 .NET, .NET 10.
rem Start somewhere else: Play Codename MIST.bat 52.2319,21.0067   (latitude,longitude, no space)
setlocal
if "%GODOT%"=="" set GODOT=F:\Godot4.8\Godot_v4.8-stable_mono_win64.exe
cd /d "%~dp0"
if not exist "%GODOT%" (
  echo Godot was not found at %GODOT%
  echo Edit the GODOT line in this file.
  pause
  exit /b 1
)
set AT=
if not "%~1"=="" set AT=--at=%~1,%~2
dotnet build game\Mist.csproj -nologo -v q
if errorlevel 1 ( pause & exit /b 1 )
start "" "%GODOT%" --path "%~dp0game" -- %AT%
