# 宿联 DormLink v1.0

宿联（DormLink）是《大模型驱动编程实践》课程设计项目。系统面向高校宿舍协同管理，包含 Windows WPF 客户端、Android 调试版客户端、ASP.NET Core 服务端和 SQLite 数据库。学生端提供公共事务、共同账本、宿舍时刻、轮值日程、共享资源，以及公告、报修、反馈和卫生整改等功能；宿管端负责所辖楼栋的宿舍、成员、公告、报修、反馈和卫生整改。

## 目录结构

| 路径                                   | 内容                               |
| ------------------------------------ | -------------------------------- |
| `Start-DormLink.ps1`                 | Windows 一键启动脚本                   |
| `Publish/Server/`                    | ASP.NET Core 服务端发布文件             |
| `Publish/Client/`                    | Windows WPF 客户端发布文件              |
| `Android/DormLink-Android-debug.apk` | Android 调试版安装包                   |
| `Android/启动局域网服务端.cmd`               | 供手机访问的局域网服务端启动脚本                 |
| `Android/Source/`                    | Android 客户端工程源码                  |
| `Source/`                            | Windows 客户端、服务端、共享契约与 xUnit 测试源码 |
| `demo_accounts.xlsx`                 | 预设演示账号                           |
| `start_server.cmd`                   | 一键启动服务端                          |
| `start_client.cmd`                   | 一键启动客户端                          |



## 快速运行（Windows）

运行环境为 Windows 10/11 x64，请保留随包提供的 Runtime 文件夹。

1. 将压缩包完整解压到本地可写目录。
2. 分别双击运行 `start_server.cmd` 和 `start_client.cmd`，以分别启动服务端和客户端。
3. 使用文件 `demo_accounts.xlsx` 中的账号和初始密码登录。宿管账号为 `m1`、`m2`，学生账号为 `s1` 至 `s8`。以上演示账号初始密码均为 1234，已改密的账号使用新密码。

服务端健康检查地址为 `http://127.0.0.1:5079/api/health`，接口调试页位于 `/api/docs`。客户端默认从 `Publish/Client/clientsettings.json` 读取 `http://localhost:5079`，并使用 `Api` 模式访问服务端。

交付前请关闭服务端并移出 Publish/Server/data 目录下的运行数据。首次启动会自动创建数据库。

## Android 调试版

1. 将 `Android/DormLink-Android-debug.apk` 复制到 Android 10 及以上版本的手机并安装。该安装包使用调试签名，仅用于课程演示。
2. 关闭电脑上已有的宿联服务端，双击 `Android/启动局域网服务端.cmd`。该脚本监听 `0.0.0.0:5079` 并启用局域网发现，数据库与 Windows 客户端共用。
3. 手机和电脑连接同一个可信 Wi-Fi。打开 App，用演示账号表中的账号和初始口令登录；客户端会自动发现电脑上的服务端。自动发现不可用时，可在“连接设置”填写电脑的局域网 IPv4 地址。
4. 自动发现使用 UDP 5079，业务通信使用 TCP 5079。首次启动如出现 Windows 防火墙提示，仅在可信专用网络放行。该服务仅供本地或受控局域网的课程演示，请勿将 `5079` 端口映射到公网。

Android 端源码位于 `Android/Source/`。该版本不需要单独部署第二个服务端，也不在安装包中包含账号口令。

## 源码构建

`Source/` 包含四个工程：`DormLink.Client`、`DormLink.Server`、`DormLink.Contracts` 和 `DormLink.Tests`。构建源码需要 Windows 10/11 x64 与 .NET 10 SDK。在 `Source` 目录运行：

```powershell
dotnet restore DormLink.sln
dotnet build DormLink.sln -c Release
dotnet test DormLink.sln -c Release --no-build
```

服务端首次运行会在 `Source/DormLink.Server/Data/` 下生成本地数据库。更详细的源码结构、开发命令与安全说明见 `Source/README.md`。

## 安全与运行说明

- 本版本移除了旧版明文账号文件接口及客户端中的固定管理口令，也不再分发预置口令的数据库。内置演示账号初始密码为 1234，普通账号仍按原规则生成密码，数据库只保存口令摘要及供本地演示导出使用的初始口令字段。
- 发布版为框架依赖程序，需安装对应 .NET 10 运行时；源码构建还需 .NET 10 SDK。只从本机可信环境启动服务端，不要向服务端传递来源不明的配置或环境变量。
- 演示身份通过登录响应中的用户 ID 及后续请求头识别，适用于本地或受控局域网的课程演示；该机制不等同于生产级的会话令牌，不能在公网环境中代替正式的身份认证。
- `POST /api/demo/reset` 仅在服务端以 `Development` 环境运行时可用，要求宿管演示身份及确认请求头。该操作会删除并重建演示数据库；调用前应关闭客户端并确认不需要保留现有演示数据。
- 程序运行日志、数据库、导出的学生账号表和 `initial-credentials.txt` 均包含课程演示数据，只应保留在本机，不应提交到公开仓库或随作业压缩包分发。

## 常见问题

- 运行提示缺少 .NET：安装 .NET 10 Desktop Runtime 与 ASP.NET Core Runtime（x64）。仅运行发布版不需要安装 SDK。
- 浏览器打开根路径返回 404：服务端只提供 API，请访问 `/api/docs` 或 `/api/health`。
- 演示账号见 demo_accounts.xlsx。
- 客户端无法连接：先确认服务端已启动、`5079` 端口在监听，并检查 `Publish/Client/clientsettings.json` 中的 `ServerBaseUrl`。
- `5079` 端口被占用：先关闭已有的 DormLink 服务端进程，再运行启动脚本，避免误连旧版本或另一份数据库。
