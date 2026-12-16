# Radiance 更新日志 / Changelog
## 0.2.2

- 恢复一代下劈尖刺、光剑时的金属碰撞声，以及光球飞行、眩晕、精华、爆炸和转场等音效。全部随 DLL 提供。
- 钟心镇入口显示“挑战”。修正入场时读取旧门名、误读连战和第三幕场景粒子初始化的问题。
- 保留死亡退出挑战的流程。挑战期间关闭模组仍会保留记忆场景保护，离场后应用配置。
- 限制丝量前记录原有资源，修复离场状态、重复切换永恒之光和加载失败时的清理。
- 使用 silksong_modding 维护的 BepInExPack_Silksong 1.0.3。

- Restored the original metallic sound when bouncing off spikes and swords, along with orb flight, stun, essence, explosion and transition sounds. All audio is included in the DLL.
- The Belltown entrance now displays “Challenge”. Fixed the arrival gate, unintended boss sequence loading and Act 3 particle initialization.
- Death ends the challenge through the game's memory respawn. Disabling the mod during combat keeps protection active until exit.
- Capture resources before limiting silk. Fixed repeated mode changes, exit cleanup and failed loading.
- Updated the loader dependency to silksong_modding's BepInExPack_Silksong 1.0.3.

## 0.2.1

### 新增 / Added

- **游戏内配置面板**：按 F6（默认，可在配置文件中更改）打开/关闭配置界面，实时调整模组选项。
  - **In-game config panel**: Press F6 (default, configurable in config file) to toggle the config panel and adjust mod options in real time.

- **永恒之光 (Immortal Light)**：引入一代中强力的 mod boss「永恒之光」，支持从 Belltown 入口进入自定义剧情流程。
  - **Immortal Light**: Introduces the powerful HK1 mod boss "Immortal Light", with entry point in Belltown and custom story flow.

- **原版 Bug 修复**：可选修复原版无上辐光 (Absolute Radiance) 的部分 bug：
  - Orb 消散后仍造成伤害
  - Death Ready → Final Impact 过渡期玩家仍可受伤
  - **Vanilla bug fixes**: Optional fixes for Absolute Radiance bugs:
    - Orbs still dealing damage after dissipating
    - Player taking damage during Death Ready → Final Impact transition

- **丝绸资源限制**：进入 Radiance 场景时，将丝绸上限限制为 9 点（与一代挑战一致），超出部分自动移除。
  - **Silk cap**: When entering the Radiance scene, silk is capped at 9 (matching HK1 challenge), excess silk is removed.

### 改进 / Improved

- **皮肤 Mod 兼容**：为 tk2d 图集添加 (HK1) 后缀命名空间，以兼容 Patchwork 等皮肤 mod。
  - **Skin mod compatibility**: Added (HK1) suffix namespace to tk2d collections for Patchwork skin mod compatibility.

- **Mac 系统适配**：运行时 shader 兼容处理，尽可能适配 Mac 平台（作者无 Mac 设备，无法实测，欢迎反馈）。
  - **Mac support**: Runtime shader compatibility for Mac (author has no Mac to verify; feedback welcome).

- **配置界面增强**：为所有配置项添加中英双语描述，支持滚动查看，优化窗口布局。
  - **Config UI enhancements**: Bilingual descriptions for all options, scroll view, improved layout.

### 技术 / Technical

- 移除占位符行为，完善场景管理器中的兼容性逻辑。
- Removed placeholder behaviors, refined compatibility logic in scene manager.

---

## 历史提交 / History (from git log)

| Commit | 说明 / Description |
|--------|--------------------|
| `91f3f6a` | 增强配置界面，添加新功能和描述，更新日志输出方式，移除占位符行为，修复场景管理器中的兼容性(Mac与皮肤支持)问题。 |
| `9db14ab` | 实现永恒之光和一些配置项 |
| `d47e92c` | 书写 README 和 MIT 开源协议 |
| `b096460` | 修复开场文字，并发现与 CustomizerT2D 冲突 |
| `4ba431e` | 修复开头的音频和进入后的颜色问题 |
| `4890529` | 在 Belltown 创建传送点 |
| `37c3f6a` | 死亡拦截器取消，并锁定开头 |
| `0a9c6eb` | 完成辐光场景的进一步还原 |
| `5b3c8df` | first commit |
