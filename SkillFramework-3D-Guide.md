# SkillFramework：3D 技能动画接入指南

适用版本：本项目 Unity 6000.3.2f1。入口是技能根节点的 **动画** 输出，不是 **激活** 输出。3D 动画采用 Unity Animator / Playables，旧节点仍使用 Spine。无需替换项目的渲染管线。

## 从零配置一个有命中反馈的技能

**只配置动作、时间效果和 Cue 时，不需要先建配置资产。** 在新建的 `动画 (3D)` 上直接拖入角色 Prefab 和动画 Clip，也可用“从模型选择动画”挑选 FBX 内嵌或 Animator Controller 引用的 Clip。点击时间轴右侧 `+`，添加时间效果或时间 Cue，拖动触发点或 Cue 区间，并从该行右侧端口连到效果/Cue 节点。用 `×` 删除该行及其连线。

展开“节点内预览”即可播放、暂停、倍速或循环预览；拖绿色播放头可定位姿势。循环只影响预览，不延长运行时技能。`Ctrl+S` 保存节点的模型、Clip、轨道与连线。节点不再显示“默认配置”。已有技能和迁移副本仍会读取原来绑定的配置及其 Marker；以下命中示例适用于这些技能。编辑模式不执行连线上的战斗逻辑或任意 Cue；完整技能试放见下文。

1. 导入角色，在 Model Importer 选择 Generic 或 Humanoid。Humanoid 需要有效 Avatar；Generic 要求 Clip 曲线中的骨骼路径和角色层级一致。制作一个带 Animator、Renderer、骨骼层级的角色 Prefab。预览使用只含表现组件的模型副本，避免 ExecuteAlways 脚本、自定义全局管理器或镜头脚本。
2. 在 Project 中打开旧技能已引用的 `SkillAnimation3D` 资产（或按下文“迁移旧图”创建带配置的副本）。填写 `Preview Model` 和 `Clip`。目标 Prefab 添加 Box、Sphere、Capsule 或凸 MeshCollider，填入 `Preview Target`；通过 `Target Offset` 设置主目标的预览位置。
3. 在 `Markers` 添加一次出手：例如 Frame=15、Event Name=`Strike`、Bone Path=`Rig/Arm/Hand`。勾选 Check Hit，设置半径；Effect、Hit Effect 分别放攻击特效和命中特效的 Prefab。路径相对于 **Animator**，不是场景角色根节点；示例路径须换成真实路径。
4. 在技能图画布上，将技能根的“动画”接到 3D 节点的“输入”。要在第 15 帧对主目标造成伤害，新增“时间效果”，将触发点设在 15 帧并连到伤害节点，目标选“技能主目标”。这是定时伤害：即使 Marker 没有命中也会执行；命中特效仍由 Marker 单独控制。`Ctrl+S` 保存技能图。
5. 展开“节点内预览”，或点“独立预览窗口”。在独立窗口切换远近两种目标位置后点“重新加载配置”，对比命中与未命中。未配置目标时仍可看动作和出手特效，但不会触发命中。
6. 在场景角色根上挂 `SkillActor3D`，`Model` 指向已存在的 Animator，或 `Model Prefab` 指向要在 Awake 实例化的模型。把技能图加入 `Skills`，在 `Attributes` 为所用属性配置初值。例如施法者 Attack=50，目标 Health=100、Defense=0。目标同样挂 `SkillActor3D` 或由已有系统提供 ASC；Collider 必须在目标 ASC 的 Owner 层级下。

## 配置契约

| 配置 | 含义与限制 |
|---|---|
| `Animation3DNodeData.animation` | 图中持久化的 `SkillAnimation3D` 资产引用。多个图可共享；修改资产影响所有引用者。图窗口 Ctrl+Z 撤销的是节点或引用，不是独立配置资产的 Inspector 编辑。 |
| `clip`、`leadIn`、`blendFrames` | 主片段必填；可选前导片段从 0 开始与主片段同时采样，前 N 个技能帧从前导线性混入主片段，不额外延长技能。两者都不支持 Legacy。不是从场景 Animator Controller 的任意当前状态做淡入。 |
| `frame`、`clipEvent`、`eventName` | 帧号为 0 到 `ceil(clip.length × 30)`，含首尾。`clipEvent` 非空时，按主片段 `AnimationEvent.functionName` 绑定，同名的每处都触发，取最近的 30 Hz 技能帧，忽略 `frame`。`eventName` 是发给游戏的逻辑名称，不反射调用组件方法。 |
| `bonePath`、`localOffset`、`localEuler` | 空路径表示 Animator 根。挂点中心 = `bone.TransformPoint(localOffset)`；朝向 = `bone.rotation × Quaternion.Euler(localEuler)`。世界坐标保留 XYZ，不投影到 XY；位置偏移受模型缩放影响。缺失骨骼会拒绝播放。 |
| `effect`、`hitEffect` | 普通 Prefab，可带 ParticleSystem；分别跟随骨骼、命中的 Collider。技能结束或取消时清理。可重放预览使用固定粒子种子，不保证自定义 Update、GPU VFX Graph、脚本或材质时间的可逆性。 |
| `checkHit`、`hitRadius` | 在指定帧检查挂点球体和**主目标**各启用 Collider 的最近点，半径单位为世界单位。每个 Marker 至多触发一次命中；不需要 Rigidbody，不是沿武器轨迹的连续扫掠或范围选敌。 |
| `previewModel`、`previewTarget`、`targetOffset` | 只供隔离预览使用；运行时始终取当前施法者和传入主目标，不会生成预览替身。预览模型含多个 Animator 时默认取第一个启用层级中的 Animator，建议只保留一个。 |

**端口**：`输入` 接根节点的 `动画`。输出只来自时间轴：时间效果在指定帧执行，时间 Cue 按起止帧控制，末帧效果执行后技能自然结束。旧版 3D 图上的“事件、命中、完成”固定出口不再派发；外部旧图请先备份再重接。不要直接把“命中”改成同帧效果来模拟接触判定，两者条件不同。已有时间轨道仍按原端口 ID 恢复。

## 接口与生命周期

```csharp
// 场景运行时：SkillActor3D.Awake 已创建 ASC 并授予 Skills。
var asc = caster.AbilitySystem;
var spec = asc.Abilities.FindAbilityByGraphData(skillGraph);
bool started = asc.TryActivateAbility(spec, target.AbilitySystem);
// 订阅 caster.AnimationEvent 可接收命名事件；在订阅者禁用时退订。
// 中断：asc.CancelAbility(spec);
```

`SkillActor3D` 实现 `IAbilitySystemProvider`。一个角色只应有一个 ASC 所有者，不要再挂初始化第二个 ASC 的 Demo Unit。`GASHost` 驱动 Tick，不要在业务 Update 中额外 Tick。运行时一次只允许一个 3D 技能占用该角色的 Animator；缺失模型、无效 Clip、骨骼不匹配或模型被占用都会阻止激活。用 `profile.ValidateFor(actor.model)` 获取资源错误。需要角色移动时由游戏运动系统驱动，本播放器临时关闭 Root Motion 和原生动画事件派发，结束时恢复开关。不要同时用另一个 PlayableGraph 写同一 Animator。

```csharp
// 仅编辑器程序集；先打开窗口，再选图、跳帧或播放。
var w = UnityEditor.EditorWindow.GetWindow<SkillEditor.Editor.SkillAnimation3DPreview>();
w.LoadSkill(skillGraph);
w.Seek(15);
w.Play(0.5f);
// w.Pause();
```

`Window > Skill Editor > 3D Animation Preview` 可直接选择已保存技能图，按根节点真实连线查找配置。预览支持 0.1–4 倍速、暂停和整数帧定位。回跳会重建预览实例并从零重放；长片段的大跨度回跳成本与帧数成正比。暂停时不订阅编辑器更新。配置改动后点“重新加载配置”。

**两种预览不同**：编辑模式演示本节点的触发、过渡、骨骼、特效、碰撞和反馈，不执行任意下游脚本、不修改真实 HP。要看完整技能图（含消耗、Buff、伤害、迁移的 Cue 等），进入 Play Mode，在同一窗口选技能图、场景施法者和主目标，点“在 Game 视图施放完整技能”。此按钮通过真实 ASC 施放，会产生真实战斗结果；隔离窗口的拖帧不会倒放场景战斗。

## 迁移旧图

1. 先制作兼容角色的 3D Clip 和配置。Spine 动画没有到 Humanoid 骨骼、材质或 Clip 的无损自动转换。
2. 在 Project 中同时选中**一个旧技能图**和**一个 3D 动画配置**，右键 `Skill Editor > Create 3D Skill Copy`。
3. 工具在原目录生成独立 `_3D.asset`，保留节点 GUID、位置、原连线、时间效果及 Cue 起止帧，按原轨道 ID 恢复输出，不覆盖原图。末帧按新 Clip 计算；循环旧动画或超出新 Clip 的轨道会被拒绝。公式时长不会自动变速重定时。
4. 需要同时装备旧版和新版时，为新版配置独立业务技能编号，勿仅依赖资产文件名。旧图保持原来的运行方式，不需要批量重存。
5. 对依赖旧 `Physics2D` 的搜索、放置物和投射物逐个复核。**保留连线不等于把旧物理算法转换成 3D**。需要接触伤害时，应另行判断命中，不能只依赖轨道触发帧。绑定真实角色前也应检查材质管线、骨骼导入优化是否剔除了挂点，以及 Collider 层级。

## 实现与验收

| 层 | 文件与职责 |
|---|---|
| Data | `Data/Task/SkillAnimation3D.cs`：配置、Marker、节点 DTO 和验证；枚举使用新值 23，原 Animation=20 不变。 |
| Runtime | `Runtime/Integration/SkillActor3D.cs` 绑定角色、模型、属性；`SkillAnimation3DPlayer.cs` 手动采样 Playables、处理事件、特效、命中；`Runtime/Ability/GameplayAbilitySpec.Animation3D.cs` 与根节点生命周期及 SpecExecutor 对接。 |
| Editor | `Editor/Task/Animation/Animation3DNode.cs`、`SkillAnimation3DPreview.cs`、`SkillAnimation3DMigration.cs` 分别提供图节点、隔离预览和只创建副本的迁移。Editor 引用 Runtime，反向没有 Editor 依赖。 |

**发布前验收矩阵**：

| 维度 | 当前边界与应做检查 |
|---|---|
| URP / Built-in / HDRP | 已验证当前 URP；使用 PreviewRenderUtility 的 SRP 渲染入口，无硬编码 URP shader。Built-in 和 HDRP 的实际项目、灯光、目标材质、透明粒子需分别实测，不能以 API 通用代替认证。 |
| Unity Prefab / FBX / glTF | 核心消费导入后的 Animator、AnimationClip、Collider，不解析文件字节。已验证原生 Prefab + Generic 动画；生产 FBX/Humanoid 和 glTF/GLB 需用目标项目导入器、真实 Avatar、实际材质验证。纯 OBJ/静态网格不能自行提供骨骼动画。 |
| 时序与性能 | 技能逻辑步长固定 30 Hz，低刷新时按先后顺序补算跨过的每个技能帧，不等于显示器呈现每个中间帧。对真实角色、长片段、高粒子数分别测编辑器与目标平台 P95/P99 帧耗时；不承诺任意设备“零掉帧”。 |
| 对齐与释放 | 用同一模型和 Clip 比较预览/实机在 0、命中、末帧的挂点世界位置和目标最近点；在播放中取消、关预览、销毁角色并检查 Graph、特效和编辑器回调。GPU 粒子、引擎原生物理模拟和自定义脚本需独立对照。 |
