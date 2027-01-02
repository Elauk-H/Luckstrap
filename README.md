<p align="center">
    <img src="Images/Luckstrap.png" width="128" alt="Luckstrap Logo">
</p>

<h1 align="center">Luckstrap</h1>

<p align="center">
  基于 Bloxstrap 深度改造的多功能 Roblox 启动器：多账号秒切、好友一键加入、区服筛选、界面自由换肤
</p>

<p align="center">
  <a href="https://luckstrap.elauk.top/">🌐 中文官网</a> ·
  <a href="https://luckstrap.elauk.top/en/">English Site</a> ·
  <a href="#english">English README</a> ·
  <a href="https://github.com/Elauk-H/Luckstrap/releases">GitHub Releases</a>
</p>

<p align="center">
  <a href="https://github.com/Elauk-H/Luckstrap/releases/latest"><img src="https://img.shields.io/github/v/release/Elauk-H/Luckstrap?label=%E6%9C%80%E6%96%B0%E7%89%88%E6%9C%AC&color=3ddc5a" alt="Latest release"></a>
  <a href="https://github.com/Elauk-H/Luckstrap/blob/main/LICENSE"><img src="https://img.shields.io/github/license/Elauk-H/Luckstrap?label=%E5%BC%80%E6%BA%90%E5%8D%8F%E8%AE%AE&color=blue" alt="License"></a>
</p>

## ▶ 实机演示视频（B站 · 68 秒 · 旧版 v3.7.1 界面演示，非 1.1.0 新界面）

<p align="center">
  <a href="https://www.bilibili.com/video/BV1L92pztEQ5/">
    <img src="https://luckstrap.elauk.top/assets/bili-cover-v371.jpg" alt="Luckstrap 实机演示视频（点击在 B 站观看）" width="720">
  </a>
  <br>
  <a href="https://www.bilibili.com/video/BV1L92pztEQ5/"><b>👉 点击图片去 B 站看完整演示</b></a>
</p>

## ⚡ 国内高速下载（镜像直连，无需翻墙）

**[下载 Windows x64 桌面版（自带运行库）](https://github.com/Elauk-H/Luckstrap/releases/latest/download/Luckstrap-Desktop-win-x64.zip)**。完整解压后打开 `Luckstrap.exe`，不要把 EXE 单独移出文件夹。

| 版本 | 体积 | 适合谁 | 国内镜像下载 | GitHub 备用 |
| --- | --- | --- | --- | --- |
| **Lite 轻量版** | 约 7 MB | 体积小；没装 .NET 10 运行时会弹窗引导自动下载安装 | **[🚀 国内秒下 Lite](https://luckstrap.elauk.top/dl/v1.2.0/Luckstrap-lite.exe)** | [GitHub](https://github.com/Elauk-H/Luckstrap/releases/download/v1.2.0/Luckstrap-lite.exe) |
| **Full 完整版** | 约 187 MB | **怕折腾、想下完双击就用**：自带运行时，不用额外装任何东西 | **[🚀 国内秒下 Full](https://luckstrap.elauk.top/dl/v1.2.0/Luckstrap-full.exe)** | [GitHub](https://github.com/Elauk-H/Luckstrap/releases/download/v1.2.0/Luckstrap-full.exe) |
| .NET 10 桌面运行时 | 57 MB | 一般不用手动下：Lite 缺运行时会自动引导安装，也可在这里手动装一次 | **[📦 国内秒下运行时](https://luckstrap.elauk.top/dl/runtime/dotnet-10-desktop-runtime-win-x64.exe)** | [微软官网](https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe) |

> **Lite 提示缺少 .NET 10 运行时？** v3.7.0 起 Lite 内置原生引导壳，缺运行时会弹窗确认后自动从国内镜像（失败时回退微软官方）下载并以 `/passive` 静默安装；若自动安装失败，可点上面第三行手动安装，或直接换 **Full 完整版**。
>
> 版本校验文件：`SHA256SUMS.txt`（见 [Releases](https://github.com/Elauk-H/Luckstrap/releases)）。也可以去 [官网首页](https://luckstrap.elauk.top/) 查看图文说明。

> **3.7.x 老用户请注意**：由于版本线重映射，已安装的 v3.7.x「自动检查更新」不会自动识别并升级到 1.1.0。请直接下载上面的 `Luckstrap-lite.exe` 或 `Luckstrap-full.exe` **覆盖安装**，安装器已做版本映射，可正常升级并保留现有配置（后续 1.1.0 系列内更新可正常自动检查）。

**v1.2 使用提示**：启动器顶部的「音乐」可直接打开播放器。进入游戏后按 `Shift + ~` 打开工具条，点时间显示时钟；拖动小窗标题移动，锁定后收起工具条仍然显示。网易云搜索结果打开官方歌曲页；本地音乐可在播放器内播放。外观工坊默认按本机时间 07:00 切白底、19:00 切黑底。

## 界面预览

<table>
  <tr>
    <td width="50%"><img src="https://luckstrap.elauk.top/assets/screens/v11-home-liquid-forest.png" width="1160" height="740" alt="1.1.0 新首页：液态玻璃与森林主题"></td>
    <td width="50%"><img src="https://luckstrap.elauk.top/assets/screens/v11-performance.png" width="1160" height="740" alt="1.1.0 性能与画质方案卡"></td>
  </tr>
  <tr>
    <td width="50%"><img src="https://luckstrap.elauk.top/assets/screens/v11-workshop.png" width="1160" height="740" alt="1.1.0 外观工坊"></td>
    <td width="50%"><img src="https://luckstrap.elauk.top/assets/screens/v11-home-acrylic-violet.png" width="1160" height="740" alt="1.1.0 亚克力与紫罗兰首页"></td>
  </tr>
  <tr>
    <td width="50%"><img src="https://luckstrap.elauk.top/assets/screens/zh-accounts.png" alt="多账号管理"></td>
    <td width="50%"><img src="https://luckstrap.elauk.top/assets/screens/zh-fflags.png" alt="FastFlags 编辑器"></td>
  </tr>
</table>

## 功能

- **多账号**：保存多个账号的登录态，切换不用重新输密码
- **好友**：好友列表显示在线状态，可直接加入
- **收藏**：保存 Place ID、游戏链接和私服访问码
- **快速启动**：从收藏或最近玩过启动游戏
- **区服选择**：按地区筛选服务器，也可列出全部
- **最近玩过**：保留最近 50 个服务器记录
- **网络诊断**：检测启动链路上各域名的连通性，并检查 Fleasion 残留和 hosts 劫持等本地冲突（针对 error 529）
- **Discord 状态**：显示当前游戏与服务器，支持 BloxstrapRPC
- **FastFlags**：编辑器、预设、方案、旧版客户端；自动同步 Roblox 官方白名单并标记/一键清理失效项，被停用预设也可点「仍要启用」手动开启
- **模组**：死亡音效、鼠标指针、字体、表情；支持一键还原默认模组
- **进程优先级**：设置 Roblox 进程的优先级
- **崩溃报告**：异常现场保存在本地并自动脱敏，可一键带报告去 GitHub 开 issue
- **1.1.0 新界面**：默认直达新首页（一键启动、方案切换、色板与材质快速切换），老设置全部收进「全部设置」与搜索；重做玻璃风格三步安装向导
- **玻璃材质与主题**：液态玻璃、毛玻璃、亚克力、纯色 4 种材质，13 款配色主题（Midnight、Forest、Violet、Amber、Paper、Glacier、Rose Noir、Sakura、Aurora、Mint、Sunset、OLED Black、Deep Ocean）+ Dark / Light / System，外观工坊集中调整字体、光标与音效
- **性能与画质方案卡**：6 套卡片化性能方案一键套用，同步官方 FastFlag 白名单并保留手动解锁入口
- **界面**：多种启动器风格，设置页可搜索，跟随系统语言

## 从 Corestrap / Bloxstrap 迁移

在「设置 → Luckstrap」点「从其他启动器迁移」，即可一键导入 Corestrap / Bloxstrap 的 FastFlags 和自定义模组文件（不读取账号 Cookie、不全量覆盖现有设置，目标已有模组文件不会被覆盖）。Luckstrap 的配置目录为 `%LOCALAPPDATA%\Luckstrap`，与它们分开存放。

## 文档

设置里每个选项右边的 `?` 都指向对应的说明页。

- [FastFlags 预设](https://github.com/Elauk-H/Luckstrap/wiki/FastFlags)
- [游戏跟踪与 Discord 状态](https://github.com/Elauk-H/Luckstrap/wiki/Activity-Tracking)
- [模组](https://github.com/Elauk-H/Luckstrap/wiki/Mods)
- [快捷方式图标](https://github.com/Elauk-H/Luckstrap/wiki/Shortcut-Icons)
- [游戏语言](https://github.com/Elauk-H/Luckstrap/wiki/Localisation)
- [下载 Roblox 失败](https://github.com/Elauk-H/Luckstrap/wiki/Unable-to-download-Roblox)
- [Roblox 崩溃或无法启动](https://github.com/Elauk-H/Luckstrap/wiki/Roblox-crashes-or-does-not-launch)

## 常见问题

**会被封号吗**

没有任何启动器能保证「绝对不封号」。Luckstrap 不注入游戏进程、不读写游戏内存；FFlag 不在 Roblox 官方白名单内时只是被客户端忽略（官方说明不因此处罚）。但自定义字体、光标、音效等模组会替换本地资源，受 Roblox 用户条款对修改客户端文件的限制约束，存在账号处罚风险，请在模组页一键还原或自行权衡使用。多账号登录态仅保存在本机，请勿把账号 Cookie 分享给他人。

**提示缺少 .NET 运行时**

`Luckstrap-lite.exe` 需要 .NET 10 桌面运行时；没装时首次启动会自动弹窗引导下载安装，也可以手动点上方「国内秒下运行时」。`Luckstrap-full.exe` 自带运行时，不需要。

**SSL 错误**

在设置中运行「网络诊断」。

**杀毒软件报毒**

未签名的程序可能被误报。源码在本仓库，可自行编译。

**自动更新**

启动时检查更新，通过 GitHub 镜像下载并按 release 里的校验和核对 SHA-256。设置 → Luckstrap → 检查更新 可以手动查一次。

## 许可

MIT

---
---

<h2 align="center"><a id="english"></a>English</h2>

<p align="center">
    <img src="Images/Luckstrap.png" width="128">
</p>

<h1 align="center">Luckstrap</h1>

<p align="center">
  <a href="https://www.bilibili.com/video/BV1L92pztEQ5/"><b>▶ Legacy v3.7.1 demo video (Bilibili, 68s, Chinese UI — shows previous UI)</b></a>
</p>

----

A multi-purpose Roblox launcher based on [Bloxstrap](https://github.com/bloxstraplabs/bloxstrap).

[中文说明](#luckstrap)

## Features

- **Multiple accounts**: saved login states, switch without re-entering a password
- **Friends**: friend list with online state and a join button
- **Favourites**: store Place IDs, game links and private server codes
- **Quick launch**: start from favourites or recently played
- **Region filter**: filter servers by region, or list all of them
- **Recently played**: keeps the last 50 servers
- **Network diagnostics**: tests each domain on the launch path plus local conflicts behind error 529 (Fleasion leftovers, Roblox hosts entries)
- **Discord status**: shows the current game and server, supports BloxstrapRPC
- **FastFlags**: editor, presets, profiles, old client versions; syncs Roblox's official allowlist, flags dead entries and cleans them in one click
- **Mods**: death sound, mouse cursor, fonts, emoji, plus one-click restore to defaults
- **Process priority**: sets the priority of the Roblox process
- **Crash reports**: exceptions are saved locally with secrets removed, and can be sent as a pre-filled GitHub issue
- **1.1.0 UI**: liquid-glass / mica / acrylic / solid window materials, 13 colour themes plus Dark / Light / System, Appearance Workshop, a new Home page and a redesigned glass installer wizard
- **Game toolbar**: press Shift + ~ to show independent, movable tools. Locked tools stay visible when the toolbar is hidden. Ctrl + Shift + L toggles the performance ball.
- **Music**: use the full player in the launcher or a mini player in-game. Play local tracks and manage the current queue; catalog results open the official NetEase page.
- **Automatic appearance**: white from 07:00 and near-black from 19:00, local time. Manual themes are available in Appearance Workshop.
- **Performance cards**: 6 card-based performance presets with official FastFlag allowlist notes
- **Interface**: several launcher styles, searchable settings, follows the system language

## Install

Download the [latest Windows x64 Desktop ZIP](https://github.com/Elauk-H/Luckstrap/releases/latest/download/Luckstrap-Desktop-win-x64.zip). Extract it to a new folder and run `Luckstrap.exe` without separating it from the other files. See [Releases](https://github.com/Elauk-H/Luckstrap/releases/latest) for all variants and checksums.

> **Upgrading from 3.7.x:** automatic update checks in installed 3.7.x clients do not recognize 1.1.0 due to the version-line change. Download and run the new installer above over your existing install — settings are preserved, and later 1.1.0 builds update normally.

`Luckstrap-lite.exe` is a smaller alternative with a native bootstrapper — if the [.NET 10 Desktop Runtime](https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe) is missing, it prompts to download and install it automatically (or you can install it manually once, about 57 MB).

If you do not want to install a runtime, `Luckstrap-full.exe` (~187 MB) is a single file with the runtime included. Checksums are in `SHA256SUMS.txt`.

## Migrating from Corestrap / Bloxstrap

In Settings → Luckstrap, click the migration/import button to merge FastFlags and copy custom mod files from Corestrap or Bloxstrap in one click (never touches account cookies, never overwrites Settings.json wholesale, and skips mod files you already have). Luckstrap's config lives in `%LOCALAPPDATA%\Luckstrap`, separate from them.

## Documentation

The `?` next to each setting links to its page.

- [FastFlags presets](https://github.com/Elauk-H/Luckstrap/wiki/FastFlags)
- [Game tracking and Discord status](https://github.com/Elauk-H/Luckstrap/wiki/Activity-Tracking)
- [Mods](https://github.com/Elauk-H/Luckstrap/wiki/Mods)
- [Shortcut icons](https://github.com/Elauk-H/Luckstrap/wiki/Shortcut-Icons)
- [Game language](https://github.com/Elauk-H/Luckstrap/wiki/Localisation)
- [Roblox download fails](https://github.com/Elauk-H/Luckstrap/wiki/Unable-to-download-Roblox)
- [Roblox crashes or does not launch](https://github.com/Elauk-H/Luckstrap/wiki/Roblox-crashes-or-does-not-launch)

## FAQ

**Will this get me banned**

No launcher can promise zero ban risk. Luckstrap does not inject into or read/write game process memory, and FastFlags outside Roblox's official allowlist are ignored by the client (per Roblox's announcement, no punishment for those). However, mods that replace local assets (such as custom fonts, cursors or sounds) are restricted by Roblox's Terms of Use on modifying client files and carry account penalty risk — restore defaults on the Mods page or use at your own discretion. Saved account sessions stay on your local machine; never share your cookies.

**Missing .NET runtime**

`Luckstrap-lite.exe` needs the .NET 10 Desktop Runtime; if it is missing, the built-in bootstrapper offers to download and install it on first launch. `Luckstrap-full.exe` includes the runtime and does not need it.

**SSL errors**

Run the network diagnostics in settings.

**Antivirus flags it**

Unsigned binaries get false positives. The source is in this repository.

**Updates**

Checked at launch, downloaded through GitHub mirrors and verified against the release checksums. Settings → Luckstrap → Check for updates runs the check on demand.

## Building

Requires the .NET 10 SDK.

```
dotnet build Bloxstrap.sln -c Release
dotnet test Bloxstrap.Tests/Bloxstrap.Tests.csproj -c Release
dotnet publish Bloxstrap/Bloxstrap.csproj -c Release -r win-x64 --self-contained true -o publish
```

## License

MIT
