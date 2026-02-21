# Radiance 兼容性与跨平台处理方案（Shader + 皮肤）

## 1. 目标

本方案聚焦两件事：

1. 解决 `GG_Radiance` 在 Mac 上 Shader 大面积失效的问题，且不引入多份平台专用 bundle。
2. 解决与皮肤类 Mod（尤其 Patchwork）在 `tk2dSpriteCollectionData` 命名与替换时机上的冲突问题。

约束条件：

1. 当前资源以单一内嵌 `Asset/radiance.bundle` 分发。
2. 现有流程在 `RadianceSceneManager.OnEnterTargetScene()` 里做场景运行时修正。
3. 你倾向代码层处理，尽量不回 Unity 工程重新改名。

---

## 2. 现状与证据

### 2.1 当前加载链路（你项目内）

关键入口：

1. `RadiancePlugin.cs`：创建 `AssetManager` + `RadianceSceneManager`。
2. `AssetManager`：从嵌入式 `radiance.bundle` 载入 `GG_Radiance`。
3. `RadianceSceneManager.OnEnterTargetScene()`：目前做了组件修复、Audio Mixer 嫁接、本地化修复、相机/控制恢复。

可插入兼容逻辑的最佳阶段：

1. `OnEnterTargetScene()` 中，`yield return null` 后（场景对象与渲染器基本就绪）。
2. 在 `EnablePlayerControl()` 前后做一次补偿扫描。

### 2.2 Patchwork 的实际替换机制（已对源码核对）

来自 `silksong-patchwork`：

1. 对 `tk2dSpriteCollectionData.Init` 打 Harmony Postfix，按 `collection.name` + `material.name` 查找纹理覆盖。
2. `SpriteLoader` 的目录匹配路径核心是 `collection.name`（不是 GUID）。
3. 运行中可 `Reload()`，再次基于当前 `collection.name` 查找。

结论：

1. 你改 `collection.name/spriteCollectionName` 会直接改变 Patchwork 的命中路径。
2. 改名前后谁先生效，取决于 patch 执行顺序和调用时机；不显式控制就会出现“这次生效、下次不生效”。

---

## 3. 问题 A：Mac Shader 不生效

### 3.1 根因判断

高概率是以下组合问题：

1. HK1 迁移 Shader 名称在 Silksong 运行时不可用或不支持（`shader.isSupported == false`）。
2. 部分材质绑定了 HK1 名称 Shader，Windows 驱动/平台兼容性“侥幸可用”，Mac 更严格直接失效。
3. 资源反编译/重打包后，Shader 引用丢失或 fallback 链断裂。

### 3.2 方案比较

| 方案 | 描述 | 优点 | 缺点 |
|---|---|---|---|
| A. 多平台 bundle | 分发 Win/Mac 各自 bundle | 最直观 | 维护和发布成本高，容易版本漂移 |
| B. 运行时 Shader 重定向（推荐） | 在场景加载后，把不支持的 Shader 映射到 Silksong 可用 Shader | 单 bundle、可热修、与现有架构契合 | 需要维护映射表与性能控制 |
| C. 强制统一 fallback | 无映射，全部改同一个可用 Shader | 实现快 | 视觉损失大、特效偏差明显 |

推荐：**B + C 兜底**。

### 3.3 推荐实现（Mac 优先，跨平台可扩展）

新增 `ShaderCompatibilityService`（建议挂在 `RadianceManager` 或 `RadianceSceneManager`）：

1. 触发时机：
   1. `OnEnterTargetScene()` 的 `yield return null` 后做首轮扫描。
   2. 2~3 秒后做二次补偿扫描（覆盖延迟激活对象）。
2. 扫描范围：
   1. 当前场景 root 下所有 `Renderer`（含 inactive）。
   2. `tk2dSprite` 的 `_cachedRenderer`。
3. 判定条件：
   1. `shader == null`。
   2. `!shader.isSupported`。
   3. `shader.name` 命中 `HK1`/已知不兼容前缀。
4. 映射策略：
   1. 优先查显式映射表（`sourceShaderName -> targetShaderName`）。
   2. 再做“包含名”模糊匹配（你收到的社区代码思路）。
   3. 再用保底 Shader（例如一个明确支持的 Sprite/Unlit）。
5. 性能策略：
   1. 缓存 `supportedShadersByName`，避免每次 `FindObjectsOfTypeAll<Shader>()`。
   2. 记录已处理 `material instance id`，避免重复改写。
   3. 仅在 `GG_Radiance` 或启用开关时运行。
6. 可观测性：
   1. 打印“改写总数、命中映射、兜底次数、失败对象名”。
   2. 提供 Debug 导出（写入 `BepInEx/logs`）。

### 3.4 关键点

1. 不建议每帧全局 `Resources.FindObjectsOfTypeAll<GameObject>()` 全扫。
2. 不建议在材质层面大量 `renderer.material` 频繁实例化，优先改 `sharedMaterial`（视具体对象是否允许共享）。
3. 优先以“仅修复不支持 shader”的最小侵入策略运行，避免污染正常材质。

---

## 4. 问题 B：皮肤 Mod 适配（Patchwork / 同类）

### 4.1 冲突根因

1. 你的场景资源沿用了一代命名，可能与二代主流程存在同名 `collection/material`。
2. Patchwork 按名称路径替换，导致“本该替换主游戏的贴图也打到 Radiance 场景”或相反。
3. 改名法（`+ "(HK1)"`）能隔离命中，但会改变既有皮肤包路径。

### 4.2 改名方案的时序风险

1. 若在 `tk2dSpriteCollectionData.Init` 之后改名：首次加载可能已按旧名替换，后续 Reload 按新名，行为不一致。
2. 若在 Init 之前改名：旧皮肤包直接失效，需重做目录结构。
3. 若不控 patch 顺序：不同机器/Mod 组合可能出现不同结果。

### 4.3 推荐策略：双模式兼容（默认保守）

新增配置项：

1. `SkinCompatMode = PreserveOriginal | NamespaceCollections`

行为定义：

1. `PreserveOriginal`（默认）：
   1. 不改 `collection.name`。
   2. 最大化兼容现有皮肤包（尤其已有社区内容）。
2. `NamespaceCollections`（作者模式）：
   1. 进入 `GG_Radiance` 时对指定集合改名（如追加 `(HK1)` 或 `@Radiance`）。
   2. 用于隔离 Radiance 专属皮肤制作，避免与主游戏贴图冲突。

附加建议：

1. 只对 Radiance 场景中确定的集合白名单改名，不全量扫描改名。
2. 启用改名模式时输出“旧名->新名”映射日志，给皮肤作者直接复用。

### 4.4 与 Patchwork 的顺序控制建议

1. 若要严格控制时机，考虑在你侧也 patch `tk2dSpriteCollectionData.Init`，用 Harmony Priority 明确先后。
2. 更稳妥做法是先不上强耦合顺序控制，先用双模式 + 日志观察真实冲突频率。

---

## 5. 分阶段落地计划

## Phase 0：基线观测（0.5 天）

1. 在 `GG_Radiance` 进入流程中增加一次诊断日志：
   1. 不支持 shader 清单（名称 + 对象）。
   2. `tk2dSpriteCollectionData` 名称清单。
2. 在 Mac 上收集 2~3 份样本日志。

验收：

1. 能得到稳定可复现的“坏 shader 名称列表”。
2. 能拿到 Radiance 场景内 collection 命名清单。

## Phase 1：Shader 兼容服务（1~2 天）

1. 实现 `ShaderCompatibilityService`。
2. 加配置：
   1. `EnableShaderCompatFix`（默认 true）。
   2. `ShaderCompatOnlyOnMac`（默认 true）。
3. 首轮 + 二轮补偿扫描，完成运行时重定向。

验收：

1. Mac 上“完全不生效”变为“可用且可打完整场景”。
2. Windows 视觉不回退（或变化可接受且可开关）。

## Phase 2：皮肤兼容模式（1 天）

1. 实现 `SkinCompatMode` 双模式。
2. 增加 Radiance collection 白名单机制（避免误改）。
3. 日志输出改名映射。

验收：

1. 默认模式下现有皮肤包命中率不下降。
2. Namespace 模式下可稳定隔离 Radiance 专属资源路径。

## Phase 3：联调与回归（1 天）

1. 联测组合：
   1. Radiance only
   2. Radiance + Patchwork
   3. Radiance + Patchwork + 1~2 个皮肤包
2. 平台矩阵：
   1. Windows
   2. Mac（Intel/Apple Silicon 至少其一）

验收：

1. 无黑屏、无粉材质、无大面积错贴图。
2. 性能可接受（加载阶段额外耗时可控，战斗中无明显卡顿）。

---

## 6. 风险与回滚

主要风险：

1. Shader 映射表不完整导致部分特效视觉偏差。
2. 材质实例化过多导致内存上涨。
3. Collection 改名引发第三方皮肤路径断裂。

回滚策略：

1. 所有兼容逻辑必须可配置关闭。
2. 先发布“默认保守配置”：
   1. Shader 修复开（仅 Mac）。
   2. Collection 改名关（PreserveOriginal）。

---

## 7. 建议的首发策略

1. 第一版只上线 `ShaderCompatibilityService` + 日志。
2. 皮肤部分先上线配置框架与日志，不默认改名。
3. 收集社区 1~2 周反馈后，再决定是否把 `NamespaceCollections` 公开为高级选项。

---

## 8. 你当前最优先的下一步

1. 先实现并验证 Phase 1（Mac Shader 自动修复）。
2. 再实现 Phase 2 的双模式，不直接强制改名。

这样能最快解决“Mac 不能玩”的阻断问题，同时不破坏现有皮肤生态。

