@echo off
setlocal EnableExtensions DisableDelayedExpansion
chcp 65001 >nul
title DormLink Client
pushd "%~dp0Publish\Client" || goto missing
if not exist ".\DormLink.Client.dll" goto missing
if not exist ".\DormLink.Client.runtimeconfig.json" goto missing
echo 正在打开宿联客户端。
if /i "%~1"=="--check" (
  echo OK: DormLink.Client.dll
  popd
  exit /b 0
)
if exist "..\..\Runtime\dotnet.exe" (
  set "DOTNET_ROOT_X64=%CD%\..\..\Runtime"
  start "" ".\DormLink.Client.exe"
) else (
  start "" ".\DormLink.Client.exe"
)
if errorlevel 1 goto failed
popd
exit /b 0

:missing
echo 找不到客户端程序。请完整解压，并将脚本放在 DormLink 内，与 Publish 文件夹同级。
pause
exit /b 1

:failed
popd
echo 客户端启动失败，请检查 Runtime 目录。
pause
exit /b 1
