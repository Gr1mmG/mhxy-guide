# 科举查题

独立的 Windows 查题小窗。窗口使用和灵光宝匣一致的深色配色，支持拖动、缩放和置顶，可与完整科举题库同时使用。

在仓库根目录运行 `tools\quiz\desktop\build.cmd`，构建后打开 `.local\quiz\bin\MhxyQuiz.exe`。程序内置 `question-bank\keju.sqlite3`，使用 Windows 自带的 SQLite 和 .NET Framework，查题时可以离线运行。更新仓库题库后重新构建即可将新数据打包进 EXE。

输入题干或答案中的词语即可查题。用 ↑↓ 切换结果，按 Enter 或点击「复制答案」复制当前答案。再次启动程序会唤回已有窗口。

运行 `MhxyQuiz.exe --self-test` 可验证题库、查题和最小窗口布局，结果写入同目录的 `self-test.log`。
