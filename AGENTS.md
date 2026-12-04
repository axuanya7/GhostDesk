# GhostDesk

Windows 11 桌面分区收纳工具（C# + WPF，用 .NET Framework 的 `csc.exe` v4.0.30319 编译，无 `.csproj`）。用户本机常驻运行，仓库 `github.com/axuanya7/GhostDesk`。

## 开工四步（每个会话都必须做）

0. 报到：说清你是哪个 Agent（DSH / Claude Code / Codex / Antigravity / WorkBuddy）、这个会话叫什么，写进 `STATE.md` 的「占用」。Agent 写产品名，不写「AI」「助手」，也不带模型名。
1. 读 `STATE.md`。看「现在在做什么」「占用」「待办」「最近改动」「已知的坑」。
2. 看你要碰的那块有没有登记「占用」。有人的话别动，先问用户。
3. `git status --short` 看有没有别人没提交的改动；再看目标文件的 mtime 和最近的 `.bak-*` 备份名，十分钟内别人刚动过就先读懂再改，别覆盖。

动手前在 `STATE.md` 的「占用」加一行：范围 / Agent / 会话 / 开始时间 / 在改什么。

## 收工一步（不做完等于没干）

改 `STATE.md`：「最近改动」补一条（时间 + Agent/会话 + 做了什么 + 结论落在哪个文档）、删掉自己的占用行、该划的待办划掉。然后：

```
git add STATE.md AGENTS.md <本次改的源文件/文档，按路径点名>
git commit -m "DSH/会话名: 说清改了什么，别写 update"
git push
```

**结论不落文件就等于没发生。** 下次别的会话还会按老结构查、重复踩同一个坑。
**只 commit 不 push 等于没同步。** 别的会话看到的是远端。
**别用 `git add -A`**：`.backups/` 未跟踪，且不要把备份包提上去。

## 规矩

- 同一文件同一时间只许一个会话改，靠「占用」那一行约束，不靠记性。
- Agent 与分工写在 `STATE.md` 末尾。同一块地不派两个会话去干，也不派两个 Agent 去干。
- 跨块改动（改一个文件又动另一个模块）就在占用里登记两行，改完一起 commit。
- 进 Git 的只有源码、文档和脚本。凭证、私密数据、备份包、过程产物进 `.gitignore`。
- 远端仓库设 private。开工先 `git pull`。
- 改别人的东西之前先备份：`Copy-Item <文件> "<文件>.bak-<名字>-$(Get-Date -Format yyyyMMdd-HHmmss)"`。
- `git push` 报 `127.0.0.1:65532` 连不上时，先 `Remove-Item env:HTTPS_PROXY,env:HTTP_PROXY,env:ALL_PROXY,env:https_proxy,env:http_proxy,env:all_proxy` 再推（本机能直连 GitHub）。
- Agent + 会话两个一起写才算唯一：同一个 Agent 能开多个会话，不同 Agent 也可能撞同一个会话名。
- 不许替别的 Agent 收工、删别人的占用行、改别人写下的历史条目；觉得不对就另起一行说明。
- 跨 Agent 交接只认 `STATE.md` 的文字。别的 Agent 看不见你的上下文、技能和记忆，下一步用什么工具、要什么权限、卡在哪，都得写清楚。

## GhostDesk 硬约束

- **收纳绝不搬动用户文件**：桌面项只加隐藏属性、桌面外项只生成同名 `.lnk`、分区只存引用。详见 `STATE.md` 已知的坑 1。
- **版本号唯一真源**：`src\AppInfo.cs` 的 `Version = "x.y.z"`，`build-installer.ps1` 从这里读。
- **不用管理员权限运行**：提权后 UIPI 会掐掉 OLE 拖放，整个拖放功能全废。
- **不替用户升级他本机的运行版本**：`bin\GhostDesk.exe` 是他自己点「检查更新」装的，别覆盖、别重启。
- **25 MB 的 `debug.log` 别删**；`docs\`、`qa\`、`bin\`、`dist\`、`.testdata\` 都被忽略，只在本机。

## 记东西的约定

- 环境相关的坑、改过的第三方源码补丁，写进本文件或专门的补丁文档，不要只塞聊天记录。
- 运行时记忆只留一条指路：「GhostDesk 相关都记在 `G:\01桌面工具\GhostDesk`」。
- 改第三方依赖的源码，一定要写清：改了哪个文件、哪功能、怎么回滚（依赖升级会覆盖）。

## 文档

| 文件 | 内容 |
|---|---|
| `STATE.md` | 多 Agent / 多会话唯一事实源，开工先读、收工必补 |
| `README.md` | 对外说明与下载链接 |
| `docs\` | 兼容与升级约定等（被 `.gitignore` 忽略，仅本机） |
