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
  <a href="README.md#english">English README</a> ·
  <a href="https://github.com/hckerelauk-git/Luckstrap/releases">GitHub Releases</a>
</p>

<p align="center">
  <a href="https://github.com/hckerelauk-git/Luckstrap/releases/latest"><img src="https://img.shields.io/github/v/release/hckerelauk-git/Luckstrap?label=%E6%9C%80%E6%96%B0%E7%89%88%E6%9C%AC&color=3ddc5a" alt="Latest release"></a>
  <a href="https://github.com/hckerelauk-git/Luckstrap/blob/main/LICENSE"><img src="https://img.shields.io/github/license/hckerelauk-git/Luckstrap?label=%E5%BC%80%E6%BA%90%E5%8D%8F%E8%AE%AE&color=blue" alt="License"></a>
</p>

## ▶ 实机演示视频（B站 · 46 秒）

<p align="center">
  <a href="https://www.bilibili.com/video/BV1aqS7zyEwD/">
    <img src="https://luckstrap.elauk.top/assets/bili-cover.jpg" alt="Luckstrap 实机演示视频（点击在 B 站观看）" width="720">
  </a>
  <br>
  <a href="https://www.bilibili.com/video/BV1aqS7zyEwD/"><b>👉 点击图片去 B 站看完整演示</b></a>
</p>

## ⚡ 国内高速下载（镜像直连，无需翻墙）

| 版本 | 体积 | 适合谁 | 国内镜像下载（推荐） | GitHub 备用 |
| --- | --- | --- | --- | --- |
| **Lite 轻量版**（推荐） | 13 MB | 已装 .NET 10，或愿意顺手装一次运行时 | **[🚀 国内秒下 Lite](https://luckstrap.elauk.top/dl/v3.6.4/Luckstrap-lite.exe)** | [GitHub](https://github.com/hckerelauk-git/Luckstrap/releases/download/v3.6.4/Luckstrap-lite.exe) |
| **Full 完整版** | 178 MB | **怕折腾、想下完双击就用**：自带运行时，不用额外装任何东西 | **[🚀 国内秒下 Full](https://luckstrap.elauk.top/dl/v3.6.4/Luckstrap-full.exe)** | [GitHub](https://github.com/hckerelauk-git/Luckstrap/releases/download/v3.6.4/Luckstrap-full.exe) |
| .NET 10 桌面运行时 | 57 MB | 只在用 Lite 版且提示缺 DLL 时需要装一次 | **[📦 国内秒下运行时](https://luckstrap.elauk.top/dl/runtime/dotnet-10-desktop-runtime-win-x64.exe)** | [微软官网](https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe) |

> **下载后双击没反应 / 提示缺少 DLL？** 这是电脑没装 .NET 10 桌面运行时，点上面第三行「国内秒下运行时」装一次（以后都不用再装）就能正常打开了。不想装运行时请直接下 **Full 完整版**。
>
> 版本校验文件：`SHA256SUMS.txt`（见 [Releases](https://github.com/hckerelauk-git/Luckstrap/releases)）。也可以去 [官网首页](https://luckstrap.elauk.top/) 查看图文说明。

## 界面预览

<table>
  <tr>
    <td width="50%"><img src="https://luckstrap.elauk.top/assets/screens/zh-luckstrap.png" alt="主界面"></td>
    <td width="50%"><img src="https://luckstrap.elauk.top/assets/screens/zh-friends.png" alt="好友与加入游戏"></td>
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
- **网络诊断**：检测启动链路上各域名的连通性
- **Discord 状态**：显示当前游戏与服务器，支持 BloxstrapRPC
- **FastFlags**：编辑器、预设、方案、旧版客户端
- **模组**：死亡音效、鼠标指针、字体、表情
- **进程优先级**：设置 Roblox 进程的优先级
- **崩溃报告**：异常现场保存在本地并自动脱敏，可一键带报告去 GitHub 开 issue
- **界面**：多种启动器风格，设置页可搜索，跟随系统语言

## 从 Bloxstrap 迁移

覆盖安装即可。配置目录为 `%LOCALAPPDATA%\Luckstrap`，与 Bloxstrap 分开。

## 文档

设置里每个选项右边的 `?` 都指向对应的说明页。

- [FastFlags 预设](https://github.com/hckerelauk-git/Luckstrap/wiki/FastFlags)
- [游戏跟踪与 Discord 状态](https://github.com/hckerelauk-git/Luckstrap/wiki/Activity-Tracking)
- [模组](https://github.com/hckerelauk-git/Luckstrap/wiki/Mods)
- [快捷方式图标](https://github.com/hckerelauk-git/Luckstrap/wiki/Shortcut-Icons)
- [游戏语言](https://github.com/hckerelauk-git/Luckstrap/wiki/Localisation)
- [下载 Roblox 失败](https://github.com/hckerelauk-git/Luckstrap/wiki/Unable-to-download-Roblox)
- [Roblox 崩溃或无法启动](https://github.com/hckerelauk-git/Luckstrap/wiki/Roblox-crashes-or-does-not-launch)

## 常见问题

**会被封号吗**

Luckstrap 不注入游戏进程、不读写游戏内存。FFlag 不在 Roblox 官方白名单内时只是被客户端忽略（不生效，官方说明不因此处罚）；但自定义字体、光标、音效等模组会替换本地游戏资源，属于官方用户条款中的灰色地带，请自行权衡使用。多账号登录态仅保存在本机，请勿把账号 Cookie 分享给他人。

**提示缺少 DLL**

`Luckstrap-lite.exe` 需要 .NET 10 桌面运行时，`Luckstrap-full.exe` 不需要。

**SSL 错误**

在设置中运行「网络诊断」。

**杀毒软件报毒**

未签名的程序可能被误报。源码在本仓库，可自行编译。

**自动更新**

启动时检查更新，通过 GitHub 镜像下载并按 release 里的校验和核对 SHA-256。设置 → Luckstrap → 检查更新 可以手动查一次。

## 许可

MIT

