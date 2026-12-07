# MyDock 风格视觉与交互对齐计划

**目标：** 在 Windows 11 22H2 及以上 x64 环境中对齐 MyDock 的 Dock、MyFinder
和 Launchpad 体验。

**视觉基线：** Dock 默认图标 64 DIP、悬停上限 128 DIP；统一方形图标安全区、
Acrylic 表面、单一圆角边框、运行指示点、图标弹跳和连续波浪放大。

**功能范围：**

- Dock 显示模式：默认、叠层、热键/边缘、始终显示。
- 窗口悬停列表、窗口恢复、Dock 侧最小化反馈。
- MyFinder 应用菜单、输入法、蓝牙、Wi-Fi、音量、电池、控制中心入口。
- Launchpad 全屏渐变背景、分页应用网格、搜索、拖拽排序和添加回 Dock。
- 保留工作区、双进程 Broker、任务栏恢复和异常自动重启。

**平台约束：**

- Windows 11 22H2+ x64 only。
- 不复制 MyDock 的 EXE、DLL、PNG 或字体资源。
- 不注入 Explorer、不绕过 UAC、不调用非公开虚拟桌面接口。
- 受保护窗口无法提供 DWM 内容时使用窗口列表降级。

## 实施与验收

- [x] Dock 设置模型、显示模式、64/128 图像参数和旧配置迁移。
- [x] 方形图标安全区、DWM 边框清理、MyDock 风格尺寸和间距。
- [x] MyFinder 菜单镜像、系统状态入口和动态时钟/电量。
- [x] Launchpad 分页规划、全屏窗口、搜索、分页、拖拽和启动。
- [x] Dock 按钮和托盘入口统一打开 Launchpad。
- [x] 窗口悬停列表、恢复和最小化 Dock 反馈。
- [x] Dock 悬停使用 DWM 实时窗口纹理，失败时退回标题卡片。
- [x] Genie 使用 DWM 源纹理从窗口位置收缩到 Dock 图标。
- [x] Launchpad 文件夹创建、展开、重命名、追加与解散。
- [x] Debug 构建、单元测试、Broker 集成测试和 MSIX 打包。
