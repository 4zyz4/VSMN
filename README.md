# VSMN 虚拟环绕声组网

VSMN 把一台 Windows 电脑变成环绕声转发中心：主机上的虚拟 4.0 / 5.1 / 7.1 声卡接收播放软件的声音，再按你的映射把每个虚拟声道转发到本机任意扬声器声道，或者转发到同一局域网内的手机、平板和另一台电脑的浏览器。

技术栈：.NET 10、Avalonia 12、GKMD 4.13（纯音频 UAC1 USB 设备）、NAudio 3.4（WASAPI）、ASP.NET Core / Kestrel、QRCoder。

![桌面端界面](docs/screenshots/desktop.png)

![手机端网页](docs/screenshots/mobile.png)

> 截图来自普通权限预览模式，因此顶部显示“预览模式”，虚拟声卡处于未创建状态。管理员启动时会自动创建 GKMD 虚拟声卡。

## 下载

Windows x64 安装包发布在 [GitHub Releases](https://github.com/4zyz4/VSMN/releases/latest)：下载 `VSMN_Setup_1.0.1_x64.exe` 后以管理员权限运行即可。安装包会预装 GKMD 的 USB/IP 驱动并添加专用网络防火墙规则。

## 功能

- **虚拟声卡**：通过 GKMD 创建名为 `VSMN Virtual Surround` 的纯音频 UAC1 USB 设备，Windows 将其识别为普通播放设备。
  - 声道布局：2.0 立体声、4.0 四声道、5.1 环绕声、7.1 环绕声。
  - 采样率：44.1 kHz、48 kHz、96 kHz（16-bit PCM）。
  - 受 USB 2.0 高速等时包 1023 字节上限限制，96 kHz 仅支持 2.0 和 4.0；5.1 和 7.1 在 44.1 / 48 kHz 下可用。界面会自动禁用非法组合。
  - 更改布局后点击“应用并重建”，VSMN 按扬声器位置迁移已有路由（例如 4.0 的后置左、后置右切到 5.1 后仍接到后置声道）。
- **网页音频节点**：主机启动内嵌网页服务并显示访问地址与二维码；支持在多张活动 IPv4 网卡之间切换，切换后自动重启监听并刷新地址与二维码。网页服务同时监听所选网卡地址与本机回环地址 `127.0.0.1`。
  - 设备打开网页后自动注册到主机左侧；点击“启用音频输出”后成为浏览器音频输出设备。
  - 主机本机浏览器建议点击“打开 ↗”（打开 `http://127.0.0.1:<端口>`）；直接输入显示的局域网地址时，本机请求会自动跳转到回环地址。
  - 网页端可选择 1.0 单声道、2.0 立体声、4.0 四声道；切换布局会自动重连，主机同步更新声道卡片并清理失效路由。
  - 断线、虚拟声卡重建或主机切换网卡后，网页会自动重连，并使用浏览器本地 ID 恢复之前的路由。
- **网页横屏**：自动检测屏幕方向，横屏时使用三栏横屏布局，适配常见手机横屏尺寸（如 844×390、667×375、568×320）且无需纵向滚动。
  - 手持设备竖屏时会自动将整个界面旋转 90° 以横屏方式呈现；检测到设备转为横屏后自动恢复正向显示。
  - 手持设备点击“启用音频输出”时，会尝试进入全屏并锁定横屏（Android Chrome 等支持时生效）；不支持锁定或全屏的浏览器则由自动旋转兜底。
  - PC 浏览器按窗口宽高比自动切换：宽屏为三栏布局，窄竖屏窗口保持纵向堆叠布局，不会强制旋转。
- **屏幕常亮**：启用音频时自动开启屏幕常亮，暂停音频时自动关闭；顶部“屏幕常亮”状态按钮也可手动开关，悬停可查看当前使用的方式。
  - 优先使用浏览器系统 Screen Wake Lock API：主机本机浏览器点击“打开 ↗”或访问回环地址 `http://127.0.0.1:<端口>` 时属于安全上下文，可直接申请系统唤醒锁；在主机浏览器中输入局域网地址打开页面时，服务端也会自动将其跳转到回环地址（其他设备不受影响）。
  - 手机或其他电脑通过局域网 HTTP 地址访问时不是安全上下文，无法使用系统唤醒锁，页面会自动改用内嵌的静音循环短视频兜底（H.264/AAC MP4 与 VP8/Vorbis WebM 双源，176×144，约 1.2 秒循环，带数字静音音轨，以 2 像素、极低透明度留在视口内播放，并按 NoSleep.js 的方式用 `timeupdate` 回到开头循环）。
  - 视频兜底会先尝试“有声”播放（音轨为数字静音，不会发出声音），被浏览器拒绝时再退回静音播放；页面回到前台或再次触摸页面时自动重试。
  - 两种方式都不可用时按钮显示“屏幕常亮 不可用”，可点击重试。
- **实体声道卡片**：左侧按设备分组展示所有网页设备的声道卡片，以及本机所有活动 WASAPI 输出设备的每个声道（通过设备声道掩码识别前置、中置、低音炮、后置、侧置等位置；自动排除 `VSMN Virtual Surround` 自身，避免回环）。
- **分声道音量控制**：每张实体声道卡片（网页设备与本机输出设备）下方都有独立的“音量”滑块和百分比读数，可在 0% 到 100% 之间分别调整每个接入声道的输出音量。
  - 本机输出设备卡片直接调整 Windows 系统输出设备的真实音量（通过 WASAPI `IAudioEndpointVolume` 按声道设置端点音量），与系统音量合成器、键盘音量键和 Windows 声音设置保持一致；外部调整系统音量后，界面读数会在约 3 秒内同步，混音链路不再叠加本地软件增益。
  - 网页设备卡片仍在主机端应用软件增益（位于目标声道混音之后、限幅之前，网页端无需改动），并随路由一起保存到设置文件，重启或网页设备重连后自动恢复；0% 即静音并被持久化。
  - 拖动滑块实时生效（无需点击应用或重建），不会触发声道卡片拖拽；松开后数值显示保留整数百分比。尚未建立路由的声道也可以预先设置音量。
- **声场与拖拽路由**：右侧按实际方位绘制虚拟声道节点（4.0 位于四个角落，5.1 / 7.1 包含中置、低音炮、后置和侧置）。把左侧任意声道卡片拖到右侧虚拟声道节点即可建立映射。
  - 每个虚拟声道同一时间保留一个目标，重新拖入会覆盖原目标。
  - 多个虚拟声道可以映射到同一个实体声道，混音后限幅到 [-1, 1]。
  - 可直接在节点或路由表中断开单条路由，也可以一次清空全部路由。
- **配置持久化**：自动保存布局、采样率、端口、首选网卡、路由表与网页设备声道音量到 `%LOCALAPPDATA%\VSMN\settings.json`（本机设备音量由 Windows 自身按输出端点保存）。
- **Windows 后台托盘**：程序运行时在任务栏通知区域显示 VSMN 托盘图标；点击主窗口关闭按钮（或按 Alt+F4）时隐藏到托盘，网页服务、虚拟声卡与音频路由继续在后台运行。
  - 左键单击托盘图标恢复并置前主窗口；右键菜单提供“显示主界面”与“退出 VSMN”。
  - 鼠标悬停托盘图标显示当前网页服务状态、已连接设备数与路由数，例如“VSMN 环绕声组网 在线 1 台设备 2 条路由”。
  - 只允许运行一个正式实例：程序驻留托盘时再次启动 `VSMN.exe` 或桌面快捷方式，会直接唤醒已有窗口，不会重复启动网页服务或虚拟声卡（`--no-elevate` 预览实例使用独立作用域，可与正式实例并存）。
  - Windows 关机、注销或安装程序请求关闭时，窗口正常关闭并完成后台清理，不会被托盘拦截。
- **中文纯核心描述界面**：深色黑灰配色、直角、黄色仅作为状态与主操作强调色；全界面使用空格分隔，不使用英文装饰文案。

## 使用流程

1. 以管理员身份启动 VSMN（安装包启动或双击 `VSMN.exe` 时会自动请求 UAC 提权）。
2. 首次启动时，如系统缺少 GKMD 自带的 USB/IP 传输驱动，VSMN 会自动安装；如提示需要重启 Windows，请重启后再次打开。
3. 在播放软件（或 Windows 声音设置）中选择输出设备 `VSMN Virtual Surround`。
4. 在“实体声道”区域选择要使用的声道卡片，拖到右侧对应的虚拟声道节点：
   - 例如把网页设备的 `L 左` 拖到 `FL 前置左`；
   - 把本机 `Realtek(R) Audio` 的 `FL 前置左` 拖到 `FR 前置右`。
5. 按需拖动各实体声道卡片下方的“音量”滑块，分别设置每个接入声道的输出音量（0% 到 100%）：本机输出卡片直接调整对应 Windows 输出设备的真实音量，网页设备卡片调整主机端软件增益并自动保存。
6. 手机或另一台电脑连接同一局域网，扫描“扫码加入”旁的二维码或直接输入顶部地址。网页会自动使用横屏布局（手机竖屏时会自动旋转成横屏）；点击“启用音频输出”即可开始播放，同时自动开启屏幕常亮并尝试全屏锁定横屏。如果要在主机本机浏览器中测试音频节点，请点击“打开 ↗”（使用回环地址，可使用系统级屏幕常亮）；直接输入顶部局域网地址时本机访问也会自动跳转到回环地址。
7. 修改声道布局或采样率后，点击“应用并重建”。重建期间网页会短暂断开并自动恢复。
8. 需要让 VSMN 在后台继续转发时，直接关闭主窗口即可隐藏到托盘；要完全退出程序，请右键单击任务栏托盘中的 VSMN 图标并选择“退出 VSMN”。

> 浏览器要求用户手势才能播放声音，因此网页必须先点击一次“启用音频输出”。移动端自动旋转/全屏锁定/屏幕常亮均需要浏览器支持；锁屏或切到后台时系统仍可能暂停网页音频。页面顶部“屏幕常亮”按钮会显示当前状态，可点击手动开关或重试。

## 运行要求

- Windows 10 / 11 x64（当前不提供 Linux 端）。
- 运行已发布的单文件版本不需要安装 .NET；从源码构建需要 .NET 10 SDK。
- 创建 GKMD 虚拟 USB 音频设备、安装 USB/IP 传输驱动需要管理员权限。普通权限启动会进入预览模式：网页服务、本机声卡枚举、布局与拖拽路由仍可使用，但不会创建虚拟声卡。
- 开发时可在命令行使用 `--no-elevate`（或环境变量 `VSMN_NO_ELEVATE=1`）跳过自动提权，直接进入预览模式。

## 构建

```powershell
# 克隆仓库（含 GKMD 子模块）
git clone --recursive https://github.com/4zyz4/VSMN.git
cd VSMN

# 已经克隆过仓库但 third_party/GKMD 为空时执行
git submodule update --init --recursive

# 还原并构建
dotnet build VSMN.sln -c Debug

# 运行核心单元测试
dotnet test tests\VSMN.Core.Tests\VSMN.Core.Tests.csproj

# 调试构建预览模式（不创建虚拟声卡）
src\VSMN.App\bin\Debug\net10.0-windows\VSMN.exe --no-elevate

# Debug 构建还支持 --demo-audio：在预览模式下合成多声道测试音，
# 用于在没有管理员权限时验证网页与本地声卡的路由链路。
src\VSMN.App\bin\Debug\net10.0-windows\VSMN.exe --no-elevate --demo-audio
```

`VSMN.App` 通过 `ProjectReference` 引用 `third_party\GKMD\GKMD.csproj`，并把 GKMD 的 `LICENSE` 与 `Resources\THIRD-PARTY-NOTICES.txt` 复制到发布目录的 `licenses\` 下。GKMD 4.13.0 源码作为 Git 子模块放在 `third_party/GKMD`（上游仓库 [4zyz4/GKMD](https://github.com/4zyz4/GKMD)）；更新 GKMD 时在子模块中切换到目标提交，再提交 VSMN 中更新的子模块指针即可。

### 发布与 Inno Setup 7 安装包

```powershell
# 一键发布 win-x64 单文件并编译安装包
powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
```

脚本会执行：

1. `dotnet publish` 生成自包含单文件 `artifacts\publish\win-x64\VSMN.exe`；
2. 调用 Inno Setup 7 的 `ISCC.exe` 编译 `installer\VSMN.iss`；
3. 生成 `installer\Output\VSMN_Setup_1.0.1_x64.exe`。

安装包行为：

- 以管理员权限安装到 `Program Files\VSMN`，附带桌面快捷方式（可选）。
- 静默执行 `VSMN.exe --install-usbip` 预装 GKMD 自带的签名 USB/IP 传输驱动。
- 为 `VSMN.exe` 添加专用网络入站防火墙规则 `VSMN (Private)`，便于手机访问内嵌网页服务。
- 卸载时移除防火墙规则并调用 `VSMN.exe --uninstall-usbip` 清理 GKMD 的安装记录。
- 首次运行如提示需要重启，请在重启后再使用虚拟声卡。

## 维护命令

`VSMN.exe` 支持以下无界面命令（安装包与卸载程序使用）：

| 命令 | 作用 | 退出码 |
| --- | --- | --- |
| `--install-usbip` | 安装或修复 GKMD 的 USB/IP 传输驱动 | 0 成功，3010 需要重启，1 失败 |
| `--uninstall-usbip` | 移除 GKMD 安装的传输驱动与相关记录 | 0 成功，3010 需要重启，1 失败 |
| `--usbip-status` | 只读探测驱动状态 | 0 可用，2 未安装，3010 需要重启，1 探测失败 |

日志写入 `%LOCALAPPDATA%\VSMN\logs\usbip-maintenance.log`。

## 项目结构

```
VSMN/
├─ src/
│  ├─ VSMN.Core/                 纯逻辑库（可跨平台、可单元测试）
│  │  ├─ Audio/                  声道布局、位置、UAC1 包预算、PCM 转换、环形缓冲
│  │  ├─ Routing/                路由表、混音器、按位置迁移路由
│  │  ├─ Protocol/               网页音频二进制包头
│  │  └─ Models/                 设置模型、拖拽载荷
│  └─ VSMN.App/                  Avalonia 12 桌面前端 + 内嵌服务
│     ├─ Services/               GKMD 虚拟声卡、NAudio 本机输出、Kestrel 服务、音频引擎
│     ├─ ViewModels/             主视图模型与展示模型
│     ├─ Views/                  主窗口 XAML 与拖拽处理
│     ├─ Controls/               声场绘制、节点布局面板、网格底纹
│     ├─ Web/                    内嵌网页客户端（HTML / CSS / JS，编译为嵌入资源）
│     ├─ Assets/                应用图标
│     ├─ App.axaml / .cs         托盘图标、托盘菜单、应用生命周期
│     └─ Program.cs              自动提权、单实例唤醒、驱动维护命令、Avalonia 入口
├─ tests/VSMN.Core.Tests/        xUnit 单元测试（53 个）
├─ third_party/GKMD/             GKMD 4.13 子模块（纯音频 UAC1 设备与 USB/IP 驱动，MIT）
├─ installer/VSMN.iss            Inno Setup 7 安装脚本
├─ scripts/                      图标生成、发布、安装包构建脚本
└─ docs/screenshots/             README 截图
```

`VSMN.App` 通过 `ProjectReference` 引用 `third_party\GKMD\GKMD.csproj`。GKMD 4.13.0 源码（上游仓库 [4zyz4/GKMD](https://github.com/4zyz4/GKMD)，MIT）作为 Git 子模块位于 `third_party/GKMD`；更新 GKMD 时在子模块中切换到目标提交并提交 VSMN 的子模块指针，无需手动复制多份源码。

## 音频链路

```
播放软件 / Windows 混音
        │  PCM 16-bit 写入 UAC1 虚拟声卡
        ▼
GKMD 纯音频 USB 设备 (VSMN Virtual Surround)
        │  FramesReceived：按 1 ms 等时节奏交付交错 PCM
        ▼
VSMN.AudioEngine
        │  按路由表分组混音（每个目标一条总线，限幅）
        ├─► 本机 WASAPI 输出（NAudio WasapiOut，按虚拟时钟推流，自动转换到设备混音格式）
        └─► 网页设备（每客户端 2 秒环形缓冲 → WebSocket 二进制 PCM 包）
                                      │
                                      ▼
                         浏览器 Web Audio：ScriptProcessorNode
                         预缓冲 25 ms → 线性重采样到 AudioContext.sampleRate → 输出
```

说明：

- **网页音频不使用 AudioWorklet**：局域网 HTTP 地址不是安全上下文，`AudioWorklet` 在普通 HTTP 下不可用；因此网页端使用兼容性更好的 `ScriptProcessorNode`，优先使用 512 帧块（约 10.7 ms，依次回退到 1024 / 2048），并内置环形缓冲、25 ms 预缓冲、高水位修剪（超过 45 ms 时丢弃最旧数据回到 25 ms）与重采样，支持自动重连和采样率变化后的重建。重采样步长会按 FIFO 水位相对 25 ms 目标的偏差做最大 ±0.5% 的微调，抵消主机虚拟时钟与浏览器 `AudioContext` 时钟的长期漂移。主机侧每个客户端会话以 10 ms 小包发送，发送节奏由音频时钟驱动（不依赖 Windows 定时器粒度），发送环积压超过 30 ms 时丢弃最旧数据回到 10 ms，网络短暂阻塞恢复后不会再把旧的积压音频一次性灌给浏览器。
- **网页方向与常亮的兜底**：Kestrel 同时监听所选网卡的局域网地址与 `127.0.0.1`；本机浏览器请求 `/` 或 `/index.html` 时，服务端会把来自本机（远端地址等于所选网卡地址）的请求 302 跳转到 `http://127.0.0.1:<端口>`，让主机浏览器获得安全上下文并使用 Screen Wake Lock API。其他设备访问局域网 HTTP 地址时不是安全上下文，`navigator.wakeLock` 不可用；网页改为在 `<video>` 元素中播放内嵌的 1.2 秒 176×144 静音视频（MP4 H.264/AAC 与 WebM VP8/Vorbis 双源，带数字静音音轨，音频电平 -91 dB），以 2 像素、透明度 0.01 固定在视口左上角；播放时先不静音（利用静音音轨满足移动浏览器的媒体播放判定），被拒绝时再静音播放，MP4 通过 `timeupdate` 回到开头循环。方向处理同时监听 `resize`、`orientationchange`、`screen.orientation.change`、`fullscreenchange` 与 `visualViewport.resize`，以 `innerWidth > innerHeight` 判断实际横屏；手持设备且竖屏时给 `<html>` 加上 `force-rotate`，将页面容器按 90° 旋转并铺满物理视口。
- **网页二进制协议**：12 字节小端头（`V` `S`、版本 1、声道数、序号、帧数、标志）+ 交错 S16LE PCM。采样率在 WebSocket 文本握手 `welcome` 消息中下发。修改虚拟声卡格式后，服务端会断开网页连接，浏览器自动重连并获取新采样率。
- **本机输出**：每个路由到的本机设备使用 `WasapiOut` 共享模式与 `AutoConvertPcm + SrcDefaultQuality`，由 Windows 音频引擎把虚拟时钟的 float32 交错流转换到设备混音格式；声道数始终等于端点自身声道数，不依赖系统混音下混。输出环维持约 30 ms 目标水位（预缓冲 30 ms，超过 100 ms 时丢弃最旧数据回到 30 ms），并通过 ±0.5% 的闭环线性重采样补偿虚拟 USB 时钟与物理声卡晶振的漂移；`WasapiOut` 的共享模式缓冲优先请求 20 ms，设备不接受时依次回退到 30 / 40 / 60 / 80 ms。网页端的 `AudioContext` 也显式请求 `latencyHint: 'interactive'`，悬停“缓冲”读数可查看浏览器报告的音频输出延迟。
- **声道音量**：本机输出卡片通过 `LocalAudioService` 调用 WASAPI `IAudioEndpointVolume` 的声道音量接口（`Channels[i].VolumeLevelScalar`）直接读写 Windows 输出端点音量，写入在后台工作线程合并执行以避免拖动滑块阻塞界面，并每 3 秒轮询端点音量回写界面；本地混音在 `RouteMixer` 中保持单位增益。网页设备卡片仍由 `ChannelVolumeTable` 按“网页设备 + 声道”保存 0 到 1 的增益（copy-on-write 数组，音频回调线程无锁读取），`RouteMixer` 在把虚拟声道累加到目标声道时乘以目标声道增益，再对混音结果限幅到 [-1, 1]；增益为 0 的声道直接跳过，读数为默认值 1 的声道不会写入设置文件，滑块修改先在内存中立即生效，最多 3 秒后（或退出时）写入 `settings.json`。
- **GKMD 设备枚举**：VID `0x5653`，PID `0x4D4E`，产品名 `VSMN Virtual Surround`，UAC1 通道配置掩码 2.0=`0x0003`、4.0=`0x0033`、5.1=`0x003F`、7.1=`0x063F`。

## 已知限制

- 当前只支持 Windows x64，未提供 Linux 端或 ARM64 安装包。
- 虚拟声卡采用 16-bit PCM；96 kHz 仅支持 2.0 / 4.0，这是 UAC1 1023 字节包上限的直接结果。
- 网页端通过普通 HTTP 提供，不含 HTTPS；请仅在可信局域网内使用。
- 手机浏览器锁屏或切到后台时可能暂停网页音频；VSMN 会在页面回到前台后自动继续缓冲。
- 屏幕常亮在安全上下文（主机本机 `http://127.0.0.1:<端口>` 或 HTTPS）使用系统唤醒锁；手机、平板和其他电脑通过局域网 HTTP 地址访问时依赖静音视频播放兜底，实际效果取决于浏览器与系统策略（iOS 低电量模式、部分浏览器后台策略可能阻止播放），顶部按钮会显示当前状态，可点击手动开关或重试。其他电脑若需要系统级唤醒锁，可在浏览器中把该局域网地址加入安全来源（如 Chrome / Edge 的 `chrome://flags/#unsafely-treat-insecure-origin-as-secure`），或在主机本机浏览器中打开。
- 全屏与横屏锁定需要浏览器支持（iOS Safari 不支持页面全屏与方向锁定）；这些设备通过 CSS 自动旋转保持横屏，旋转后的刘海与安全区边距由固定内边距近似处理。
- 程序关闭主窗口后驻留托盘继续运行；任务管理器结束进程或右键托盘图标选择“退出 VSMN”才会完全停止。Windows 任务栏设置若将 VSMN 图标折叠到溢出区域，需点击任务栏的“显示隐藏的图标”才能看到。
- 每个虚拟声道只保留一个路由目标；不支持同一虚拟声道同时扇出到多个实体声道，但支持多个虚拟声道混入同一实体声道。
- 修改布局或采样率需要重建虚拟 USB 设备，Windows 音频端点会短暂消失并重新出现；正在使用该设备的播放软件可能需要重新选择输出或重新开始播放。
- 安装包未做代码签名，Windows SmartScreen 可能显示未知发布者提示。

## 第三方组件与许可

- 本项目代码采用 MIT 许可，见 [LICENSE](LICENSE)。
- GKMD 4.13.0（MIT，[4zyz4/GKMD](https://github.com/4zyz4/GKMD)）：虚拟 USB 音频设备与 USB/IP 传输驱动，源码作为 Git 子模块位于 `third_party/GKMD`，随发布目录附带 `licenses/GKMD-LICENSE.txt` 与 `licenses/GKMD-THIRD-PARTY-NOTICES.txt`。
- Avalonia 12.2.2（MIT）、CommunityToolkit.Mvvm 8.4.2（MIT）、NAudio 3.4.0（MIT）、QRCoder 1.10.0（MIT）、Inno Setup 7（安装程序编译器）。
