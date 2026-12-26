# SecRandom 闪抽 · ClassIsland 正式版

适配 ClassIsland 2.1.0.1（.NET 8）。预览版请切换到 `codex/preview` 分支。两版使用同一插件 ID，请按宿主版本安装其中一个。

在 ClassIsland 安装 cipx，重启后将「SecRandom 闪抽」添加到组件栏。在同一用户下启动 SecRandom 3.2.0 或更高版本，完成初始设置并开启自动化 IPC。单击「闪抽」调用一次官方集成 SDK，名单、规则、验证和结果展示均由 SecRandom 负责。此版本只提供闪抽联动，旧通知、自动化和积木代码保留在 Legacy 目录，未打包。

若 SecRandom 支持闪抽状态查询，课程限制、集控锁定或功能关闭时按钮会置灰。悬停查看原因。解除限制后自动恢复。旧版在点击后返回拒绝原因。响应超时请先检查抽取记录。

在仓库根目录运行 `dotnet build SecRandom4Ci -c Release -p:CreateCipx=true`，安装包位于 SecRandom4Ci/cipx。
