@echo off
setlocal
cd /d "%~dp0"
if not exist "..\..\Assembly-CSharp.dll" (
  echo ERROR: Assembly-CSharp.dll not found.
  exit /b 1
)
dotnet build "Source\QuantumBed.csproj" --configuration Release --nologo
exit /b %ERRORLEVEL%
