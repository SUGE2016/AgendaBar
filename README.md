<p align="center"><img src="assets/icon.png" width="88" alt="AgendaBar 图标"></p>

<p align="center">
  <a href="https://github.com/SUGE2016/AgendaBar/releases/latest"><img alt="下载最新版" src="https://img.shields.io/github/v/release/SUGE2016/AgendaBar?label=Download&amp;color=54bfc9"></a>
  <a href="https://github.com/SUGE2016/AgendaBar/actions/workflows/windows.yml"><img alt="Windows CI" src="https://github.com/SUGE2016/AgendaBar/actions/workflows/windows.yml/badge.svg"></a>
  <a href="LICENSE"><img alt="MIT License" src="https://img.shields.io/badge/license-MIT-9b8cde"></a>
  <img alt="Windows 10 / 11" src="https://img.shields.io/badge/Windows-10%20%2F%2011-507bbd">
</p>

![AgendaBar — 把下一件事，放在眼前](docs/hero.svg)

写代码、做方案、开会之间，一眼就能知道：**下一场什么时候开始，还有多少时间可以专注。**

AgendaBar 把近期安排收进一条 **320 × 58** 的桌面时间轴。平时安静地待在屏幕一角；需要细节时，点一下，日程就在下面展开。

<p align="center">
  <a href="https://github.com/SUGE2016/AgendaBar/releases/latest/download/AgendaBar.exe"><b>↓ 下载 AgendaBar.exe</b></a>
  &nbsp; · &nbsp;
  <a href="https://github.com/SUGE2016/AgendaBar/releases/latest/download/AgendaBar-windows-x64.zip">便携 ZIP</a>
  &nbsp; · &nbsp;
  <a href="QUICKSTART.md">连接日历</a>
  &nbsp; · &nbsp;
  <a href="docs/AGENT.md">交给 Agent 配置</a>
</p>

## 一眼看懂接下来的时间

![AgendaBar 紧凑时间轴，使用示例日程](docs/preview.png)

**时间有长短，冲突有层次。** 彩色条按真实起止时间展开；重叠的安排分层显示。红色指针标出现在，顶部优先显示最近任务与倒计时。HH:mm 刻度和三个小导航按钮，让浏览保持轻巧。

| 看一眼 | 点一下 | 随手放 |
| --- | --- | --- |
| 最近任务、倒计时和接下来的空档 | 原地展开标题、时间与地点 | 拖到习惯的位置，按需置顶 |

## 详情像垂帘一样展开

<p align="center"><img src="docs/details.png" width="380" alt="点击时间轴，下方展开示例日程详情"></p>

点击标题查看当前时段的安排，点击时间带查看对应日程。详情就在条子下方；重复点击、点上箭头或按 **Esc** 收起。日程较多时，在详情内滚动即可。

小圆角、深色玻璃底、扁平日程条。底色约 10% 透明，正文保持清晰；圆角使用逐像素透明过渡。

## 你用什么日历，就从哪里接入

| 你的日历 | 连接方式 | 适合谁 |
| --- | --- | --- |
| **Google / Outlook / Apple 等** | ICS 订阅链接 | 日历服务提供 HTTPS 或 webcal 订阅地址的用户 |
| **本地日历** | `.ics` 文件 | 导出日历、同步文件、离线查看 |
| **飞书** | 官方 CLI 用户授权 | 想直接看飞书个人日程的用户 |
| **其他服务 / 自定义流程** | Agent 或脚本生成 JSON | 已有 Agent 日历连接或自己的同步方式 |

ICS 支持重复日程、例外改期、全天事件和时区转换。组件每五分钟刷新；读取失败时保留上一次成功的安排。

首版一次启用一个来源，按**北京时间（UTC+8）**显示。Google / Microsoft OAuth 与 CalDAV 账户直连尚未接入；ICS 订阅取决于日历服务和组织的共享设置。无需为使用 AgendaBar 将原本私有的日历公开。

## 三步，放到桌面上

**1 · 下载运行**
下载上方的 [AgendaBar.exe](https://github.com/SUGE2016/AgendaBar/releases/latest/download/AgendaBar.exe)，双击启动。单文件会自动将依赖展开到当前用户目录，无需安装向导。也可以完整解压便携 ZIP 后运行。

**2 · 选择日历源**
粘贴 ICS 订阅链接、选择本地文件，或者连接飞书。飞书用户可复用已有登录；首次连接由官方流程完成应用配置与只读授权。

**3 · 放在顺眼的位置**
拖动悬浮条移动。右上角 **‹ / ◎ / ›** 分别为上一时段、回到当前、下一时段；右键更换来源、刷新或退出。

Windows 10/11 x64，需要 .NET Framework 4.7.2 或更高版本。程序目前未签名。更详细的连接方式见 [快速开始](QUICKSTART.md)。

## 也为 Agent 留好了入口

告诉你的 Agent：**“把我的日历接到 AgendaBar。”**

仓库提供 [Agent skill](skills/agendabar/SKILL.md) 和 [配置协议](docs/AGENT.md)。Agent 可以检测状态、应用配置、验证同步；对于没有内置适配器的服务，可以将已授权读取的日程写入统一 JSON 文件。

```text
--doctor             检查本机连接条件
--configure <文件>    应用日历源配置
--sync               读取日程并更新缓存
--setup              打开日历源设置
```

授权由用户在日历服务的界面完成。诊断输出不包含令牌、订阅链接或日程正文。

## 本机保存，随时掌握

配置、订阅地址和最小日程缓存位于 `%LOCALAPPDATA%\AgendaBar`。不同来源独立缓存；飞书凭据由官方 CLI 管理。无遥测、无需 AgendaBar 账号。

订阅链接可能包含访问凭据，分享截图或提交 Issue 时请隐藏链接。README 的界面图均使用示例日程。

## 开发与发布

在 Windows 上安装 [global.json](global.json) 指定的 .NET SDK：

```powershell
.\test.ps1       # 构建与离线自测
.\package.ps1    # 生成 EXE、便携 ZIP、源码 ZIP 和 SHA-256
```

NuGet 版本和内容哈希由锁文件固定；参考程序集自动还原。自测覆盖重叠、ICS 重复与改期、时区、全天边界、JSON 校验、来源隔离、展开收起及透明边缘。

GitHub Actions 在主分支和 PR 上构建测试。推送与 `VERSION` 匹配的 **`v*` 标签**后，CI 验证单文件 EXE 并自动发布 Release。下载产物附带 SHA-256 校验文件。

想接入新的日历？实现 `ICalendarSource` 即可复用时间轴与详情界面。参阅 [架构](docs/ARCHITECTURE.md) 和 [贡献指南](CONTRIBUTING.md)。

---

**MIT · 新BUG主理人**
第三方组件与许可见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
