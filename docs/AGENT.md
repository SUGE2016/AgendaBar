# Agent 接入 AgendaBar

Agent 可以检测连接、写入日历源配置、执行同步和打开设置。命令返回 JSON；不输出令牌、订阅链接或日程正文。

```powershell
.\AgendaBar.exe --doctor
.\AgendaBar.exe --configure source.local.json
.\AgendaBar.exe --sync
.\AgendaBar.exe --setup
```

Windows GUI EXE 的输出需要用进程捕获；PowerShell 可使用 `Start-Process -Wait -PassThru -RedirectStandardOutput result.json -RedirectStandardError error.txt`。`--doctor` 的 `ready` 表示本机配置/登录具备条件，`verified:false` 表示尚未联网验证；再执行 `--sync` 验证实际读取。退出码 0 为成功，2 为配置未就绪，1 为失败。

配置示例：

```json
{"Provider":"ics-file","Location":"C:\\Calendars\\personal.ics"}
```

`Provider` 支持 `ics-url`、`ics-file`、`json-file` 和 `feishu`。ICS URL 的 `Location` 为订阅地址；文件来源为绝对路径。飞书可选 `Profile`、`CalendarId`（默认 `primary`）、`CliPath`（自动检测原生 EXE）。私有订阅地址写入本地配置文件，不放入进程参数、日志或聊天。

## 任意服务经 JSON 接入

Agent 使用用户已授权的日历工具读取日程，将结果保存为 UTF-8 JSON 文件，然后配置为 `json-file`。建议先写临时文件，再原子替换，避免刷新时读到半个文件。每次覆盖完整快照；取消的日程从快照移除。

```json
{"Events":[{"Id":"sample-1","Title":"项目讨论","Start":"2026-12-03T14:00:00+08:00","End":"2026-12-03T15:00:00+08:00","Location":"会议室 A","AllDay":false}]}
```

`Id`、`Title`、带时区的 `Start` / `End` 必填；结束时间必须晚于开始时间。全天事件同样提供起止时间，结束日为不包含的边界。组件只定时读取文件，Agent/同步程序负责更新内容。

## 飞书授权

优先复用现有 CLI 用户登录；只读 scope 为 `calendar:calendar:readonly calendar:calendar.event:read`。用户通过 `--setup` 的官方窗口自行授权即可。

Agent 使用官方 CLI split-flow 时，执行 `auth login --scope "calendar:calendar:readonly calendar:calendar.event:read" --no-wait --json`。将返回 URL 原样展示，并用 `auth qrcode <URL> --output auth.png` 生成二维码。等用户明确完成授权后，再执行 `auth login --device-code <返回值>`。不读取或要求用户粘贴 token / appSecret，不使用全部权限授权。新应用配置按官方 `config init --new` 流程完成，复用已有配置优先。

缓存和配置默认位于 `%LOCALAPPDATA%\AgendaBar`。测试可通过 `AGENDABAR_HOME` 指向独立目录，避免影响用户配置。
