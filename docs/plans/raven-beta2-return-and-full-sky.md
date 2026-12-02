# 0.4.9-beta2 正步脚掌、奖励返场与正式版全景天空

从 `2f5f871` 继续。本次沿用 beta2 版本号，单独保存预览和玩家包。

- 正步踢腿时，脚掌的纵轴与小腿在脚踝处呈直角。每只爪在最高处停约 0.12 秒，随后落回栖杆。保留两步去、半转、两步回，以及支撑爪固定、减动和动作打断。
- 渡鸦衔着奖励入场时，渡鸦和奖励从第一帧起保持交接尺寸，由全透明逐渐显现，在松喙前完全可见。继续从真实喙位放出奖励；首次空手入场沿用原动作。
- 从 0.4.9 正式版玩家包核对原始 4096×2048 天空纹理，整图缩放到当前天空带。游戏、离线网页和静态首帧均展示完整四边。保持现有地平线与地面构图。
- 双跳第一跳由 24 提到约 34 个设计像素，第二跳由 19 提到约 27 个；抬头约再高 8°，下喙最大开角提高到约 50°，满开停留从 0.22 秒延至约 0.32 秒。保持两次落地后再抬头张嘴，减动时收小幅度。

按 30、60、144 fps 核对正步脚掌实绘角度、最高点停留与落爪，双跳高度、头喙姿态及左右两向表现。回放普通归还、三选一和减动，检查返场尺寸及渐显曲线，复查全景天空与七种窗口布局。使用同一份 Release DLL 校验 0.111.1 与 0.114.0 的离线测试、静态兼容及 PCK。游戏画面待用户手动 GUI 验收。

## 2026-12-03 离线实测

- 两种朝向各踢四步。30 fps 实绘中，各步最高处连续 4 帧保持原位，小腿与脚掌夹角为 89.97°–90.02°。踝、掌和前趾在停顿期间都没有向前滑。[正步动图](../../artifacts/inspection/raven-beta2-return-and-full-sky/review/march.gif)
- 两次跳跃的实绘峰高为 33.99、26.67 个设计像素。第二次落稳后，喙尖抬到约 50.3°，下喙张开约 49.8°，在 30 fps 回放中保持满开 10 帧。[双跳动图](../../artifacts/inspection/raven-beta2-return-and-full-sky/review/hop.gif) · [左右动作测量](../../artifacts/inspection/raven-beta2-return-and-full-sky/review/motion-browser.json)
- 普通归还与三选一的增灯回放中，3.90 秒开始返场，约 4.57 秒完全可见，4.90 秒松喙。30 个衔持帧中，鸟的绘制比例始终为 1.08，遗物尺寸固定，每一帧的鸟身和遗物使用相同的不透明度。减动回放按原地淡入完成交接。[返场动图](../../artifacts/inspection/raven-beta2-return-and-full-sky/review/reward-return.gif) · [实绘记录](../../artifacts/inspection/raven-beta2-return-and-full-sky/review/reward-return.json)
- 从两份正式版 0.4.9 ZIP 中读取 PCK，原天空与本次打包的纹理逐字节相同。当前天空带铺满整幅 4096×2048 原图，设计尺寸为 1920×720。在七种窗口尺寸及无脚本首帧中核对四角和边缘，采样区域与整图缩放结果逐像素一致。[资源核对](../../artifacts/inspection/raven-beta2-return-and-full-sky/review/release-sky-source.json) · [舞台实图](../../artifacts/inspection/raven-beta2-return-and-full-sky/review/full-sky-stage.png) · [独立预览](../../artifacts/inspection/raven-beta2-return-and-full-sky/index.html)

## 玩家包验收

从干净提交 `d85e6ee` 构建 Release，零警告、零错误。玩家 ZIP 内三件成品与构建产物字节一致，PCK 全部 33 项校验通过。同一 DLL 在稳定版 0.111.1 和公测版 0.114.0 分别通过 4,451 和 4,455 项离线断言。两版均通过 402 个类型、932 个成员的静态检查及 RitsuLib 0.6.16 检查，专项审计分别通过 117、120 项。最终游戏画面和联机操作待用户 GUI 验收。[本次玩家包及验收记录](../../dist/0.4.9-beta2/d85e6eef86d6f38f6930198786c3e3e0965229ef/)
