# 显卡驱动助手（GraphicsDriverAssistant）

一个开源的 Windows 桌面工具：识别本机显卡后，直接查 NVIDIA 驱动的完整历史版本，挑一个版本就能下载。

[![License: MPL-2.0](https://img.shields.io/badge/License-MPL%202.0-brightgreen)](LICENSE)
[![Build](https://github.com/GSpaceKS/GraphicsDriverAssistant/actions/workflows/build.yml/badge.svg)](https://github.com/GSpaceKS/GraphicsDriverAssistant/actions/workflows/build.yml)
[![Version](https://img.shields.io/github/v/release/GSpaceKS/GraphicsDriverAssistant?include_prereleases&label=version)](https://github.com/GSpaceKS/GraphicsDriverAssistant/releases)

![主界面（深色）](assets/screenshot-main.jpg)

<details>
<summary>浅色主题</summary>

![主界面（浅色）](assets/screenshot-light.jpg)

</details>

## 软件初衷

NVIDIA 官方驱动页面默认只给最近的几条，想找一个旧版本得自己反复试版本号，太麻烦。于是想写一个软件来一键获取目标显卡的驱动的软件。

## 它能做什么

- **自动识别本机**：读取显卡型号、系统版本、当前驱动号，选中后直接对应到正确的产品系列与系统。
- **与官网类似的产品定位**：型号类别 → 产品系列 → 具体型号；型号可搜索，回车/鼠标点击自动跳到对应系列，找不到时自动切到全局搜索。
- **查历史版本**：按驱动类型（Game Ready / Studio）、通道（正式版 / BETA）、驱动制式（DCH / 标准版）过滤，一次最多加载 50 条。
- **三阶段渐进加载**：同时请求 6 / 30 / 50 条，先到先显示，约 1.5 秒出首屏，后台补齐到 50 条。
- **版本精确搜索**：列表里没有的版本，可以在搜索框输入完整版本号，直接到 NVIDIA CDN 探测它是否存在。
- **下载队列**：多任务并行、每任务多线程分段下载、断点续传、暂停/继续/取消/失败重试；关闭窗口后队列保留，下次启动可以接着下。
- **设置与缓存**：并发数、线程数、下载目录、关闭行为可配置；产品目录本地缓存 7 天，也可以手动刷新。
- **主题**：跟随系统 / 浅色 / 深色，界面配色仿 VS Code；浅色、深色主题使用相同的布局与配色语义。
- **检查更新**：从 GitHub Releases 获取新版本，支持 Dev / Beta / 正式版通道，可选填 GitHub 令牌提高 API 限额。
- **AMD**：同样支持 AMD 显卡的驱动目录与历史版本查询。

## 界面截图

![设置页（深色）](assets/screenshot-settings.jpg)

![更新页（深色）](assets/screenshot-update.jpg)

## 系统要求

- Windows 10 / 11
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)（或使用自带运行时的发布包）
- 需要能访问 `www.nvidia.cn`、`cn.download.nvidia.cn`、`gfwsl.geforce.cn`、`www.amd.com` 等域名

## 说明

- 本工具只调用 NVIDIA / AMD 公开的查询页面与 CDN，不做任何鉴权绕过。
- 驱动的版权归 NVIDIA / AMD 所有，工具只是提供查询和下载入口。
- 本项目是第三方开源工具，与 NVIDIA、AMD 官方无关。

## 许可证

本项目基于 [Mozilla Public License 2.0](LICENSE) 开源。

你可以自由使用、修改和分发本项目。**如果修改了源码并以源码形式分发，被修改的文件必须继续以 MPL-2.0 开源。**