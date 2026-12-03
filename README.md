# DesktopPocket - 手机式桌面图标收纳盒

一款轻量的 Windows 原生桌面小程序，仿照手机桌面“应用文件夹”的交互方式，将桌面上的快捷方式、网页链接、文档、图片、压缩包等按分类收纳进圆角半透明桌面卡片中。

## 核心特性

1. **桌面九宫格缩略预览**：每个收纳盒在桌面上显示为半透明圆角卡片，内部直接展示最多 9 个真实系统缩略图标，不用打开文件夹就能看清里面有哪些应用和文件。
2. **双击打开 + 拖拽管理**：展开浮窗内支持双击打开应用、盒内拖动排序、拖到其他收纳盒卡片转移，以及右键“固定位置”锁定卡片。
3. **双桌面扫描与安全还原**：
   - 同时扫描当前用户桌面与公共桌面，支持管理员提权处理受保护的公共桌面快捷方式。
   - 所有被收纳的桌面图标与文件均安全托管在 `%LocalAppData%\DesktopPocket\Vault`，支持随时**一键还原回桌面**。
4. **标准软件安装与更新机制**：
   - 程序安装目录：`%LocalAppData%\Programs\DesktopPocket\DesktopPocket.exe`
   - 数据存储目录：`%LocalAppData%\DesktopPocket\`（更新不丢失配置和收纳文件）
   - 支持语义化版本号显示（如 `v1.0.0`）、开机自启动以及一键更新安装与桌面快捷方式同步。

## 编译与安装更新

* **一键编译并安装/更新到标准目录（推荐）**：

```powershell
powershell -ExecutionPolicy Bypass -File .\install_update.ps1
```

该脚本会自动编译最新版本、停止旧进程、删除旧程序文件、安装新版到 `%LocalAppData%\Programs\DesktopPocket`，并自动在桌面和开始菜单创建/更新 `DesktopPocket.lnk` 快捷方式后启动新版。

* **仅编译不安装**：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
