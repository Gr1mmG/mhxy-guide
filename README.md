# 梦幻西游攻略

在项目目录运行以下命令，需要 Node.js 22 或更新版本。

```powershell
node server.mjs
```

用浏览器打开 [http://127.0.0.1:4173](http://127.0.0.1:4173)。关闭终端会停止本地服务。

- 在左侧搜索或选择攻略，在右侧阅读准备事项、按阶段跳转及查看攻略步骤。共享截图与对应步骤合并展示，每张图只显示一次；准备图和奖励图放在对应正文区域，点击图片可选放大。窄屏自动使用上下排列。
- 点击「导入 JSON」选择一份攻略文件。相同大项中的同 ID 攻略会被更新，其余攻略会保留。新大项会自动加入目录，合并结果直接写入项目的 `data/`。
- 两台电脑可以通过同一个 GitHub 仓库同步代码、`data/` 和 `images/`。「如梦奇谭」现有配图可离线查看。查看原文和仅有远程链接的配图需要联网。

导入文件采用与 [现有攻略](data/guides.json) 一致的 JSON 格式。一份文件对应一个大项，使用 `schema_version`、`collection` 和 `guides` 字段。

配图可以提供远程 `url`，也可以提供 `local_file`，即 `images/` 目录下 64 位小写十六进制文件名加 `.png` 的本地图片。神器任务样板使用本地配图，可离线查看。

## 独立工具

- [灵光宝匣计时](tools/timer/README.md)：独立 Windows V7：运行 `tools\timer\desktop\build.cmd MhxyTimer-v7.exe` 构建，直接启动 `.local\timer\bin\MhxyTimer-v7.exe`。
- [科举查题](tools/quiz/README.md)是独立的 Windows 离线查题小窗，内置[科举题库](question-bank/README.md)。
- 新增独立工具统一放在 `tools/<工具名>/`，本地构建产物放在 `.local/`，个人运行状态单独保存在本机应用数据目录，不混入攻略 `data/`，也不提交个人状态和原始程序。

## 共享监听与架构规划

- 游戏窗口、角色和截图监听已提取为共享模块，V7 计时器继续独立运行。[共享监听接入](tools/shared-monitoring/README.md) · [统一 EXE 规划](docs/architecture/shared-monitoring-engine.md)

- [灵光宝匣计时 V7 代码位置与功能目录](tools/timer/docs/module-map.md)。
