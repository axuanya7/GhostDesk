# STATE —— 唯一事实源

最后更新：2026-12-15 02:35 by Antigravity/发布v1.6.2正式版

> 规矩：动任何文件之前先读这份；要走的时候把这份补上。多个 Agent、多个会话同时开的时候，靠下面的「占用」和「会话登记」两张表不打架。

## 现在在做什么

`v1.6.2` 正式版已发布，等用户自己点「检查更新」（遵循硬约束：**未覆盖本机 `bin\GhostDesk.exe`**）。本版在 `v1.6.1` 基础上合入诊断报告批次 1~4 的缺陷修复与低占用优化（面向用户的更新日志只做简要概括）。commit `c74b5d8 Release GhostDesk v1.6.2`，tag `v1.6.2`，Release 上 `GhostDesk-Setup-1.6.2.exe`（2666211 B）与 `GhostDesk-v1.6.2-win-x64.zip`（486700 B）均已上传。

## 下次从哪继续

- 上次停在哪：`v1.6.2` 已发布（tag `v1.6.2`，commit `c74b5d8`），本机 `bin\GhostDesk.exe` 保持原样未覆盖，等用户自行点「检查更新」升级验收。
- 下次先执行什么：用户升到 `v1.6.2` 后验收待机占用是否明显降低，以及分组弹窗内重命名/换图标、点击打开分组后拖入文件、隐藏扩展名重命名等修复；可继续按审计报告做 `F01`~`F09` 新功能。
- 不预期换哪条路：不引入 `.csproj` / MSBuild，继续用 `build.ps1` 里的 `csc.exe` 单条命令编译；不把 `src` 拆成多项目；不改成「搬动用户文件」的收纳方式（见「已知的坑」第一条）；**不替用户升级他本机的运行版本**。

## 占用（同一块地只许一个 Agent 会话动，改完就删这一整行）

| 范围 | Agent | 会话 | 开始时间 | 在改什么 |
|---|---|---|---|---|

Agent 写产品名（DSH / Claude Code / Codex / Antigravity / WorkBuddy），不带模型名。Agent + 会话两个一起写才算唯一。

## 会话登记（谁开着就在这填一行，关掉就划掉；没登记的不算在跑）

| 会话 | 管什么 | 最后活动 | 备注 |
|---|---|---|---|
| ~~Antigravity / 发布v1.6.2正式版（已收工）~~ | `src\AppInfo.cs`、`README.md`、`STATE.md` | 2026-12-15 02:35 | 升版 1.6.1→1.6.2、隔离打包并发布（34 项回归测试通过） |
| ~~Antigravity / 批次3-4缺陷修复与低占用优化（已收工）~~ | `src\RegionControl.cs`、`src\GroupFolderWindow.cs`、`src\DesktopWindow.cs`、`src\ItemStorage.cs`、`STATE.md` | 2026-12-15 02:28 | 修复B02/B03/B06/B07/B08/B10/B11/B15/B16并落地P02/P05/P06/P07/P08/P09（34+5项测试全通过） |
| ~~Antigravity / 修复VPN检查更新403并发布v1.6.1（已收工）~~ | `src\AppInfo.cs`、`src\UpdateChecker.cs`、`src\Updater.cs`、`README.md`、`STATE.md` | 2026-12-15 02:16 | 新增 releases.atom 与网页重定向兜底规避 VPN 403 限流并发布 v1.6.1（34+9 项测试全通过） |
| ~~Antigravity / 批次1-2缺陷修复与低占用优化（已收工）~~ | `src\Interop.cs`、`IconHelper.cs`、`DesktopWindow.cs`、`Program.cs`、`ScheduledTaskRunner.cs`、`UpdateChecker.cs`、`GlassTheme.cs`、`StorageSafety.cs`、`STATE.md` | 2026-12-15 02:15 | 修复B01/B04/B05/B09/B12/B13/B14/B16(StorageSafety)并落地P01/P03/P04/P08(GlassTheme)/P10/P11（34+5项测试全通过） |
| ~~Antigravity / 发布v1.6.0正式版（已收工）~~ | `src\AppInfo.cs`、`README.md`、`STATE.md` | 2026-12-15 02:04 | 版本 1.5.1→1.6.0、隔离打包并发布 v1.6.0 正式版（34项回归测试通过） |
| ~~Antigravity / 修复标题栏拖拽交接并新增悬停延迟设置（已收工）~~ | `src\AppConfig.cs`、`DesktopWindow.cs`、`RegionControl.cs`、`SettingsWindow.cs`、`STATE.md` | 2026-12-15 01:57 | 修复标题栏拖拽交接坐标失真与悬停闪框 + 设置页新增分组悬停展开延迟滑块（34+20测试通过） |
| ~~Antigravity / 分组支持标题栏拖拽移动与悬停防误触（已收工）~~ | `src\GroupFolderWindow.cs`、`src\RegionControl.cs`、`STATE.md` | 2026-12-15 01:51 | 弹窗标题栏拖拽交接移动分组 + 悬停展开调至380ms（0警告，34+17测试通过） |
| ~~Antigravity / 分组弹窗隐形滚动条与宽高修正（已收工）~~ | `src\GroupFolderWindow.cs`、`STATE.md` | 2026-12-15 01:48 | 隐藏右侧滚动条+修正宽高+统一单份测试版（34+17测试通过） |
| ~~Antigravity / 分组弹窗原地展开与移开即收（已收工）~~ | `src\GroupFolderWindow.cs`、`src\RegionControl.cs`、`STATE.md` | 2026-12-15 01:45 | 分组弹窗原地居中展开+背景虚化+鼠标移开立即收起（0警告，34+17测试通过） |
| ~~Antigravity / 分组弹窗匹配分区玻璃外观与悬停展开（已收工）~~ | `src\GroupFolderWindow.cs`、`src\RegionControl.cs`、`STATE.md` | 2026-12-15 01:11 | 分组弹窗继承分区玻璃外观+旁侧展开+鼠标悬停自动展开（34+17 项测试通过） |
| ~~Antigravity / 分组拖出图标显示与单项自动还原（已收工）~~ | `src\GroupFolderWindow.cs`、`src\RegionControl.cs`、`STATE.md` | 2026-12-15 01:03 | 弹窗拖出浮窗显示图标 + 仅剩1项时自动还原为普通图标（34+17 项测试通过） |
| ~~Antigravity / 分区内图标二次分类分组（已收工）~~ | `src\AppConfig.cs`、`ItemStorage.cs`、`DesktopWindow.cs`、`Program.cs`、`ShortcutPathRepair.cs`、`SettingsWindow.cs`、`RegionControl.cs`、`GroupFolderWindow.cs`、`STATE.md` | 2026-12-15 00:57 | 新增分区内图标二次分类分组方格、拖拽合并、玻璃弹窗与重命名（34+14 项测试通过） |
| ~~Antigravity / 图标去黑边与发布v1.5.1（已收工）~~ | `assets\GhostDesk*`、`src\AppInfo.cs`、`README.md`、`STATE.md` | 2026-12-09 20:44 | 去除图标黑边并打包发布 v1.5.1 正式版 |
| ~~Antigravity / 分区图标拖动换位优化（已收工）~~ | `src\RegionControl.cs`、`STATE.md` | 2026-12-09 15:10 | 修复分区内图标拖动换位命中、占位提示、防抖动与落位动画（34+14 项测试通过） |
| ~~Antigravity / 修复剩余Bug与发布v1.5.0（已收工）~~ | `src\AppConfig.cs`、`Program.cs`、`RegionControl.cs`、`DesktopWindow.cs`、`AppInfo.cs`、`README.md`、`STATE.md` | 2026-12-06 12:36 | 修复 Bug #3/#4/#5/#6/#7，打包发布 v1.5.0 正式版 |
| ~~Antigravity / 项目分析与设置页重构（已收工）~~ | `src\SettingsWindow.cs`、`ItemStorage.cs`、`RegionControl.cs`、`DesktopWindow.cs`、`IconHelper.cs`、`STATE.md` | 2026-12-06 00:17 | 更换设置页真实软件图标 + 修复 Bug #9、#1、#2 并通过 34 项回归测试 |
| 分区贴边与发布（本会话） | `src\RegionControl.cs`、`DesktopWindow.cs`、`AppInfo.cs`、`README.md`、`STATE.md` | 2026-12-05 02:14 | 分区标题 + 贴边对齐 + 记事本编辑扩展名，发布 v1.4.9 |
| 定时任务与 STATE（前一会话） | `src\ScheduledTask*.cs`、`AppConfig.cs`、`RegionControl.cs`（公共桌面拦截）、`STATE.md` | 2026-12-02 16:50 | 一次性日期改造 + 公共桌面拖放修复 + 发布 v1.4.7 / v1.4.8 |

「未登记等于没在跑」这条是有意的：我看不到别人的会话，唯一能确认的方式就是它在上面留过一行。

## 待办

- 等用户点「检查更新」升到 `v1.5.0`，验收新 7 分页设置界面及 `v1.4.9`~`v1.5.0` 的全部修复项。
- 用户升到 1.4.9 后，贴右分区的 `X` 会被自动纠正成「工作区右边 − 窄条宽度」，如果他觉得位置跟以前不一样，先问他要不要保留。
- 旧的过期一次性任务（设置页里「抢刀 · 2026-11-01 11:55」那条）需要重新打开保存一次才会滚到新日期，保存后仍是「已暂停」，要手动点「启用」。

## 最近改动

> 每条格式：〔时间〕Agent/会话 做了什么 → 结论落在 路径。历史条目按原样保留，不追溯。

- 〔2026-12-15 02:35〕Antigravity/发布v1.6.2正式版 版本 `1.6.1→1.6.2`、`README.md` 两条下载链接同步；在 `%TEMP%` 隔离副本构建并通过 `StorageLifecycleTests`（34 passed, 0 failed），产出 `GhostDesk-Setup-1.6.2.exe`（2666211 B）与 `GhostDesk-v1.6.2-win-x64.zip`（486700 B）（未触碰 `bin\GhostDesk.exe`）；commit `c74b5d8`、tag `v1.6.2` 推送 `origin` 并发布 GitHub Release（更新日志面向普通用户简要概括）。注：推送需走本机代理 `http://127.0.0.1:65532`（直连会超时） → 结论落在 `src\AppInfo.cs`、`README.md`、`STATE.md`。

- 〔2026-12-15 02:28〕Antigravity/批次3-4缺陷修复与低占用优化 完成诊断报告批次 3 与批次 4：①修复 `B02`（`GroupFolderWindow` 新增 `BeginModalDialog`/`EndModalDialog`，弹窗内右键重命名/自定义图标期间锁定不自动关闭）、`B03`（`ItemStorage.CreateUniqueDesktopItemPath` 改在桌面原地新建文件/文件夹，不再误建 `Storage` 目录与孤儿告警）、`B06`（`GroupFolderWindow` 仅 `_openedByHover` 时启用自动收起，点击打开可正常拖入桌面文件）、`B07`（`LostMouseCapture` 兜底清理拖拽状态与浮窗）、`B08`（`ReleaseInteractionState` 补齐关闭分组弹窗、停折叠轮询与清渲染钩子）、`B10`（隐藏扩展名下重命名含点文件名保留原扩展名、校验非法字符并同步更新各分区 `LaunchItems`）、`B11`（`OpenGroupFolder` 仅在发生变更时才重绘落盘并修复切换分组时的模糊残留）、`B15`（竖向收起隐藏一键启动按钮）、`B16`（`GroupFolderWindow` 增删项后重新贴靠居中）；②落地低占用优化：`DesktopWindow._timer` 降至 `50/150/400ms` 三档 + 静默光标短路 + `RegionControl.NeedsFastTimer` 仅绑定透明度动画（`P02`）、`DesktopItemControl` 右键菜单全懒加载与二进制扩展名跳过 `LooksLikeTextFile` 4KB 读盘（`P05`）、`SetCollapsed` 移除无意义 `RefreshItems`（`P06`）、`RegionControl._surfaceBorder` 与 `GroupFolderWindow` 阴影与内容层分离并冻结 `DropShadowEffect`/`BlurEffect`/`BitmapCache` 且 `shadow==0` 置 `null`（`P07`）、冻结控件静态画刷（`P08`）、全隐藏态置 `Visibility.Hidden` 释放透明合成开销并在 `FindRegionAt` 兼容尺寸回退（`P09`）；隔离编译 0 警告，34 项回归测试 + 5 项批次 3-4 专项测试全通过（未触碰本机 `bin\GhostDesk.exe`） → 结论落在 `src\ItemStorage.cs`、`src\GroupFolderWindow.cs`、`src\RegionControl.cs`、`src\DesktopWindow.cs`、`STATE.md`。

- 〔2026-12-15 02:16〕Antigravity/修复VPN检查更新403并发布v1.6.1 修复开共享 VPN 时检查更新因未认证 `api.github.com` 限流报 `(403) 已禁止` 的问题并发布 `v1.6.1`：①`AppInfo` 新增 `ReleasesAtomUrl` 并升版 `1.6.0→1.6.1`；②`UpdateChecker` 新增 `IsRateLimitOrForbidden`、`DownloadReleaseListFromAtom`、`ParseAtomFeed`、`ConvertAtomHtmlToPlainText` 与 `DownloadLatestReleaseFromWebRedirect`，在 API 403/429 时自动降级走 `releases.atom` 与 `releases/latest` 网页 `302` 重定向；③`Updater.Download` 增加 2 次下载重试与残留清理；④`README.md` 同步两条 `v1.6.1` 下载链接；在 `%TEMP%` 隔离副本构建并通过 `StorageLifecycleTests.exe`（34 passed, 0 failed）与实时走 `127.0.0.1:65532` VPN 代理的 `UpdateCheckerVpnVerify.exe`（9 passed, 0 failed），未触碰本机 `bin\GhostDesk.exe`；产出 `GhostDesk-Setup-1.6.1.exe`（2663730 B）与 `GhostDesk-v1.6.1-win-x64.zip`（483873 B），commit `8c941fd`、tag `v1.6.1` 推送 `origin` 并发布 GitHub Release → 结论落在 `src\AppInfo.cs`、`src\UpdateChecker.cs`、`src\Updater.cs`、`README.md`、`STATE.md`。

- 〔2026-12-15 02:15〕Antigravity/批次1-2缺陷修复与低占用优化 完成诊断报告批次 1 与批次 2（不涉及 `RegionControl.cs` / `GroupFolderWindow.cs`）：①修复 `IconHelper` 中 `SHGetFileInfo` 返回值误当 `HICON` 与 `info.hIcon` / `ToBitmap()` / `IShellItemImageFactory` 句柄泄漏（`B01`）、`Program.CreateTrayIcon` 兜底句柄释放（`B01`）、全屏暂停时 `_layerRestoreTimer` 被 200ms 轮询饿死（`B04`）、`DesktopWindow` 高频轮询改 Win32 `OpenProcess` + `QueryFullProcessImageName` 并静态缓存 `CurrentProcessId` 与定期清理 `_processNameCache`（`B05`）、自动更新重启不再清空 `ShowHiddenFiles`（`B09`）、`ScheduledTaskRunner.ResolveFirstRunUtc` 补传 `OnceDate` 且完成后通过 `TasksChanged` 刷新设置页（`B12`）、`ApplyDesktopAreaBounds` 同步 `_guideLayer` 与 `OnClosed` 清理钩子/定时器（`B13`）、`Program` 后台更新回调 `Dispatcher` 判空与 `UpdateChecker.BuildDownloadUrl` 优先匹配 `.zip` asset（`B14`）、`StorageManifest.FindOrphans` 锁内快照字典（`B16`）；②落地低占用优化：`DesktopWindow` 全屏检测改 `SetWinEventHook` 事件驱动 + 复用 `StringBuilder` + `WM_SETTINGCHANGE` 仅响应 `SPI_SETWORKAREA`/工作区变化（`P01`/`P04`）、`ScheduledTaskRunner` 改动态精确睡眠并在无启用任务时停表（`P03`）、`GlassTheme` 全部命名画刷与 `CreateBrush` 冻结缓存（`P08`）、`IconHelper` 缩略图长边限 96px 与 256 项 LRU 缓存（`P10`）、启动与关闭设置页后单次工作集裁剪（`P11`）；隔离编译 0 警告，34 项回归测试 + 5 项批次 1-2 专项测试全通过（未触碰本机 `bin\GhostDesk.exe`） → 结论落在 `src\Interop.cs`、`src\IconHelper.cs`、`src\DesktopWindow.cs`、`src\Program.cs`、`src\ScheduledTaskRunner.cs`、`src\UpdateChecker.cs`、`src\GlassTheme.cs`、`src\StorageSafety.cs`、`STATE.md`。

- 〔2026-12-15 02:04〕Antigravity/发布v1.6.0正式版 打包发布 `v1.6.0` 正式版：版本 `1.5.1→1.6.0`、`README.md` 补充二次分类分组说明并同步两条下载链接；在 `%TEMP%` 隔离副本编译并运行 `StorageLifecycleTests.exe`（34 passed, 0 failed），构建 `GhostDesk-Setup-1.6.0.exe`（2658545 B）与 `GhostDesk-v1.6.0-win-x64.zip`（477080 B）（未触碰本机 `bin\GhostDesk.exe`）；commit `7f9c043`、tag `v1.6.0` 推送 `origin` 并发布 GitHub Release → 结论落在 `src\AppInfo.cs`、`README.md`、`STATE.md`。

- 〔2026-12-15 01:57〕Antigravity/修复标题栏拖拽交接并新增悬停延迟设置 修复分组标题栏拖拽交接异常并开放悬停延迟设置：①定位 `StartGroupDragFromPopup` 怪异根因：`CloseOpenGroupWindow()` 触发 `popup.Closed` 同步执行 `RefreshItems()` 销毁了已布局控件导致 `BeginInternalDrag` 采样到 `(0,0)`；新增 `_suppressRefreshOnGroupClose` 在拖拽交接关闭期间跳过重建，同时将抓取偏移锚定 `(w*0.5, h*0.35)` 并立刻 `UpdateDragPointer`，且在 `DesktopItemControl.Control_MouseEnter` 中过滤拖动期间对兄弟图标的悬停高亮闪框；②`AppConfig` 新增 `GroupHoverOpenDelayMs`（`int?`，默认 380、范围 0..1500 ms，注意未复用上限 100 的 `FormatInt`），`SettingsWindow`「隐身与交互」页新增「分组悬停展开延迟」滑块即时落盘并通过 `DesktopWindow.ApplyGroupHoverOpenDelay()` 实时生效；34 项回归 + 20 项分组专项全通过，同步刷新 `.testdata\drag-preview\GhostDesk-DragTest.exe` 与 `.testdata\ui-preview\GhostDesk-FullTest.exe`（未触碰 `bin\GhostDesk.exe`） → 结论落在 `src\AppConfig.cs`、`src\DesktopWindow.cs`、`src\RegionControl.cs`、`src\SettingsWindow.cs`、`STATE.md`。

- 〔2026-12-15 01:51〕Antigravity/分组支持标题栏拖拽移动与悬停防误触 解决分组悬停展开后拖动分组方格冲突：①`GroupFolderWindow` 顶部标题栏支持「单击标题/✎重命名、按住拖动交接移动分组」：`headerBar` 捕获拖动超过系统阈值时释放捕获并回调 `RegionControl.StartGroupDragFromPopup`，自动收起弹窗并接管为分组方格 `BeginInternalDrag` 随光标拖动换位或跨区移动；②`RegionControl._groupHoverOpenTimer` 延迟由 180ms 调至 380ms，留出直接按住未展开方格拖走的操作窗口；0 警告编译通过，34 项回归 + 17 项分组专项全通过，同步刷新单份 `.testdata\drag-preview\GhostDesk-DragTest.exe` 与 `.testdata\ui-preview\GhostDesk-FullTest.exe`（未触碰 `bin\GhostDesk.exe`） → 结论落在 `src\GroupFolderWindow.cs`、`src\RegionControl.cs`、`STATE.md`。

- 〔2026-12-15 01:48〕Antigravity/分组弹窗隐形滚动条与宽高修正 将 `GroupFolderWindow._itemsScroll` 改为 `ScrollBarVisibility.Hidden`（隐藏右侧白色滚动条，仍支持滚轮滚动），并补足 `UpdateWindowSize` 宽高外边距（`Width = Max(244, 28 + 24 + cols * 88)`、`Height = 28 + 58 + visibleRows * 100`）防止 3/4 项误换行；结束旧测试进程并清理 `v2`/`v3`，统一覆写为单份 `.testdata\drag-preview\GhostDesk-DragTest.exe` 与 `.testdata\ui-preview\GhostDesk-FullTest.exe`（未触碰 `bin\GhostDesk.exe`）；34 项回归 + 17 项分组专项全通过 → 结论落在 `src\GroupFolderWindow.cs`、`STATE.md`。

- 〔2026-12-15 01:45〕Antigravity/分组弹窗原地展开与移开即收 按用户反馈优化分组弹窗定位与收起时机：①`GroupFolderWindow.PositionNearAnchor` 改为直接居中锚定在分组方格自身坐标 `_anchorScreenRect` 上（仅做屏幕工作区边缘裁剪），不再跑到父分区旁侧或相邻分区上；②打开期间 `RegionControl` 对底层 `_itemsHost` 施加柔化模糊暗化（`BlurEffect Radius=10`、`Opacity=0.22`，关闭/销毁弹窗时立即还原），并取消分组方格自身多余的白色 `ToolTip`；③移除父分区滞留与 320ms 延迟，改由 `_outerCard.MouseLeave` + 45ms `HoverWatch_Tick` 在鼠标移出弹窗卡片边界后立即收起（拖拽、改名与右键菜单期间保持锁定）；0 警告编译通过，34 项回归 + 17 项分组专项全通过，同步生成 `.testdata\drag-preview\GhostDesk-DragTest-v3.exe` 与更新 `.testdata\ui-preview\GhostDesk-FullTest.exe`（未触碰 `bin\GhostDesk.exe`） → 结论落在 `src\GroupFolderWindow.cs`、`src\RegionControl.cs`、`STATE.md`。

- 〔2026-12-15 01:11〕Antigravity/分组弹窗匹配分区玻璃外观与悬停展开 统一分组弹窗视觉并补齐悬停自动展开：①`GroupFolderWindow` 去除黑底面板与深色按钮框，直接继承父分区实时 `Background`/`BorderBrush`/克隆 `DropShadowEffect` 与同款半透明标题栏（`Height=30`、`CornerRadius=7`），尺寸随 2~4 列动态紧凑缩放，并智能贴靠父分区旁侧（`gap=6px`）对齐分组方格展开；②`RegionControl` 新增分组方格悬停 220ms 自动展开（`ShowActivated=false` 不抢焦点，拖拽/重命名/收起时自动避让），`GroupFolderWindow` 内置 90ms 巡检计时器在光标移出弹窗与父分区 320ms 后自动收起；34 项回归测试 + 17 项分组专项测试全通过，同步生成 `.testdata\drag-preview\GhostDesk-DragTest-v2.exe` 与更新 `.testdata\ui-preview\GhostDesk-FullTest.exe`（未触碰 `bin\GhostDesk.exe`） → 结论落在 `src\GroupFolderWindow.cs`、`src\RegionControl.cs`、`STATE.md`。

- 〔2026-12-15 01:03〕Antigravity/分组拖出图标显示与单项自动还原 修复分组弹窗内拖出体验与单图标自动还原：①`GroupFolderWindow` 拖动子图标时改用全局无激活穿透浮窗（`WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`、`ShowActivated=false`）绘制拖曳幽灵图标，拖出弹窗外（>18px）时图标全程可见并附带「↗ 松手移出分组」提示徽标；②`RegionControl` 新增 `CollapseGroupIfSingleOrEmpty`，在 `MoveItemOutOfGroup`、`RemoveChildFromGroup`、`RestoreChildFromGroupToDesktop` 后若分组仅剩 1 项则自动拆组把该图标原地恢复为普通方格，若为 0 项则移除，且 `GroupFolderWindow.RefreshAfterChildMutation` 同步自动关闭；34 项回归测试 + 17 项分组专项测试全通过，同步重编 `.testdata\drag-preview\GhostDesk-DragTest.exe` 与 `.testdata\ui-preview\GhostDesk-FullTest.exe`（未触碰 `bin\GhostDesk.exe`） → 结论落在 `src\GroupFolderWindow.cs`、`src\RegionControl.cs`、`STATE.md`。

- 〔2026-12-15 00:57〕Antigravity/分区内图标二次分类分组 新增分区内图标二次分类分组方格功能：①数据模型 `DesktopItem.TypeGroup="group"` 与 `Children`（限制单层嵌套），`ConfigStore.Save/Normalize` 兼容序列化与反序列化，同步更新 `ItemStorage`、`DesktopWindow`、`Program`、`ShortcutPathRepair` 与 `SettingsWindow` 按 `EnumerateLeafItems` 统计及退出时还原分组内桌面隐藏项；②新建 `src\GroupFolderWindow.cs` 磨砂玻璃分组弹窗（支持内联点击标题/`✎`改名、弹窗内拖拽重排、拖出弹窗外 18px 放回分区、外部拖入加项与右键「移出分组」）；③`RegionControl` 支持四宫格缩略图方格与数量角标、`FindDragSlotAction` 中心 17px 合并区拖拽合并与蓝色高亮、右键「新建 -> 图标分组...」「移入分组」「重命名分组」「自定义图标...」「解散分组」「全部放回桌面」；隔离编译通过，34 项回归测试 + 14 项分组专项测试全通过，同步更新 `.testdata\drag-preview\GhostDesk-DragTest.exe` 与 `.testdata\ui-preview\GhostDesk-FullTest.exe`（未触碰 `bin\GhostDesk.exe`） → 结论落在 `src\AppConfig.cs`、`src\ItemStorage.cs`、`src\DesktopWindow.cs`、`src\Program.cs`、`src\ShortcutPathRepair.cs`、`src\SettingsWindow.cs`、`src\RegionControl.cs`、`src\GroupFolderWindow.cs`、`STATE.md`。

- 〔2026-12-09 20:44〕Antigravity/图标去黑边与发布v1.5.1 排查并修复 `assets\GhostDesk-square-preview.png`（922×922）上下各 7px 纯黑边（`y=0..6` 与 `y=915..921`），裁切至 906×906 并重绘 185px 圆角抗锯齿 Alpha 遮罩（`outerDarkPixels=0`），以 `TileFlipXY` 高质量双三次采样重建 `assets\GhostDesk.ico` 全部 7 档分辨率帧（16..256）；版本 1.5.0→1.5.1、`README.md` 两条下载链接同步；在 `%TEMP%` 隔离副本构建 `GhostDesk-Setup-1.5.1.exe`(2647992 B) 与 `GhostDesk-v1.5.1-win-x64.zip`(464385 B)（未触碰 `bin\GhostDesk.exe`），34 项回归测试全通过；commit `b992b95`、tag `v1.5.1` 推送并发布 GitHub Release → 结论落在 `assets\GhostDesk-square-preview.png`、`assets\GhostDesk.ico`、`src\AppInfo.cs`、`README.md`、`STATE.md`。

- 〔2026-12-09 15:10〕Antigravity/分区图标拖动换位优化 修复分区内图标拖动换位卡顿/跳格/抖动/闪烁问题：拖动开始时固定采样 `_dragSlotRects` 真实布局坐标，改用幽灵图标中心（`GetInternalDragHitPoint`）命中行分组网格 `FindDragSlotIndex`（含 8px 滞回防抖、未满末行右下留白归位到末槽），彻底消除 `nearestIndex + 1` 正向跳格与动画坐标污染；源位改用虚线玻璃占位框（`SetDragPlaceholderState`）并随目标槽平滑滑动；松手时在 `FinishInternalDragSession(false)` + `CommitVisualOrder(previewOrder)` 后对落位图标及邻位补全 `150ms` 平滑归位动画；新增 12px 边缘防误触拖出容差、`TryAutoScrollDuringDrag` 边缘自动滚动，并修复 `Region_Drop` 同区拖放调无参 `CommitVisualOrder()` 的遗漏；隔离编译通过，34 项回归测试 + 14 项拖动命中专项测试全通过（未触碰 `bin\GhostDesk.exe`） → 结论落在 `src\RegionControl.cs`、`STATE.md`。

- 〔2026-12-06 12:36〕Antigravity/修复剩余Bug与发布v1.5.0 修复 `GhostDesk潜在Bug修复清单.md` 剩余 5 项（#3 `ConfigStore.Save` 加 `SaveLock` 并做集合快照且 `BeginApplyUpdate` 回切 UI 线程保存、#4 `Program.RestartApplication` 还原资源管理器隐藏文件注册表原值、#5 `RegionControl.UpdateCollapsedTitleMaxWidth` 启动回退读 `Height` 并监听 `SizeChanged`、#6 `RegionControl.BeginModalDialog`/`EndModalDialog` 计数锁防止重命名/自定义图标/选文件/选文件夹/批量添加/材质编辑弹窗期间悬停展开分区自动收起、#7 `DesktopWindow.PausedChanged` 事件同步托盘菜单「暂停自动隐藏」勾选）；34 项回归测试与专项测试全通过；版本 1.4.9→1.5.0、`README.md` 两条下载链接同步；在 `%TEMP%` 隔离副本构建 `GhostDesk-Setup-1.5.0.exe`(2596436 B) 与 `GhostDesk-v1.5.0-win-x64.zip`(446100 B)（未动本机 `bin\GhostDesk.exe`），commit `547e832`、tag `v1.5.0` 并发布 GitHub Release → 结论落在 `src\AppConfig.cs`、`src\Program.cs`、`src\RegionControl.cs`、`src\DesktopWindow.cs`、`src\AppInfo.cs`、`README.md`、`STATE.md`。

- 〔2026-12-06 00:17〕Antigravity/项目分析与设置页重构 将设置界面侧栏品牌区、关于页徽标及窗口图标统一更换为高清 `GhostDesk.ico` 真实软件图标（支持 `IconBitmapDecoder` 256×256 帧与安装版 `IShellItemImageFactory` 提取）；修复潜在 Bug #9（`IconHelper.Diag` 增加 `GHOSTDESK_DEBUG_ICON=1` 开关与 512 KB 自动轮转 `.old`）、#1（`ItemStorage.CreateShortcutFor` 新增 `createdNew` 避免复用用户已有 `.lnk` 时误记 `OriginalPath` 导致误删，`DeleteToRecycleBin_Click` 对桌面项送回收站前先清除 `Hidden` 属性且异常回滚）、#2（`DesktopWindow.GetUsableRect` 改为基于窗口内 `WorkArea` 局部坐标扣减安全边距，消除顶部/左侧任务栏双重扣减）；隔离运行 `StorageLifecycleTests`（34 passed, 0 failed）与专项测试全通过，同步更新 `.testdata\ui-preview\` 测试包 → 结论落在 `src\SettingsWindow.cs`、`src\IconHelper.cs`、`src\ItemStorage.cs`、`src\RegionControl.cs`、`src\DesktopWindow.cs`、`STATE.md`。

- 〔2026-12-05 23:53〕Antigravity/项目分析与设置页重构 完成全项目架构梳理、`GhostDesk潜在Bug修复清单.md` 全部 9 项源码级核验（9 项均属实，补充 #1 重命名文案偏差与 #2 底部未越界仅顶/左双扣任务栏及多屏负坐标边界）；重设计并重写 `src\SettingsWindow.cs` 为 7 分页玻璃卡片布局（新增「外观与贴边」独立页、实时玻璃材质预览台、矢量图标侧栏与数量徽章、定时任务状态筛选胶囊、单分区独立材质直达按钮、配置/备份目录直达），修复 #8（材质不透明度滑块回同步、吸附/延迟/间隔即时落盘、全部 8 条贴边与材质滑块补齐深色轨道样式）及 #4 设置入口侧（恢复备份与重启前还原 Explorer 隐藏文件注册表）；隔离编译 `.testdata\ui-preview\GhostDesk-SettingsTest.exe`（未触碰 `bin\GhostDesk.exe`）；按 `reverse-project` 规范依次执行 `apply-multiagent.ps1` 的 `-Scan`、`-DryRun`、真跑与三项校验（确认 `STATE.md`/`AGENTS.md` 已是新格式，0 条历史被改写；本会话备份为 `STATE.md.bak-antigravity-20261205-231842`、`src\SettingsWindow.cs.bak-antigravity-20261205-231842`） → 结论落在 `src\SettingsWindow.cs`、`STATE.md`。

- 2026-12-05 02:43：DSH/多Agent升级（本会话）把 `STATE.md` 升到多 Agent 格式（占用表 5 列、最近改动格式说明、「Agent 与分工」加 Agent 列），新增 `AGENTS.md`（开工四步 + 跨 Agent 规矩 + 项目硬约束）。改动只涉及表头和规矩，历史条目原样未动；`STATE.md` 备份为 `STATE.md.bak-multiagent-20261205-024241`。
- 2026-12-05 02:14：发布 `v1.4.9`。`RegionControl.SetCollapsed` 记下变化前的宽高，改完尺寸调新的 `KeepDockedEdgeAfterResize`（band 24，按「变化前的左/右/上/下边贴着工作区哪条边」决定重新贴哪条），`DesktopWindow.AddRegion` 注入 `SetWorkspaceProvider(GetUsableRect)`，`BuildRegions` 结尾对每个分区调 `RealignAfterRestore()` + `ApplyDockSettings()`（启动时也纠正一次）；`UpdateDockChrome` 让收起的分区也显示标题；`CanEditInNotepad` 增加文本扩展名白名单并解 `.lnk` 真实目标。版本 1.4.8→1.4.9、README 两条链接同步；commit `6e8fd5a`、tag `v1.4.9`、`gh release create` 两个资产（2585609 / 431200 B）。**没有重新编译他本机的 `bin`，也没重启 27992**（按他要求）。
- 2026-12-02 16:49：发布 `v1.4.8`。`src\RegionControl.cs` 的 `AddPath` 删掉「公共桌面 → 弹管理员提示并拒绝」的硬拦截，"隐藏失败"改为只提示；版本 1.4.7→1.4.8、`README.md` 两条下载链接同步；commit `6286a90`、tag `v1.4.8`、`gh release create` 两个资产。
- 2026-12-01 20:05：公共桌面拖不进分区排查。根因是 `AddPath` 里的硬拦截，不是权限缺失；`C:\Users\Public\Desktop\*.lnk` 的 ACL 只给 `NT AUTHORITY\INTERACTIVE` 读执行权，普通权限写不进隐藏属性。用户当时一度以管理员身份运行，那会让 UIPI 掐掉 OLE 拖放（比公共桌面那点问题严重得多），已回退到普通权限。
- 2026-11-24 14:04：发布 `v1.4.7`。`src\AppInfo.cs` 版本号 1.4.6→1.4.7，`README.md` 两条下载链接换成 1.4.7；commit `52fbff5` 推 `main`，打 tag `v1.4.7`，`gh release create` 传了 `GhostDesk-Setup-1.4.7.exe`(2584699 B) 与 `GhostDesk-v1.4.7-win-x64.zip`(430059 B)。安装包是在仓库外副本（`%TEMP%\GhostDesk-rel-*`）里编的，因为 `bin\GhostDesk.exe` 被运行中的 1.4.6 占着。
- 2026-11-24 13:58：定时启动「一次性」改造。`ScheduledTaskConfig` 新增 `OnceDate`（`yyyy-MM-dd`，空 = 自动）；`ScheduledTaskWindow` 增加「执行日期」行 + 自选日历，一次性任务**每次保存都重算**首次执行时间；新增 `src\DatePickerControl.cs`；`ScheduledTaskRunner.CalculateFirstRunUtc` 增加带日期的重载与 `TryParseOnceDate`；`AppConfig` 增加该字段的序列化与规范化。编译 0 错误，`bin\GhostDesk.exe` 已更新。
- 2026-11-24：新增本文件 `STATE.md`（多会话协作规范）。
- 2026-10-29 20:17：`README.md` 更新（v1.4.6 下载链接与说明）。
- 2026-10-21 19:43：`README.md` 备份为 `README.md.20261021-194300.bak`；同批留下 `src\AppInfo.cs.20261021-194300.bak`、`src\GlassPromptWindow.cs.20261021-193605.bak`、`src\RegionControl.cs.20261021-193605.bak`、`src\RegionControl.cs.bak-20261021183813`、`src\RegionControl.cs.bak-20261021192516`。

## 已知的坑（踩过就别再踩）

1. **收纳绝不搬动文件**。桌面项只加「隐藏」属性、桌面外项只生成同名 `.lnk`、分区里只存引用。README 是对用户承诺过的，改收纳逻辑时不能改成移动/复制/删除源文件；退出时恢复图标也只是移除引用 + 还原可见性。
2. **没有 `.csproj`，编译靠 `build.ps1` 里的 `csc.exe`**（`.NET Framework 4.0.30319` 下的 `csc.exe`，`/target:winexe`）。加新 `.cs` 不用登记进工程，`Get-ChildItem -Filter '*.cs'` 通吃；但图标和捐赠图是 `/resource:` 硬编码路径，换文件名就得改脚本。
3. **版本号只有一个真源**：`src\AppInfo.cs` 里的 `Version = "x.y.z"`。`build-installer.ps1` 就是拿正则从这里读，读不到直接抛「无法从 AppInfo.cs 中读取版本号」。
4. **本文件所在的根目录有 25 MB 的 `debug.log`**（`26079652` 字节，2026-10-19）。它被 `*.log` 忽略、不会进 Git，别顺手删；要清就先备份。
5. **`.backups/` 不在 `.gitignore` 里**，所以 `git status` 永远显示 `?? .backups/`（14 个文件）。别图省事 `git add -A` 把备份包一起提上去，提交时按路径点名。
6. **`docs/` 和 `qa/` 是被忽略的**（`.gitignore` 里 `docs/` 在末尾，`qa/` 在中间），所以那两个目录的文档和截图只在本机，`git pull` 到别的机器不会有。要长期留的证据得挪进已跟踪的路径。
7. **`bin/`、`dist/`、`.testdata/` 也全忽略**，`dist` 里的安装包只靠 GitHub Releases 留存，本机删了就没了。
8. `src` 下散着 5 个 `.bak` / `.20261021-*.bak` 备份（`RegionControl.cs` 占 3 个）。动 `RegionControl.cs`（169 KB）、`SettingsWindow.cs`（130 KB）这类大文件前先留一份自己的备份，别覆盖掉这些老的。
9. 装包编译依赖 Inno Setup 6 的 `ISCC.exe`：先找 PATH，找不到退到 `%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe`，都没有就报错——换机器先装它。
10. **一次性任务的日期是「保存时重算」，不是存死的**：`OnceDate` 空 = 自动（这个时间今天还没过就今天，过了就明天），非空 = 用户自选的 `yyyy-MM-dd`（若选的那天该时间已过，同样顺延到次日）。`ScheduledTaskWindow.Confirm_Click` 对 `once` 模式**每次保存都调 `CalculateFirstRunUtc`**，别改回「只在计划签名变化时才重算」——那样过期任务会永远停在过去日期，`GetDueOccurrence` 的 2 分钟宽限之外永不触发。
11. **`git push` 会卡在死代理上**：本机 shell 环境里 `HTTPS_PROXY/HTTP_PROXY/ALL_PROXY` 都是 `http://127.0.0.1:65532`（nano 的代理口），它没开时 git 报 `Failed to connect to github.com port 443 via 127.0.0.1`。设成空字符串没用，必须先 `Remove-Item env:HTTPS_PROXY,env:HTTP_PROXY,env:ALL_PROXY,env:https_proxy,env:http_proxy,env:all_proxy` 再 `git push` / `gh release create`（本机能直连 GitHub）。
12. **别用「以管理员身份运行」修权限问题**：提权后普通权限的 explorer.exe 拖不动到 GhostDesk（UIPI 掐 OLE 拖放），整个拖放功能全废，比公共桌面那点小毛病严重。`src\app.manifest` 是 `asInvoker`，自启写在 `HKCU\...\Run`（`Program.cs:1051 / :1088`），本来就没法静默提权——所以两条路天然互斥，保持普通权限。
13. **分区尺寸变了就得按新宽度重新贴边**：收起（竖向 332→44）或展开（44→332）时若只改 `Width/Height` 不动 `Left`，贴右的窄条就会留在展开时的左边界上，离屏幕右边差一大截（用户看到的「标题跑到左边」就是这么来的）。`RegionControl.KeepDockedEdgeAfterResize` 用「变化前的边」判锚点，band 24px 内算贴边；`DesktopWindow.BuildRegions` 启动时也要对每个分区调一次 `RealignAfterRestore()`，否则存盘的旧 `X` 会一直错下去。另外 `DockEdge` 会在拖动后被清成 `''`，`ApplyDockLayout` 就不管它了——靠这套 realign 兜底，别指望 `DockEdge` 还在。
14. **收起的分区也必须有标题**：`UpdateDockChrome` 里标题的可见性只在重命名时临时隐藏（`_renameBox != null`），不要再绑到展开/收起状态上；竖排的标题 `MaxWidth` 要按 `ActualHeight` 算，否则长标题撑出屏幕。

## 关键路径与命令

根目录：`G:\01桌面工具\GhostDesk`

| 东西 | 位置 / 命令 |
|---|---|
| 源码（C# + WPF，30 个文件） | `src\` —— 主体 `RegionControl.cs`(169 KB)、`SettingsWindow.cs`(130 KB)、`DesktopWindow.cs`(101 KB)、`AppConfig.cs`(71 KB)、`ItemStorage.cs`(60 KB)、`Program.cs`(41 KB)、`ScheduledTaskWindow.cs`(36 KB)、`DatePickerControl.cs`(一次性日期选择) |
| 版本号 | `src\AppInfo.cs` 的 `Version = "x.y.z"` |
| 图标 / 捐赠图 | `assets\GhostDesk.ico`、`assets\donate-alipay.jpg`、`assets\donate-wechat.png` |
| 编译 exe | `.\build.ps1` → `bin\GhostDesk.exe` |
| 打安装包 + 便携 zip | `.\build-installer.ps1`（版本自动读 `AppInfo.cs`）→ `dist\GhostDesk-Setup-1.4.9.exe`、`dist\GhostDesk-v1.4.9-win-x64.zip`；`bin` 被运行中的 exe 占用时，先把 `src`/`assets`/`build*.ps1`/`installer.iss`/`README.md` 复制到 `%TEMP%` 副本再跑 |
| 安装脚本 | `installer.iss`（Inno Setup，版本由 `/DAppVersion=` 传入） |
| 运行期配置与备份 | `%APPDATA%\GhostDesk\config.json`、`%APPDATA%\GhostDesk\backups` |
| 文档 | `README.md`（已跟踪）、`docs\`（被忽略：`兼容与升级约定.md`、`file-hide-port.md`、`CODEX-TASK-storage-safety.md`） |
| QA 证据 | `qa\`（被忽略：大量截图 + `FirstRunSmokeTest.exe`） |
| 仓库 | `github.com/axuanya7/GhostDesk` |
| 手工备份区 | `.backups\`（14 个文件，未跟踪）、根目录 `README.md.20261021-194300.bak` |

## Agent 与分工（同一时间同一块地只许一个 Agent 会话）

写清哪个 Agent 的哪个会话管哪块。同一个 Agent 可以管几块，同一块别派两个。

| Agent | 会话 | 管什么 | 不碰什么 |
|---|---|---|---|
| 〔Agent〕 | 文档与 STATE | `STATE.md`、`README.md`、`docs\` | 不碰 `src`、不打包 |
| 〔Agent〕 | 分区与窗口 UI | `src\RegionControl.cs`、`DesktopWindow.cs`、`GlassTheme.cs`、`TrayMenuTheme.cs`、各类 Window | 不动 `Updater`/发布流程 |
| 〔Agent〕 | 设置与配置 | `src\SettingsWindow.cs`、`AppConfig.cs`、`ItemStorage.cs`、`StorageSafety.cs` | 不动收纳交互主循环 |
| 〔Agent〕 | 启动 / 定时任务 | `src\AppScanner.cs`、`ScheduledTask*.cs`、`AppPickerWindow.cs` | 不动设置页布局 |
| 〔Agent〕 | 更新与发布 | `src\UpdateChecker.cs`、`UpdateNotificationWindow.cs`、`Updater.cs`、`build*.ps1`、`installer.iss`、`dist\` | 不动业务代码 |
| 〔Agent〕 | QA | `qa\`、`.testdata\`、`tests\` | 只读代码，不改代码 |
