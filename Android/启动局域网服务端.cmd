@echo off
setlocal
set "SERVER=%~dp0..\Publish\Server"
if not exist "%SERVER%\DormLink.Server.exe" (
  echo Cannot find DormLink.Server.exe
  pause
  exit /b 1
)
cd /d "%SERVER%" || exit /b 1
set "DOTNET_ROOT_X64=%~dp0..\Runtime"
set "ASPNETCORE_ENVIRONMENT=Production"
set "ASPNETCORE_URLS=http://0.0.0.0:5079"
set "DormLinkLanDiscovery=true"
echo Starting DormLink server for the Android client on port 5079.
echo Use only on a trusted private network.
echo Demo accounts use initial password 1234.

"%SERVER%\DormLink.Server.exe"
echo.
echo Server stopped. Press any key to close this window.
pause >nul
