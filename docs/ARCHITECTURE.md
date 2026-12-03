# 日历源与显示

`ICalendarSource.Read(settings, from, to)` 将每种来源转换为统一的 `AgendaSnapshot` / `CalendarEvent`。时间轴和详情面板只使用统一模型，日历来源不影响布局或交互。

`CalendarSources.Get` 注册适配器。当前提供飞书、ICS URL/文件、JSON 文件；新增 Google / Microsoft OAuth、CalDAV 或企业日历时，实现读取接口并扩展连接设置即可。所有来源均为只读。

ICS 通过 Ical.Net 解析，处理 RRULE、EXDATE、RECURRENCE-ID、UTC、TZID 和全天结束日期。无时区的 floating time 按北京时间解释。每次只展开查询窗口，限制响应大小和重复次数。订阅只接受 HTTPS，webcal 转为 HTTPS。

JSON 来源供 Agent、外部同步脚本或尚未内置的服务使用。ID、标题和带时区的起止时间为必填。统一模型不包含令牌、参会人列表或会议描述。

配置存放于当前 Windows 用户的数据目录。缓存键区分提供者、地址/文件及账户配置，切换来源时不复用其他来源的缓存。同步成功后原子替换缓存，失败不清空现有日程。配置文件与订阅链接为本机私有数据。

窗口使用 UpdateLayeredWindow 和预乘 Alpha 位图；仅玻璃轮廓采用两倍采样，文字按原生像素绘制。展开和收起在同一窗口内完成。

首版仅启用一个日历源。多源合并、系统时区选择、OAuth 直连和 CalDAV 为后续扩展。
