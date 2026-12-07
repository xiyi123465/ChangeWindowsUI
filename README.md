# ChangeWindowsUI

Windows 11 x64 的 macOS 风格 Dock 外壳，使用 WinUI 3、Windows App SDK 和 Win32/DWM 构建。

## 当前功能

- 主屏底部透明 Dock、系统主题背景和悬停放大波浪。
- 固定应用、运行状态点、搜索添加、右键窗口列表和拖拽排序。
- 按应用聚合窗口，支持启动、激活、恢复、循环切换和最小化。
- 可选 Dock 自动隐藏、全屏应用避让和 Windows 任务栏自动隐藏。
- Windows 任务栏状态恢复、Explorer 重启后重新应用设置。
- 系统托盘入口、基础设置页、开机启动和结构化日志。

首版仅支持 Windows 11 x64；不注入 Explorer、不访问其他显示器，也不提供窗口缩略图。

## 构建与测试

```powershell
dotnet restore .\ChangeWindowsUI.slnx -p:Platform=x64
dotnet build .\ChangeWindowsUI.slnx -p:Platform=x64 --no-restore
dotnet test .\ChangeWindowsUI.Core.Tests\ChangeWindowsUI.Core.Tests.csproj --no-restore
```

## 运行与打包

```powershell
dotnet run --project .\ChangeWindowsUI\ChangeWindowsUI.csproj -p:Platform=x64
dotnet publish .\ChangeWindowsUI\ChangeWindowsUI.csproj -c Release -p:Platform=x64 -p:PublishAppxPackage=true -p:AppxPackageSigningEnabled=false -p:AppxBundle=Never --no-restore
```

未签名测试包输出到：

```text
ChangeWindowsUI\AppPackages\ChangeWindowsUI_1.0.0.0_x64_Test\
```

正式分发前需要配置代码签名证书。详细的实施边界与验收项见 [实施计划](docs/superpowers/plans/2026-12-07-windows11-macos-dock-mvp.md)。
