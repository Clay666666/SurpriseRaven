# 管理稳定版、公测版和历史 headless 测试镜像

两版 0.4.8 用同一份已归档成品，通过 verify-environment.ps1 -HeadlessGame 顺序运行。验证真实驱动、版本、退出状态、玩法和节点报告。独立保存运行证据，保留原离线归档。

新增独立的稳定版与公测版资源镜像。以 Steam 公开分支记录为准，分别核对 app 2868840、Windows depot 2868841、manifest、release_info.json、程序、游戏资源和 DLL。新镜像在独立目录准备，所有文件的大小及哈希校验后再切换当前索引。更新失败或 Steam 尚未取得资源时继续保留原镜像和诊断，避免再次请求相同的在途下载。不要覆盖、切换或启动真实游戏。按需同步源镜像和游戏兼容性验收是两个步骤。

旧的 0.111.0、0.113.1 测试镜像只处理由隔离器创建且标记与路径相符的目录。先从旧 0.111.0 原文件保存编译输入并更新本地 BASELINE_GAME_DIR，核对原哈希和编译入口。保留旧日志、测试用户数据及证据，按预审清单处理，核对无重解析点和活动测试，不触碰其他 Mod、Steam 或真实存档。保留当前两次运行结果。

验收包括 Steam 分支到清单映射、损坏/缺失输入拒绝、重复同步、失败保留上版、下载去重、固定编译基线、新双版运行报告和旧目录回收清单。镜像替换纳入每次游戏版本更新的兼容计划。同步由该次任务发起。

## 版本更新时必做

同步工具读取本机 Steam 为 app 2868840 缓存的 public 和 public-beta 分支记录，按 Windows depot 2868841 的 manifest 校验内容。它可以使用当前安装或 Steam 控制台的独立 depot 下载目录。缺少文件时，--download 参数允许已运行的 Steam 客户端补齐指定 manifest。Steam 离线或下载未完成时保留旧镜像，下一次检查继续。

```powershell
python -B tools/sync_steam_mirrors.py --steam-root "<Steam 客户端目录>" --library "<游戏所在 Steam 库>" --inspect
python -B tools/sync_steam_mirrors.py --steam-root "<Steam 客户端目录>" --library "<游戏所在 Steam 库>" --download
```

默认目录为游戏所在库下的 sts2-mod-mirrors。current.json 的 branches.public.directory 与 branches.'public-beta'.directory 给出两条可运行的纯游戏源镜像。各次 headless 验收仍从选中的源镜像另建隔离目录，保留独立的 Mod 副本、测试数据、日志和实际显示驱动记录。运行一次时显式授权对应游戏版本，再将该分支的 directory 传给原有 verify-environment.ps1 -HeadlessGame -GameDir 入口。

每次为新游戏版本制定兼容计划时，必须完成以下步骤：

1. 查明稳定版和公开测试版各自的 BuildID 与 Windows depot manifest ID。对照现行索引，执行同步替换变更分支的镜像，并以同一索引记录两个目标。
2. 核对 current.json 中各分支的 `game_version`、`build_id`、`manifest_id`、`manifest_sha256` 和镜像目录。首次建立的镜像会逐文件核对清单大小和 SHA-1。可用 `--verify` 重验全部文件。同步等待下载或校验失败时，保留现行镜像，兼容计划记录更新待完成。
3. 使用新镜像刷新版本化游戏引用，验证对应 RitsuLib 变体，再对同一份 Mod 成品跑两版静态 API 与补丁目标审计。固定编译基线单独管理。游戏 headless 仍依当前任务的明确授权运行。

按需同步可保留每个分支的上一次发布目录以便回退。回收更早的目录前须验证托管凭据和完整文件清单；带额外文件、硬链接或正在使用的目录保留。隔离测试实例与旧日志另行管理。

本次按隔离器标记收回了 64 个 0.111.0 与 59 个 0.113.1 历史实例，保留各实例的日志和隔离数据共 6,939 个文件。原始目录名与逐文件 SHA256 的对应关系记在本机证据档案的 plan.json 中。旧 0.111.0 编译基线只保存 release_info.json、运行时配置、sts2.dll、GodotSharp.dll 和 0Harmony.dll，迁移后两个工作目录的 BASELINE_GAME_DIR 均指向独立的固定基线。旧镜像和基线均未用作本轮稳定版 0.111.1 的运行宿主。

## 本机验收记录

| 分支 | 游戏版本 | Steam BuildID | Windows depot manifest | 文件校验 |
| --- | --- | --- | --- | --- |
| public | 0.111.1 | 26655341 | 5729339753299691508 | 220 个文件通过 |
| public-beta | 0.114.0 | 26909018 | 4050608647829094730 | 224 个文件通过 |

2026-11-30 建立两份独立镜像，随后使用 --verify 重算所有文件的 SHA-1，现行索引保持一致。Python 回归共 50 项，49 项通过，1 项因 Windows 符号链接权限跳过。同步、回退和旧镜像回收仅在兼容任务内按需执行。
