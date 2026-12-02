# 0.4.9-beta2 正步腿长、脚爪选稿与参考天空

从 `1507538` 继续，以用户并排截图右侧的历史画面为天空外观依据。用参考图中未遮挡的星点和暗部比对当年路灯画面的取景、着色与暗角，将确认的完整历史构图缩放到现有天空带。

测量现版两条腿从髋经跗关节至踝的长度，改用固定肢段的关节运动，让支撑脚扣住栖杆、摆动脚在可达范围内抬起。保留两步出、半转、两步回的节奏、顶点脚掌约 90° 与 0.12 秒停顿，覆盖两种朝向、减动及中断。

给出三种可落地的脚爪轮廓选稿。使用同一只渡鸦、相同栖杆、修正后的同一站姿和踢腿帧并列展示，附细节放大。三款均展示趾节、后趾和弯甲的读形差异。用户选定后再将对应设计定为游戏脚爪。

用户选定 B「厚垫短趾」，要求再放大掌部，踢正步时能看到一个掌面。以 B 定稿的掌垫为基准增加约两成，抓握时趾节顺杆弯曲，踢起时掌垫和前趾基部展在同一平面。保留后趾、短钩甲、支撑落点与定长腿骨。检查整鸟、站姿与踢腿放大图、两方向及减动模式，并将飞行收爪接入同一造型。

验收使用 30/60/144 fps 的实际绘制关节与接触点、离线浏览器实绘、与用户截图的天空对照，以及稳定版 0.111.1 和公测版 0.114.0 的同 DLL 离线检查。本轮游戏画面待用户 GUI 验收。

## 2026-12-03 复现与修正

上一版正步的首踢会将近腿从栖止时约 25 个设计像素拉至 48.86。现在两段腿骨分别为 11.75 和 14.25 像素，根据本腿可达距离计算踢爪峰值。支撑爪留在杆上，摆动腿通过关节弯伸抬起前爪，脚掌在最高处停顿。左右朝向、减动和动作中断均已按实际几何逐帧核对。[正步新旧对照](../../artifacts/inspection/raven-beta2-feet-and-reference-sky/review/march-before-after.gif) · [肢段测量](../../artifacts/inspection/raven-beta2-feet-and-reference-sky/review/leg-rig-comparison.json)

截图右幅取的是旧路灯天空的 2048×1152 星区，左上角位于图集的 (1024, 380)。已按右幅的暗底、68% 不透明度和有色暗角还原整幅构图，再铺入当前天空带。对比截图中 365,710 个无遮挡像素，改前与参考图的平均 RGB 通道差为 8.63/255，改后为 0.51/255，六处星点的坐标误差均在 1 像素内。0.4.8 和 0.4.9 玩家包的天空源图也已核对。[截图参考、修改前与修改后](../../artifacts/inspection/raven-beta2-feet-and-reference-sky/review/sky-stage-comparison.png) · [区域与星点采样](../../artifacts/inspection/raven-beta2-feet-and-reference-sky/review/sky-reference-identity.json)

B 款定稿使用厚掌垫和短钩甲。站姿掌垫从 7.27×4.64 增至 8.87×5.65 个设计像素。踢起时掌垫与三根前趾近端连成同一平面，趾尖之间留空，后趾仍可辨。着地时趾节重新弯曲抓杆。飞行中脚掌收拢，返程落灯时再打开。逐帧检查覆盖正常、减动和双侧的 48 次完整踢腿，顶点夹角约 90°，整脚停留约 0.12 秒。[原 B 选稿与定稿](../../artifacts/inspection/raven-beta2-feet-and-reference-sky/review/raven-feet-b-final.png) · [展掌近景动图](../../artifacts/inspection/raven-beta2-feet-and-reference-sky/review/raven-feet-b-final.gif) · [定稿实绘测量](../../artifacts/inspection/raven-beta2-feet-and-reference-sky/review/padded-foot-offline.json)

## 玩家包验收

干净提交 `d8ea604` 构建 Release，零警告、零错误。两个目标版本实际加载同一份玩家 DLL，稳定版 0.111.1 通过 5,829 项离线断言，公测版 0.114.0 通过 5,833 项。两版均通过 403 个类型、935 个成员的静态检查及 RitsuLib 0.6.16 检查，补丁等专项审计分别通过 117 项和 120 项。已重新打开玩家 ZIP 核对三件成品，PCK 内的天空和暗角图也已分别校验。最终游戏内观感待用户 GUI 验收。[本次玩家包与验证归档](../../dist/0.4.9-beta2/d8ea6049ad1dcd3bbe9d1160886dd634c64de0c2/) · [离线逐帧预览](../../artifacts/inspection/raven-beta2-feet-and-reference-sky/index.html)
