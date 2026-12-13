<div align="center">
  <img src="https://raw.githubusercontent.com/OsmiumRemote/Osmium/master/assets/osmium_logo.svg" alt="Osmium Logo" width="128" />
  <h1><a href="https://github.com/alexzhong233/Osmium">Osmium (Personal Fork)</a></h1>
</div>

> [!IMPORTANT]
> **这是 [`alexzhong233/Osmium`](https://github.com/alexzhong233/Osmium) 个人定制分支（Fork），并非官方仓库。**
> - 官方原版仓库与官方正式发布页：[`OsmiumRemote/Osmium`](https://github.com/OsmiumRemote/Osmium) | [官方 Releases](https://github.com/OsmiumRemote/Osmium/releases)
> - 如遇到原版通用问题或需要向官方反馈，请前往上游仓库提交 Issue；本仓库仅用于同步上游源码并提供个人增强功能与多端统一版本自编译包。

![Platform](https://img.shields.io/badge/Platform-Windows%2011%20%7C%20macOS%20%7C%20Android%20%7C%20iOS%20(Unsigned)-brightgreen)
![Protocol](https://img.shields.io/badge/Unified%20Version-v1.3.1.0-blue)
[![License](https://img.shields.io/badge/License-Apache_2.0-orange)](LICENSE)

### 基于上游 [OsmiumRemote/Osmium](https://github.com/OsmiumRemote/Osmium) 的低延迟远程桌面协助与游戏串流软件（四端统一版本构建）

- [English](./README.md)
- [本 Fork Releases 下载页](https://github.com/alexzhong233/Osmium/releases)
- [上游官方 Web 网页端](https://web.osmiumremote.org) - [OsmiumWeb 开源仓库](https://github.com/OsmiumRemote/OsmiumWeb)
- [Linux x86_64 与 ARM64 构建说明](./linux/README.md)

---

## 本 Fork 的主要定制与修复

相比上游 [`OsmiumRemote/Osmium`](https://github.com/OsmiumRemote/Osmium)，本仓库主要包含以下增强与整合：

1. **Windows 被控端远程连入自动唤醒显示器 & 电源保活**：
   - 使用句柄级 `PowerCreateRequest` / `PowerSetRequest`（申请系统与显示器常亮权限，在 `powercfg /requests` 中显示为 `"Osmium remote host session"`，断开会话自动释放）。
   - 通过 `GUID_CONSOLE_DISPLAY_STATE` 探测实时显示状态：**仅在显示器处于熄屏/变暗或采集初始化失败时**触发鼠标脉冲与 `SYSTEM` 输入代理双路唤醒（兼容锁屏安全桌面），屏幕本身亮着时零输入扰动。
   - 在 **设置 → 采集与安全 → 声音与权限** 中新增「**远程连入时自动唤醒显示器**」开关（默认开启，扩展虚拟屏不触发）。
2. **四端协议版本统一至 `v1.3.1.0`**：
   - 对齐 Windows、macOS、Android、iOS 四端版本到 `1.3.1.0`（修复上游将 Windows 最低支持版本升至 `1.3.1.0` 后，旧版移动端与停留在 `1.3.0.0` 的 macOS 端被拒连的问题）。
3. **macOS CI 构建修复**：
   - 在 [Build Mac.yml](./.github/workflows/Build%20Mac.yml) 中跳过不存在 `mac/test` 目录时的 `flutter test`，确保 GitHub Actions 可直接产出通用架构 `.dmg`。
4. **macOS 主控端输入与触控板修复**：
   - 修正 `mac/lib` 中鼠标右键/中键协议编号反转的问题（按引擎协议对齐 `1=左键, 2=中键, 3=右键`，包含交换左右键设置与手柄模拟鼠标模式）。
   - 补全 `onPointerPanZoomUpdate` 触控板双指滚动支持，并使原生指针捕获路径同样遵守「交换左右键」设置。
5. **Android 无线扩展副屏体验与兼容增强**：
   - 修复 `AMediaCodec` 回退档位强塞 4K `MAX_WIDTH`/`MAX_HEIGHT` 导致的兼容性黑屏，隔离副屏分辨率/帧率与会中码率/HDR 调整状态，并在副屏握手时关闭 `'audio-sep-v2'` 独立音频声明。
   - 上报 Android 真实物理屏幕尺寸（`physicalWidthMm` / `physicalHeightMm`）与刷新率以改善宿主机 DPI 缩放，为 macOS 宿主机（`AppleHost.mm`）补齐高 PPI 虚拟屏 Retina `hiDPI` 模式，并修复 Windows `PeerDevicePage` 对 macOS 副屏的判断一致。
   - 新增连前及会中清晰度/缩放预设（原生 / 舒适缩放 / 1080P / 2K）、帧率上限（原生 / 60 / 90 / 120）、方向切换（横屏 / 竖屏 / 跟随设备）及副屏专属全屏界面（默认折叠侧栏、纯显示防误触开关与精简控制面板）。
6. **macOS 被控端 WAN 丢包韧性增强**：
   - `AppleHost.mm` 现已协商 `kPeerCapVideoFec` 能力，按对端丢包反馈生成 Reed-Solomon FEC 校验包（`VideoFecChunk`，120 分片块），并通过串行化 `VideoKeyChunkNack` 重传修复丢失的关键帧分片（WAN 限速发送），仅在缓存未命中时回退到限频关键帧请求。

---

## 各端安装包说明（来自本 Fork Releases）

前往本仓库的 [Releases](https://github.com/alexzhong233/Osmium/releases) 获取四端统一 `v1.3.1.0` 构建产物：

- **Windows（x64）**：`Osmium-Installer-win-x64-*.exe` / 便携版 `Osmium-Portable-win-x64-*.zip`（已内置 .NET 11 自包含运行时；更新被控端服务时建议先退出正在运行的 Osmium 再覆盖安装）。
- **macOS（Universal `arm64` + `x86_64`）**：`Osmium-macOS-*.dmg`（已合并上游锁屏与亮屏修复，协议版本对齐 `1.3.1.0`）。
- **Android（`arm64-v8a` / `x86_64`）**：使用调试/自签证书打包的 `.apk`（签名与官方版不同，首次安装前请先卸载官方 Android 客户端）。
- **iOS（`arm64`）**：`Osmium-iOS-unsigned.ipa`（未签名包，需通过自签名/侧载工具签名安装）。

---

## 上游原生功能特性

- **高帧率串流**：支持 4K+ 与最高 240FPS H.264/HEVC/AV1 编解码，支持 HDR 与 YUV 4:4:4 色彩模式
- **双向音频**：支持被控端系统音频串流、主控端麦克风透传与虚拟音频切换
- **手柄与外设**：内置手柄支持与自定义键位映射，支持主机/虚拟/智能鼠标模式、多点触控与可选虚拟外设驱动
- **远程协助**：支持多显示器切换、隐私屏、双向剪贴板同步、文件传输与远程 Shell 协助
- **无人值守与电源**：支持系统服务开机自启、Wake-on-LAN 网络唤醒、远程关机/重启/睡眠/锁屏、应用快速启动与 Ctrl+Alt+Del
- **网络连接与安全**：优先 P2P 直连并自动回退中继，支持端到端加密传输、两步验证与多设备管理

## 注意事项

- Windows 发行包内置 `.NET 11` 运行时；从源码构建 Windows 客户端需安装对应 `.NET 11 SDK` 与 MSVC 工具链。
- 安装虚拟外设驱动或配置 Windows 系统服务自启需要**管理员权限**。
- 物理显示器如果被手动按电源键彻底断电（而非待机熄屏），软件无法从系统侧点亮，需使用虚拟显示器或显卡欺骗器。
- **原版安全漏洞与问题反馈**请遵循上游 [SECURITY.md](./SECURITY.md) 与 [SUPPORT.md](./SUPPORT.md)。

## 致谢与上游项目

本项目基于 [**OsmiumRemote/Osmium**](https://github.com/OsmiumRemote/Osmium)（MIT License）构建与扩展，感谢上游作者与所有贡献者。
