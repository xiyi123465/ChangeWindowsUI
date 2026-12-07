# ChangeWindowsUI

Windows 11 22H2 及以上 x64 的 macOS 风格桌面外壳，使用 WinUI 3、Windows App SDK、
逐用户 Broker 进程和 Win32/DWM 构建。

## 当前功能

- 主屏底部透明 Dock、系统主题背景和悬停放大波浪。
- 归一化方形图标画布、单一 DWM 圆角表面和更接近 macOS 的尺寸/间距。
- 主屏顶部应用菜单栏、时钟和系统状态区，菜单不可镜像时自动显示应用身份。
- MyDock 风格设置：64/128 图标缩放、显示模式、运行指示点、窗口预览和 Genie 开关。
- 完整 Launchpad：182+ 应用的搜索、分页、拖拽排序、文件夹和添加回 Dock。
- MyFinder 状态栏：输入法、蓝牙、Wi-Fi、音量、电池百分比和控制中心入口。
- 固定应用、运行状态点、搜索添加、右键窗口列表和拖拽排序。
- 按应用聚合窗口，支持启动、激活、恢复、循环切换和最小化。
- 应用自有工作区、跨显示器窗口概览、窗口移动和关闭。
- Dock 悬停显示 DWM 实时窗口纹理；最小化使用 Genie 收缩，失败时退回原生动画。
- 可选 Dock 自动隐藏、全屏应用避让和 Windows 任务栏自动隐藏。
- 可选隐藏原生任务栏和桌面图标，并提供退出、暂停和异常恢复。
- 点击桌面或 Explorer 外壳不会触发 Dock 全屏隐藏；UI 异常结束时会自动恢复并重启。
- 系统托盘入口、基础设置页、开机启动和结构化日志。

首版仅支持 Windows 11 x64；外壳显示在主屏，但工作区管理所有显示器窗口。
应用不注入或替换 Explorer，也不调用非公开虚拟桌面接口。

## 进程架构

- `ChangeWindowsUI`：WinUI 3 界面、Dock、顶部菜单栏和工作区概览。
- `ChangeWindowsUI.Broker`：当前用户权限的窗口、菜单和系统恢复服务，通过
  `PipeOptions.CurrentUserOnly` 命名管道通信。
- `ChangeWindowsUI.Core`：协议、设置迁移、窗口分组和工作区事务算法。

Broker 以自包含形式随 MSIX 发布，不要求目标机器单独安装 .NET 运行时。

## 构建与测试

```powershell
dotnet restore .\ChangeWindowsUI.slnx -p:Platform=x64
dotnet build .\ChangeWindowsUI.slnx -p:Platform=x64 --no-restore
dotnet test .\ChangeWindowsUI.Core.Tests\ChangeWindowsUI.Core.Tests.csproj --no-restore
```

## 运行与打包

```powershell
dotnet run --project .\ChangeWindowsUI\ChangeWindowsUI.csproj -p:Platform=x64
dotnet publish .\ChangeWindowsUI\ChangeWindowsUI.csproj -c Release -p:Platform=x64 -p:PublishReadyToRun=false -p:AppxSymbolPackageEnabled=false -p:PublishAppxPackage=true -p:AppxPackageSigningEnabled=false -p:AppxBundle=Never --no-restore
```

未签名测试包输出到：

```text
ChangeWindowsUI\AppPackages\ChangeWindowsUI_1.0.0.0_x64_Test\
```

正式分发前需要配置代码签名证书。详细设计见
[WindowsUI Replacement Design](docs/superpowers/specs/2026-12-07-windowsui-replacement-design.md)，
实施边界见
[WindowsUI Replacement Plan](docs/superpowers/plans/2026-12-07-windowsui-replacement.md)。
