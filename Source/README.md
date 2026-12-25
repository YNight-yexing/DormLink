# 宿联 DormLink

高校宿舍协同管理平台：.NET 10 WPF 客户端、ASP.NET Core Minimal API 服务端和 SQLite 数据库。客户端默认使用服务端 API；学生与宿管业务操作写入同一数据库。

## 结构与环境

- `DormLink.Client`：WPF、MVVM、模拟与 HTTP 数据服务。
- `DormLink.Server`：Minimal API、EF Core SQLite、迁移、演示数据和权限校验。
- `DormLink.Contracts`：共享 DTO、请求、枚举和业务规则。
- `DormLink.Tests`：xUnit 业务、接口和客户端服务测试。

源码构建需要 Windows 10/11 和 .NET 10 SDK。发布版采用框架依赖方式，目标电脑需安装 .NET 10 Desktop Runtime 和 ASP.NET Core Runtime。在解决方案根目录运行：

```powershell
dotnet restore DormLink.sln
dotnet build DormLink.sln
dotnet test DormLink.sln
```

若 `dotnet --list-sdks` 没有显示 10.0 SDK，请先安装 .NET 10 SDK。仅安装运行时无法执行 `dotnet run`。

## 启动服务端

```powershell
dotnet run --project DormLink.Server
```

启动前若已运行旧服务端，请先在旧 PowerShell 窗口按 `Ctrl+C`，再启动新版本。出现 `address already in use` 表示 5079 端口已有服务端进程；不要在多个窗口重复运行。依赖已还原而 NuGet 暂时不可访问时，可执行 `dotnet run --project DormLink.Server --no-restore`。

开发配置监听 `http://localhost:5079`。`/api/health` 是健康检查，`/api/docs` 是接口调试页，`/openapi/v1.json` 是 OpenAPI 文档。根路径 `/` 没有网页，返回 404 属正常现象。

首次启动自动迁移并填充演示数据，同时为内置演示账号设置初始口令 1234。发布版数据库位于 `../Publish/Server/data/dormlink.db`。连接字符串由各自的 `appsettings.json` 读取。

开发环境的 `POST /api/demo/reset` 会删除并重建演示数据，要求宿管演示身份头与 `X-DormLink-Confirm-Reset: RESET` 确认头。客户端通过 `/api/auth/demo-login` 校验账号口令并取得用户 ID，后续请求自动携带 `X-DormLink-UserId`。该请求头是课程演示身份机制，不具备正式令牌的防冒用能力，只能在本地或受控局域网使用。

## 启动客户端

客户端配置文件 `DormLink.Client/clientsettings.json`：

```json
{
  "DataMode": "Api",
  "ServerBaseUrl": "http://localhost:5079"
}
```

`ServerBaseUrl` 必须与服务端监听地址一致。程序读取输出目录中的 `clientsettings.json`；修改源文件后重新构建，或直接修改已构建程序旁的副本。`Api` 是默认和受支持的登录模式。`Mock` 仅供界面预览，不提供登录，也不会写入 SQLite。

```powershell
dotnet run --project DormLink.Client
```

先启动服务端，再启动客户端。首次登录使用demo_accounts.xlsx 中的账号和初始口令；宿管账号为 `m1`、`m2`，学生账号为 `s1` 至 `s8`。服务端根据账号确定学生或宿管身份，客户端自动显示对应页面。退出后回到同一登录页，可切换账号。连接失败时页面显示中文错误，可检查服务器进程、端口和配置。

## 发布版启动

在交付包根目录运行 `./Start-DormLink.ps1`，或先运行 `Publish/Server/DormLink.Server.exe`，确认 `http://localhost:5079/api/health` 后运行 `Publish/Client/DormLink.Client.exe`。启动脚本使用相对路径，健康检查失败时会给出日志位置。发布版配置文件分别位于 Server 和 Client 程序旁。若修改端口，需同时修改脚本监听地址与客户端 `ServerBaseUrl`。详细演示步骤见 [DemoGuide](../DemoGuide.md)。

## 批量添加宿舍

在宿管“宿舍信息管理”点击“下载批量模板”，填写 [宿舍批量导入模板.xlsx](DormLink.Client/Templates/宿舍批量导入模板.xlsx)，再点击“批量添加宿舍”选择文件。A 至 G 列依次为宿舍号、楼层、宿舍简介、学生姓名、学号、手机号、备注。同一宿舍可占多行，宿舍信息必须一致；每间最多 4 名学生，学生栏可留空。导入前检查文件格式、重复学号、容量和已有宿舍；失败不会部分创建。导入结果写入 SQLite。

宿管可在宿舍详情和学生名单查看、修改手机号与备注；学生端仅显示自己的手机号，没有编辑入口。学生账号由学号标识。宿管新增或批量导入成员后，服务端会同时生成登录凭据；可在“总学生名单”导出初始密码。学生修改密码后，旧密码失效，导出表会标注“已修改，不可导出”。

## 推荐演示

1. 启动服务端和客户端，以宿管账号登录，查看宿舍和学生名单，批量导入宿舍或修改成员联系方式。
2. 宿管向指定宿舍发布公告；切换到目标学生，查看公告和通知；再切回宿管查看阅读人数。
3. 学生提交报修和反馈；宿管处理并回复；学生重新进入页面查看最新进度。
4. 同宿舍学生发布、认领并完成公共事务，登记费用，查看账本和通知；切换到另一宿舍确认数据隔离。

服务端不可用时客户端不会用 Mock 数据冒充结果。宿舍时刻与意见反馈的可选图片以最多 2 MB 的 PNG/JPEG 数据保存到 SQLite；其他附件仍以路径或地址表示。轮值安排在访问时续排未来一年任务并生成当日本人提醒，没有后台每日定时推送。
## 批量导入记录与撤回

宿管在“宿舍信息管理”使用“批量添加宿舍”后，页面会显示该宿舍楼的批量导入记录。同楼宿管均可查看并撤回。点击“撤回”需要二次确认；确认后，服务端在同一数据库事务中删除本批宿舍、当前成员及登录账号，并清理关联业务。面向其他宿舍的公告仅移除本批宿舍作为接收目标。若本批学生已转到其他宿舍，撤回会先提示核对，避免留下或误删其他宿舍账号。








意见反馈可选上传一张 PNG/JPEG 图片（最大 2 MB）。图片随反馈保存到 SQLite，学生与负责宿管可在反馈详情查看；本演示版不提供多图上传。
