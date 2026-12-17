# XHFrameworkSkill 整合报告

目标项目：`C:\Users\EDY\Desktop\UnityGas\UnityGas`
源框架：`C:\Users\EDY\Desktop\UnityGas\XHFrameworkSkill`

## 1. 整合前的差异

| 项 | 源框架 | 目标项目 |
|---|---|---|
| Unity | 2022.3.62f2c1 | 6000.3.2f1 |
| URP | 14.0.12 | 17.3.0 |
| UGUI / TMP | com.unity.ugui 1.0.0 + com.unity.textmeshpro 3.0.7 | com.unity.ugui 2.0.0（内含 TMP） |
| Luban | `file:../CustomPackages/luban_unity` 本地包 | 无 |
| 2D Sprite | com.unity.2d.sprite 1.0.0 | 无 |
| Assets | SkillEditor / Demo / Third / Unity | 仅 URP 模板（9 个文件） |

目标项目几乎为空，因此本次整合以"在目标项目内建立一套自洽的框架目录"为主，原有 URP 场景与渲染设置未改动。

## 2. 目录映射

所有 `.meta` 连同资产一起迁移，GUID 保持不变，技能图对 prefab / SkeletonDataAsset 的引用不会断。

| 源路径 | 目标路径 |
|---|---|
| `Assets/SkillEditor/Data` | `Assets/SkillFramework/Data` |
| `Assets/SkillEditor/Runtime` | `Assets/SkillFramework/Runtime` |
| `Assets/SkillEditor/Editor` | `Assets/SkillFramework/Editor` |
| `Assets/Demo` | `Assets/SkillFramework/Demo` |
| `Assets/Third/Spine` | `Assets/SkillFramework/Third/Spine` |
| `Assets/Unity/Resources` | `Assets/SkillFramework/Resources` |
| `Assets/Unity/Editor/LubanToolsEditor.cs` | `Assets/SkillFramework/Editor/Tools_LubanToolsEditor.cs` |
| `Assets/Unity/Setting/SpineSettings.asset` | `Assets/Editor/SpineSettings.asset`（Spine 编辑器固定查找此路径） |
| `CustomPackages/luban_unity` | `Packages/com.code-philosophy.luban`（UPM 嵌入包，由 Unity 自动发现） |
| `Luban/MiniTemplate`、`Luban/Luban` | 项目根 `Luban/`（表工程与 CLI） |

`Resources` 是 Unity 特殊文件夹，内部相对路径不变，所以 `Resources.Load<SkillGraphData>("ScriptObject/SkillAsset/火球术")`、`Resources.Load<TextAsset>("Luban/tbskill")`、`Resources.Load<StyleSheet>("SkillGraphViewStyle")` 这些加载点全部沿用原样，无需改代码。

迁移规模：`Assets/SkillFramework` 共 1636 个文件（含 .meta），其中 322 个 `.cs`；11 个技能图资产、1 个标签资产、3 个 Luban `.bytes`、10 个特效 prefab、144 个技能图标、Spine 运行时与 Spine 示例资源一并带入。

## 3. 程序集与命名空间

源框架三层里只有 Data 和 Editor 有 asmdef，Runtime 落在 `Assembly-CSharp`；这会把框架与 Demo 绑在同一个程序集里。整合后显式拆出五个程序集：

| 程序集 | 引用 | 平台 |
|---|---|---|
| `SkillEditor.Data` | `spine-unity` | 全平台 |
| `SkillEditor.Runtime`（新建） | `SkillEditor.Data`、`spine-unity`、`Unity.TextMeshPro`、`UnityEngine.UI` | 全平台 |
| `SkillEditor.Editor` | `SkillEditor.Data`、`spine-unity`、`spine-unity-editor` | Editor |
| `SkillFramework.Validation`（新建） | `SkillEditor.Data`、`SkillEditor.Runtime` | Editor |
| `SkillFramework.Tests.EditMode`（新建） | 以上三者 + TestAssemblies | Editor |

- 三个框架程序集名与命名空间 `SkillEditor.Data` / `Runtime` / `Editor` **保持不变**。技能图资产用 `[SerializeReference]` 存的是 `type: {class: ..., ns: SkillEditor.Data, asm: SkillEditor.Data}`，改动命名空间或程序集名会让 11 个技能图的节点数据全部反序列化失败。
- `SkillEditor.Editor` 原来 `includePlatforms` 为空却写满了 `using UnityEditor`，Player 构建会失败；已设为 `["Editor"]`。
- GUID 形式的 asmdef 引用改成程序集名，便于阅读和维护。
- Demo 原先全部在全局命名空间，且 `AnimationComponent` 错放在 `SkillEditor.Runtime` 里。已统一收进 `SkillFramework.Demo`；`LubanToolsEditor` 收进 `SkillFramework.Editor`。`cfg.*`（Luban 生成代码）与 `namespace Luban` 的外部类型工具保持原样。

## 4. 修正的代码问题

1. **框架反向依赖 Demo**：`PlacementController`、`ProjectileController`、`SearchTargetTaskSpec` 用 `GetComponent<Unit>()` 取 ASC，`GameplayAbilitySpec` 用 `GetComponent<AnimationComponent>()` 播动画。Runtime 独立成程序集后这些类型不可见，编译报 7 个 CS0246。新增 `Runtime/Integration/ISkillFrameworkBridges.cs` 定义 `IAbilitySystemProvider`、`IAbilityAnimationPlayer` 和 `AbilitySystemProviderResolver`，框架只依赖接口；`Unit` 与 `AnimationComponent` 实现接口。行为不变（仍是先查自身、再查父级）。
2. **GASHost 在 EditMode 不可用**：`Instance` 无条件调用 `DontDestroyOnLoad`，编辑器工具 / EditMode 测试第一次访问就抛 `InvalidOperationException`。改为仅在 `Application.isPlaying` 时调用，编辑模式下用 `HideFlags.HideAndDontSave`。
3. **编辑器硬编码旧路径**：`SkillAssetTreeView.RootPath`、`GameplayTagsEditorWindow.ASSET_PATH`、`GameplayTagsSettingsProvider` 的默认目录仍指向 `Assets/Unity/...` 和 `Assets/SkillEditor/...`，已全部改为 `Assets/SkillFramework/...`。否则技能资产树为空、标签编辑器找不到资产，且会在项目里创建一套旧路径空目录（已清理）。
4. **Unity 6 兼容**：`UnityEditor.Experimental.GraphView` 在 6000.3.2f1 仍由 `UnityEditor.GraphViewModule.dll` 提供；`Unity.TextMeshPro` 由 `com.unity.ugui` 2.0.0 提供。补齐 asmdef 引用后，仅剩 6 条原有弃用/未使用警告（`TreeViewItem`、`TreeViewState` 弃用等），无编译错误。
5. **包依赖**：`Packages/manifest.json` 增加 `com.unity.2d.sprite: 1.0.0`（`SkillIcon.spriteatlasv2` 需要 `SpriteAtlasImporter`）。Luban 运行时作为嵌入包放在 `Packages/` 下，不写 `file:` 依赖；`packages-lock.json` 由 Unity 自动补上 `com.code-philosophy.luban` 与 `com.unity.2d.sprite` 两条。Cinemachine、独立 TMP 包、旧 URP 设置均未引入——`CameraManager` 实际没用 Cinemachine。

## 5. 修改文件清单

### 目标项目原有文件的改动
- `Packages/manifest.json`：增加 `com.unity.2d.sprite`
- `Packages/packages-lock.json`：Unity 自动追加嵌入包与 2D Sprite 条目
- `ProjectSettings/EditorBuildSettings.asset`：追加验证场景，保留原有 `Assets/Scenes/SampleScene.unity`

### 迁移后做过修正的框架文件
- `Assets/SkillFramework/Data/SkillEditor.Data.asmdef`（引用改名字）
- `Assets/SkillFramework/Editor/SkillEditor.Editor.asmdef`（引用改名、`includePlatforms: Editor`）
- `Assets/SkillFramework/Editor/SkillAssetTreeView.cs`、`Editor/Tags/GameplayTagsEditorWindow.cs`、`Editor/Tags/GameplayTagsSettingsProvider.cs`（路径）
- `Assets/SkillFramework/Runtime/Core/GASHost.cs`（EditMode 兼容）
- `Assets/SkillFramework/Runtime/Core/AbilitySystemComponent.cs` 之外的 4 个反向依赖文件：`Runtime/Effect/PlacementController.cs`、`Runtime/Effect/ProjectileController.cs`、`Runtime/Task/SearchTargetTaskSpec.cs`、`Runtime/Ability/GameplayAbilitySpec.cs`
- `Assets/SkillFramework/Demo/Battle/Unit.cs`、`Demo/Battle/AnimationComponent.cs`（实现桥接接口）
- `Assets/SkillFramework/Demo/` 下 10 个脚本 + `Assets/SkillFramework/Editor/Tools_LubanToolsEditor.cs`（命名空间）

### 新增文件
- `Assets/SkillFramework/Runtime/SkillEditor.Runtime.asmdef`
- `Assets/SkillFramework/Runtime/Integration/ISkillFrameworkBridges.cs`
- `Assets/SkillFramework/Tests/Validation/`：asmdef、`SkillFrameworkTestGraph.cs`（内存测试图工厂）、`SkillFrameworkValidationCore.cs`（81 项检查）、`SkillFrameworkValidator.cs`（菜单 / 命令行 / 场景生成）
- `Assets/SkillFramework/Tests/EditMode/`：asmdef、`SkillFrameworkCoreFlowTests.cs`（TestCaseSource 拆用例）
- `Assets/SkillFramework/Tests/Scenes/`：`SkillFrameworkRuntimeHarness.cs`、`SkillFrameworkValidation.unity`
- `Assets/Editor/SpineSettings.asset`
- `Packages/com.code-philosophy.luban/`、`Luban/`

## 6. 运行验证步骤

**A. 编辑器内（最省事）**
1. 打开 Unity 6000.3.2f1 的 `UnityGas` 项目，等待自动导入与脚本编译完成（Console 无 `error CS`）。
2. 菜单 `Tools > Skill Framework > Run Validation`，或直接 `Tools > Skill Editor` / `Tools > Gameplay Tags Editor` 检查资产树与标签编辑器。

**B. 命令行（确定性验收，推荐）**
```
"C:\Program Files\Unity\Hub\Editor\6000.3.2f1\Editor\Unity.exe" ^
  -batchmode -nographics ^
  -projectPath "C:\Users\EDY\Desktop\UnityGas\UnityGas" ^
  -logFile "<日志路径>\validation.log" ^
  -executeMethod SkillFramework.Validation.SkillFrameworkValidator.RunFromCommandLine
```
退出码 0 表示全部通过；结果同时写到项目根 `SkillFramework-Validation-Report.json`。

**C. Unity Test Runner**
```
Unity.exe -batchmode -nographics -projectPath "...\UnityGas" ^
  -runTests -testPlatform EditMode -testResults "...\edittests.xml"
```
或在 Window > General > Test Runner 的 EditMode 页签运行 `SkillFrameworkCoreFlowTests`。

**D. 运行时场景**
打开 `Assets/SkillFramework/Tests/Scenes/SkillFrameworkValidation.unity` 并进入 Play；`SkillFrameworkRuntimeHarness` 会自动跑一遍五大流程，Console 输出每步 PASS/FAIL，屏幕左上角显示汇总，按 Space 或点击界面上的「重新运行」按钮可重跑。重跑走 IMGUI `Event.current`，不依赖 `UnityEngine.Input`，因此在项目 Active Input Handling = Input System Package 的设置下也能正常工作。场景已加入 Build Settings，原有 SampleScene 保持第一且启用。

## 7. 测试结果

在目标项目的一份干净副本（不含 Library，Unity 6000.3.2f1 全量导入）上执行：

| 验证项 | 结果 |
|---|---|
| 脚本编译 | 0 个 `error CS`；生成 `SkillEditor.Data.dll` / `SkillEditor.Runtime.dll` / `SkillEditor.Editor.dll` / `SkillFramework.Validation.dll` / `SkillFramework.Tests.EditMode.dll` |
| 命令行验证器 | 81 / 81 通过，0 失败，退出码 0 |
| EditMode Test Runner | 18 / 18 通过，0 失败（17 个核心检查用例 + 1 个全量套件用例） |
| 验证场景 | 已生成，挂载 `SkillFrameworkRuntimeHarness`，脚本 GUID 与场景引用一致 |

81 项检查按框架实际能力分组：

- 配置加载：`SkillDataCenter` 三级缓存、注销/重注册、真实技能图资产 `[SerializeReference]` 多态反序列化（火球术 8 节点 / 7 连线）、标签资产与编辑器样式表、Luban `cfg.Tables` 经 ByteBuf 反序列化（TbSkill 11 行、TbUnit 2 行）
- 初始化：ASC 四大容器与 GASHost 注册、`GameplayTag` 层级匹配与容器增删、`GrantAbility`、SpecFactory 五类工厂映射
- 效果触发：`"激活"` 端口触发瞬时伤害（Health 100 → 75）、持续 Buff 进 EffectContainer、授予标签、属性修改器（Attack 50 → 80）、按 NodeGuid 查找、堆叠（StackCount 2，Attack 110）、`TryActivateAbility` 与激活标签 / 事件
- 结束/移除：`RemoveActiveEffect` 属性回滚（Attack 回 50）、标签移除、按资产标签移除、`EndAbility` / `CancelAbility` 清理与事件
- 释放清理：`Destroy` 从 GASHost 注销并清空容器、`SkillDataCenter.Clear`

## 8. 取舍与已知限制

- 源框架的 Demo 场景 `Assets/Unity/Scenes/SampleScene.unity`（2D URP 渲染器 + Spine 角色 + UI）没有迁移，它与目标项目 3D URP 模板的渲染配置不兼容。改为提供一个独立、可直接 Play 的验证场景；Demo 脚本、表数据、技能图资产、特效与图标均已迁移。
- 框架的中文端口名契约、Modifier 公式通道空壳、反射取 StackCount、默认伤害计算占位等属于源框架自身设计，整合未改动，避免破坏已迁移的 11 个技能图资产。
- `SkillIcon.spriteatlasv2` 依赖 `com.unity.2d.sprite`，因此往目标项目加了这个内置包；它不改变现有渲染设置。
- 由于目标项目当时正被 Unity 编辑器打开，批量编译与测试在一份不含 Library 的临时项目副本上执行（完整复制 Assets / Packages / ProjectSettings），验证完已清理；副本没有改动交付内容。
