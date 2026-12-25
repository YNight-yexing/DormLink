@echo off
setlocal EnableExtensions DisableDelayedExpansion
chcp 65001 >nul
title DormLink Server
pushd "%~dp0Publish\Server" || goto missing
if not exist ".\DormLink.Server.dll" goto missing
if not exist ".\DormLink.Server.runtimeconfig.json" goto missing
set "DOTNET_ENVIRONMENT=Production"
set "ASPNETCORE_ENVIRONMENT=Production"
set "ASPNETCORE_URLS=http://127.0.0.1:5079"
set "DormLinkLanDiscovery=false"
echo 正在启动宿联服务端，请保持此窗口打开。
echo 出现 Now listening on 后即可启动客户端。按 Ctrl+C 可停止服务端。
if /i "%~1"=="--check" (
  echo OK: DormLink.Server.dll
  popd
  exit /b 0
)
if exist "..\..\Runtime\dotnet.exe" (
  "..\..\Runtime\dotnet.exe" ".\DormLink.Server.dll"
) else (
  ".\DormLink.Server.exe"
)
if errorlevel 1 goto failed
popd
exit /b 0

:missing
echo 找不到服务端程序。请完整解压，并将脚本放在 DormLink 内，与 Publish 文件夹同级。
pause
exit /b 1

:failed
popd
echo 服务端启动失败，请检查 Runtime 目录和 5079 端口是否被占用。
pause
exit /b 1
