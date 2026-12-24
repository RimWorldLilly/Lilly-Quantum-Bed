@echo off
setlocal
cd /d "%~dp0"

set "GAME_ROOT=..\.."
set "HARMONY_PATH=%GAME_ROOT%\..\..\workshop\content\294100\2009463077\1.7\Assemblies\0Harmony.dll"

if not exist "%GAME_ROOT%\Assembly-CSharp.dll" (
  echo ERROR: Assembly-CSharp.dll not found at "%GAME_ROOT%".
  exit /b 1
)
if not exist "%GAME_ROOT%\UnityStubs.dll" (
  echo ERROR: UnityStubs.dll not found at "%GAME_ROOT%".
  exit /b 1
)
if not exist "%HARMONY_PATH%" (
  echo ERROR: Harmony 1.7 DLL not found at "%HARMONY_PATH%".
  exit /b 1
)

dotnet build "Source\QuantumBed.csproj" --configuration Release --nologo
if errorlevel 1 exit /b %ERRORLEVEL%

if not exist "Assemblies\Lilly.QuantumBed.dll" (
  echo ERROR: Build completed but Lilly.QuantumBed.dll was not created.
  exit /b 1
)

echo Build succeeded: Assemblies\Lilly.QuantumBed.dll
exit /b 0
