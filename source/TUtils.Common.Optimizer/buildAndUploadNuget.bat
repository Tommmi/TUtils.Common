@echo off
setlocal

REM Verzeichnis der Batchdatei ermitteln
set "SCRIPT_DIR=%~dp0"

set "CsProjFilePath=%SCRIPT_DIR%TUtils.Common.Optimizer.csproj"
set "packagesource=https://api.nuget.org/v3/index.json"
set "PackageId=TUtils2.Common.Optimizer"


REM Gemeinsames PowerShell 7 Skript aus TUtils.Common ausfuehren
pwsh -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT_DIR%..\TUtils.Common\buildAndUploadNuget.ps1" -PackageId "%PackageId%" -CsprojPath "%CsProjFilePath%" -ForceLocalBuild -PackageSource "%packagesource%" -WaitForAvailability -Push -IncludeSymbols -AutoVersion
set "SCRIPT_EXIT_CODE=%ERRORLEVEL%"

pause
endlocal & exit /b %SCRIPT_EXIT_CODE%
