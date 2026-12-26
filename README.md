# Antigravity Gemini-chan Neon Live

面向 Windows 10 / 11 **Google Antigravity** 客户端的**开箱即用、零侵入**美化套装：
**75fps 全屏光弧开屏动画 + Windows DWM 硬件加色全界面壁纸 + 官方规范主题插件**。

- **绝对安全零侵入**：不修改任何 Antigravity 客户端文件、不注入 JS / DLL、不开启远程调试端口、不绕过 CSP。
- **下载解压、双击即用**：无需安装 Visual Studio / Node / Python，自动识别任意盘符的 `Antigravity.exe`，安装到 `%LOCALAPPDATA%\AntigravityNeonBoot\`（装完后可直接删除下载压缩包，不影响桌面快捷方式）。
- **文字清晰不蒙灰雾**：基于 Windows DWM `CreateDIBSection` + `UpdateLayeredWindow` 硬件预乘加色（`A = 0`），在深色界面上实现近似 CSS `mix-blend-mode: screen` 的光学效果——纯白文字保持锐利纯白，右侧深黑文件分屏也能清晰透出壁纸，且静置 CPU/GPU 占用接近 `0%`。

---

## 一键套用教程（给下载者看的 3 步指南）

### 第 1 步：下载并解压
- **推荐（最省事）**：在右侧 **Releases** 下载 `antigravity-gemini-neon-boot-v1.0.0.zip` 并解压到任意位置（已内置编译好的 `.exe`，3 秒完成安装）。
- 或直接 `git clone` 本仓库（`install.bat` 会自动调用 Windows 内置 `.NET Framework 4.x` 编译，同样零外部依赖）。

### 第 2 步：双击运行 `install.bat`
双击文件夹里的 **`install.bat`**，脚本会自动完成：
1. 自动识别本机 `Antigravity.exe` 路径（支持自定义盘符）。
2. 自动安装官方规范主题插件到 `%USERPROFILE%\.gemini\config\plugins\gemini-neon-boot\`。
3. 自动将启动器、75fps 开屏视频与全界面壁纸引擎安装到 `%LOCALAPPDATA%\AntigravityNeonBoot\`。
4. 在桌面生成 **Antigravity Boot** 快捷方式（使用原版 Antigravity 图标，不改动你原本的快捷方式）。

### 第 3 步：在 Antigravity 中点一次应用主题
1. 打开 Antigravity，进入 **Settings（设置）> Appearance（外观）> Preset（预设）**（或左侧 **Plugins（插件）> Installed（已安装）> Gemini-chan Neon Live**）：
   - **配合全窗口壁纸使用（推荐）**：点击应用 **`Gemini-chan Neon Live · Overlay`**（深曜石底色，彻底避免对话区双层壁纸重影，顶栏/侧栏/正文/输入框/右侧分屏浑然一体）。
   - **仅用原生主页/对话壁纸**：点击应用 **`Gemini-chan Neon Live`**。
2. 以后直接双击桌面上的 **Antigravity Boot** 启动，即可享受 0.25 秒纯黑秒开 75fps 光弧开屏动画 + 无缝淡入全界面壁纸！（如果装完后没有看到新预设，重启一次 Antigravity 即可自动发现。）

---

## 日常快捷键 & 一键换壁纸

启动后任务栏右下角托盘会出现 Antigravity 壁纸图标，**右键图标即可自由更换任意自己的壁纸图片**：

| 操作 | 效果 |
| :--- | :--- |
| `Ctrl + Alt + W` | 一键开关全界面壁纸（需要精准看图/校色时随时关闭） |
| `Ctrl + Alt + M` | 实时切换 3 种混合模式：`DWM 柔光加色（推荐）` / `DWM 纯加色` / `智能护字半透明` |
| `Ctrl + Alt + ↑ / ↓` | 实时调节壁纸亮度（`8% ~ 50%`，自动保存下次生效） |
| **右键托盘 → 更换壁纸图片...** | 直接选择电脑里任意 `PNG / JPG / BMP` 图片，20ms 内热切换生效 |

> 💡 **兼容性提示**：在绝大多数 Windows 10/11 + 独显/核显上默认的 **DWM 柔光加色** 效果最佳；如果极少数驱动环境下加色模式偏暗或不显示，按一次 `Ctrl + Alt + M` 切到 **智能护字半透明** 即可 100% 通用显示。

---

## 卸载方式

双击安装目录或下载目录里的 **`uninstall.bat`** 即可一键停止壁纸进程、清除桌面快捷方式与插件目录，随后在 Antigravity **Settings（设置）> Appearance（外观）> Preset（预设）** 切回 `Default` 即可完全复原。

---

## 进阶：按自己显示器刷新率重渲染开屏视频（60 / 75 / 120 / 144fps）

默认内置的 `boot.mp4` 为 `1920×1080 @ 75fps`（兼容 60Hz~240Hz 显示器）。如需 1:1 匹配其他刷新率（需本机有 `ffmpeg`）：

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF"
& $csc /nologo /optimize+ /target:exe /out:RenderBootVideo.exe `
  /r:"$wpf\PresentationCore.dll" /r:"$wpf\PresentationFramework.dll" `
  /r:"$wpf\WindowsBase.dll" /r:"$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\System.Xaml.dll" `
  .\launcher\renderer\RenderBootVideo.cs

# 最后一个参数填目标刷新率，如 60 / 75 / 120 / 144
.\RenderBootVideo.exe .\launcher\assets\wall.png .\launcher\renderer\sketch_paths.tsv ffmpeg "$env:LOCALAPPDATA\AntigravityNeonBoot\boot.mp4" 144
```

---

## 项目结构

```text
.
├── install.bat / install.ps1         # 双击一键安装（自动识别客户端路径 + 永久安装目录）
├── uninstall.bat / uninstall.ps1     # 双击一键卸载清理
├── build.ps1                         # 使用系统内置 .NET 4.x 从源码一键编译
├── plugin/gemini-neon-boot/          # 官方规范 Antigravity 主题插件（标准版 + Overlay 版）
└── launcher/
    ├── AntigravityBoot.cs            # 原生 WPF 75Hz 全屏开屏启动器源码
    ├── AntigravityWall.cs            # 原生 Win32 DWM 硬件加色全界面壁纸源码（支持托盘换图）
    ├── renderer/                     # 自定义帧率 1080p 开屏视频渲染器与 266 条光弧路径
    └── assets/                       # boot.mp4 (75fps)、wall.png (1080p)、wall-original.webp
```

---

## 致谢与许可

- 冬日雪山 Gemini-chan 角色原图源自开源项目 `furinamikuvn/antigravity-custom-theme-mod` 中的 `wallpapergeminichan-poster.webp`，版权归原作者所有；用户可通过托盘右键 **更换壁纸图片...** 随时替换为自有素材。
- 本项目源码采用 [MIT License](./LICENSE) 开源。
