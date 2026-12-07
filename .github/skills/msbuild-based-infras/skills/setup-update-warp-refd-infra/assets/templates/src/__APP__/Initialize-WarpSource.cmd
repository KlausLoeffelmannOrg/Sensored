@echo off
rem Runs Initialize-WarpSource.ps1 from cmd.exe or Explorer: installs dotnetup and the latest
rem .NET 10/11 SDKs when missing, then creates the editor-dedicated WARP clone.
rem All arguments are passed through, for example: Initialize-WarpSource.cmd -SkipDotNetSetup
setlocal
where pwsh.exe >nul 2>nul
if errorlevel 1 (
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Initialize-WarpSource.ps1" %*
) else (
    pwsh.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Initialize-WarpSource.ps1" %*
)
exit /b %ERRORLEVEL%
