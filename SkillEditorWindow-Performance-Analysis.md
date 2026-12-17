# SkillEditorWindow 卡顿原因分析报告

**范围与证据。** 项目版本为 Unity `6000.3.2f1`。本报告依据当前编辑器源码、随项目提供的 Spine 源码、资源树目录中的 11 个技能资产，以及本机现有 `Editor.log`。未修改代码、添加插桩、执行保存或进入 Play Mode，也未采集新的 CPU/GPU 帧时间或内存快照。下文的“高优先级”表示调用路径明确、对相应症状解释力强，不是实测耗时排名。

## 一、核心判断

| 卡顿出现的时机 | 优先归因 | 有区分度的表现 |
|---|---|---|
| 打开带 Spine 的图后，不播放也不操作 | 已初始化的动画节点仍在每次编辑器更新时请求窗口重绘 | 动画帧号不动，但窗口并未停止请求刷新 |
| 同一会话反复切图、删除动画节点后越来越慢 | 旧节点的全局更新订阅与预览资源没有随视图移除而释放 | 当前图相同，先前打开过哪些图却可能改变当前负载 |
| 只在播放或拖动播放头时连续掉帧 | Spine 骨骼求值、网格更新与手动相机渲染；拖动按指针事件触发 | 暂停后这一部分应下降，但窗口重绘不一定消失 |
| 点击文件、按保存或关闭时突然停一下 | 切图时旧图可能同步保存，新图整图重建并初始化预览 | 修改后切图比未修改切图多一道资产保存和刷新 |
| 仅在某种编辑手势下迟滞 | 点击重建 Inspector；滚轮重建刻度标签；开始连线扫描全图端口 | 成本分别跟字段、轨道或端口数量变化，不是同一个逐帧循环 |

最值得区分的是**当前图的持续成本**和**历史图留下的持续成本**。即便当前屏幕上没有 Spine 节点，也不能用该画面排除后者。反过来，刚打开窗口、从未加载过可初始化的预览时，这两条路径都不能解释当时的卡顿。

## 二、UI 渲染与循环执行频率

1. **暂停不停止窗口重绘请求。** `AnimationNode.OnSkeletonDataAssetChanged` 成功初始化后就订阅 `EditorApplication.update`，不要求已选动画或正在播放。`OnEditorUpdate` 每次均调用按钮文本更新和 `RepaintPreview`；后者标记预览容器重绘，并对已找到的宿主调用 `EditorWindow.Repaint()`。窗口查找使用缓存，只在缓存为空且有面板时才枚举所有编辑器窗口。这里没有基于可见性、相同帧或预览内容是否变化的提前退出。多个节点会发出多个请求；Unity 可以合并请求，不能将请求数直接等同于实际绘制次数。**表现：** 有效骨骼绑定后，暂停、平移到图外或不操作，仍可能有持续 Editor CPU 开销。暂停时渲染器内部提前返回，**不是每次更新都调用 `Camera.Render`**。依据：`Editor/Task/Animation/AnimationNode.cs:225–267,350–399,427–446`；`SpinePreviewRenderer.cs:227–230`。
2. **播放时，每个预览独立更新和渲染。** 更新回调启用 Renderer，调用 `SkeletonAnimation.Update`、`LateUpdate`、`Camera.Render`，再关闭 Renderer；同时推进时间轴指示器。`deltaTime` 上限 0.1 秒限制的是一次推进的时间，不限制回调频率；即使显示帧号没有变化也没有跳过渲染。**表现：** 开始播放后负载增加，同时播放多个节点、骨骼或网格较复杂时更明显；主线程、渲染提交与 GPU 的各自占比未知。依据：`SpinePreviewRenderer.cs:227–280`；`Timeline/PlaybackIndicator.cs:36–45`。
3. **播放头拖动逐事件求值。** 捕获指针后，每次 `PointerMove` 均计算并取整目标帧，不比较是否仍为上一帧，直接发出 Seek。Seek 重置骨骼姿态、设置轨道时间、更新网格、渲染并请求重绘。**表现：** 不播放也能在快速拖动播放头时卡，甚至指针在同一整数帧内移动也可能重复做功。普通 Cue 区间或 Effect 标记拖动不同：移动时主要改数据和布局，数据修改通知在松手时发出。依据：`Timeline/PlaybackIndicator.cs` 的 `OnPointerMove`；`SpinePreviewRenderer.cs:180–205`；`Timeline/CueRegionManipulator.cs`、`TimeEffectTrack.cs` 的拖动处理。
4. **整窗重绘会放大混合 UI 的绘制成本。** 左栏在 UI Toolkit 的 `ScrollView` 中嵌入 IMGUI `TreeView`；预览自己也是 `IMGUIContainer`，绘制纹理、申请布局矩形，有有效帧数时格式化文字标签。窗口重绘会给可见 IMGUI 区域带来额外绘制机会；实际回调次数、裁剪与缓存由 Unity 控制。GraphView 平移、缩放时，还需显示当前可见节点、连线及节点内时间轴。**表现：** 同样的预览负载下，显示的复杂节点越多，交互越可能不平滑。没有证据表明每次重绘都重建整棵资源树或 Inspector。依据：`SkillEditorWindow.cs:263–295`；`AnimationNode.cs:324–345`。
5. **时间轴缩放和时长输入会重建刻度标签。** 有效滚轮缩放执行 `SetDuration`，查询并删除已有刻度 Label，再逐个创建可见主刻度 Label，标脏矢量刻度绘制，并遍历所有轨道更新布局。帧数字段值变更也调用 `UpdateDuration`；初始化中 `UpdateDuration` 和随后的 `SetDuration` 都会更新刻度。轨道数量匹配时 `RefreshAllTracks` 有复用分支，不能笼统判定每次缩放都销毁轨道。**表现：** 连续滚轮、输入帧数或大量轨道初始化时更易出现布局和短命对象峰值；刻度工作按可见宽度与缩放计算，并非遍历整段动画的每一帧。依据：`Timeline/TimelineView.cs:141–172,218–277,338`；`Timeline/TimelineRuler.cs:47–57,151–194`。

## 三、事件响应与属性更新

6. **点击同一节点也会重建右栏。** GraphView 在左键按下的捕获阶段沿目标父链找节点，立刻通知窗口。`UpdateSelection` 没有同节点短路，取消旧订阅、清空子树、重新读取枚举显示名、创建 Inspector 并重新构建字段和回调。点击空白也重建提示，批量删除可多次通知空选择。**表现：** 重复选择同一复杂节点、点击节点内字段或开始拖动的瞬间发顿，而不操作时该路径本身不循环。枚举反射和工厂选择存在，但相较整棵表单重建不能仅凭源码断言是主因。依据：`Base/GraphView/SkillGraphView.cs:91–110,123–159`；`Base/Inspector/NodeInspectorView.cs:70–142`。
7. **选中节点的数据通知会再走一次完整 Inspector 构建。** `OnNodeDataChanged` 调用 `UpdateSelection(currentNode)` 后才通知窗口标脏；“已经脏了”的短路只减少保存按钮更新，挡不住前面的 UI 重建。此路径限于当前已订阅节点及实际发出通知的字段。字段较多、含折叠组或标签控件的 Inspector 成本更高；动画节点本身使用简单的默认 Inspector。**表现：** 某些节点输入一连串字符、反复增删字段或结束拖动时右栏更新迟滞，但不代表每次编辑都写磁盘。依据：`Base/Inspector/NodeInspectorView.cs` 的 `OnNodeDataChanged`，`NodeInspectorFactory.cs`、`DefaultNodeInspector.cs`；`SkillEditorWindow.cs` 的 `MarkGraphDirty`。
8. **端口筛选、复制粘贴的成本与操作规模相关。** GraphView 被请求计算可兼容端口时先 `ports.ToList()`，再过滤并生成第二个列表。快捷键复制把所选节点数据转 JSON，粘贴先反序列化验证，再反序列化执行并逐个建节点。普通鼠标移动仅转换坐标记录粘贴位置，没有全图扫描。**表现：** 端口很多时开始拉线，高数量节点粘贴时出现短暂停顿，而单纯移动鼠标不应归因于上述序列化。依据：`Base/GraphView/SkillGraphView.NodeCreation.cs:68–73`、`SkillGraphView.CopyPaste.cs:13–64`、`SkillGraphView.cs:42–82`。

## 四、数据加载、保存与文件系统

9. **切图不是切换引用，而是同步重建视图。** 点击有效的新资产后 `LoadAssetAtPath`，移除旧节点和边，再经工厂逐节点构造 UI、恢复数据，逐条恢复连接。GUID 查节点已有字典；端口查找仍有 UI 子树查询、临时列表或轨道线性查找。窗口先 `ClearGraph`，`LoadGraph` 入口又调用一次，第二次通常只处理空图，不能算两次完整销毁。每节点还有延迟约 50 ms 的标题样式任务；全览在布局后另行调度。**表现：** 点击后先停顿，图已经出现后还可能有第二次轻顿；与节点、端口、连线数和节点类型有关，不仅取决于 `.asset` 字节数。重复点击同一已加载文件有跳过分支。依据：`SkillEditorWindow.cs:153–181,349–392`；`Base/GraphView/SkillGraphView.Serialization.cs:11–95`；`Base/Node/SkillNodeBase.cs:25–60`。
10. **读取动画节点会主动创建 Spine 预览，无须点击播放。** 加载时 `LoadData → SyncUIFromData → OnSkeletonDataAssetChanged → Initialize`。会创建骨骼对象、相机、RenderTexture，生成初始网格并渲染；已保存的动画名称有效时，恢复动画又 Seek 到第 0 帧并渲染。替换骨骼时还会同步销毁原预览。磁盘 11 个技能中有 8 个写入非空骨骼引用，例如“三火球”；“急速”的引用明确为零。**表现：** 节点数相近，带骨骼的图可能明显慢于无骨骼的图，且从未按播放也会发生。依据：`AnimationNode.cs:221–297,584–620`；`SpinePreviewRenderer.cs:61–134,155–205`。
11. **保存是整图收集加项目级资产操作。** `SaveGraph` 先清空模型的节点和连接列表，遍历全部节点回收其数据引用、更新位置，并逐条创建连接记录；随后 `SetDirty → AssetDatabase.SaveAssets → AssetDatabase.Refresh`。`SaveAssets` 不只针对当前技能，`Refresh` 检查资产变化，是否引发导入以及用时取决于当时的项目状态。手动保存没有“未改动则跳过”；切图、选文件夹、关闭时仅在脏标记为真时自动保存。**表现：** Ctrl+S、离开已修改图或关闭时整个编辑器短暂停顿；不解释静置时持续掉帧。已有日志记录了 `OnDisable → SaveCurrentGraph`，不能把日志附近所有 Asset Pipeline 用时算作该函数的独占耗时。依据：`SkillEditorWindow.cs:41–58,184–202,350–378`；`Base/GraphView/SkillGraphView.Serialization.cs:97–150`。
12. **资源树重载执行同步目录遍历。** 窗口构建资源树时 `Reload → BuildRoot`，递归枚举目录与 `.asset`，读取创建时间排序，为每项创建树节点和路径映射。新建、重命名、删除、移动等操作还会执行资产刷新和整树重载。**表现：** 开窗或整理文件时卡，慢磁盘和大量资源会放大；当前仅 11 个技能，若症状是暂停状态持续发热，该项优先级较低。依据：`SkillAssetTreeView.cs:21–107,191–221,261–301,355–388`。

## 五、内存占用与资源释放

13. **最高优先级的生命周期问题：从图上移除不等于停止预览。** 每个成功初始化的 `AnimationNode` 以实例方法订阅全局 `EditorApplication.update`。切图只 `RemoveElement`，窗口关闭只清空视觉树，图变更处理也没有清理预览。退订存在于 `CleanupSpineRenderer`，由更换资源、失败路径或 `~AnimationNode()` 调用；未找到节点移出面板时调用它的代码。静态事件持有实例，指望该实例先被 GC、再在终结器中退订，不能解除这个持有关系。终结器本身也不是执行 Unity 对象销毁的可靠主线程时机。**表现：** 每次重新进入带骨骼的图都可能增加历史订阅和预览对象；旧图正在播放时，移出后甚至可能继续执行骨骼和相机工作。关闭窗口也不是可靠的清理边界。源码支持持有链，尚无快照给出实际残留数量或增长速率。依据：`AnimationNode.cs:372–400,625–629`；`Base/GraphView/SkillGraphView.cs:93–119,161–168`；`SkillEditorWindow.cs:41–50`。
14. **原生占用、短命托管分配和有限引用滞留应分开判断。** 每套预览独立持有骨骼对象、网格相关组件、隐藏相机及默认 `300×200`、ARGB32、16 位深度的 RT。仅颜色像素约 234 KiB/套，未含深度、驱动对齐和网格，也不是实测显存。正常 `Cleanup` 包含 `Release` 和 `DestroyImmediate`，关键是何时能到达。另一路是 Inspector、刻度 Label、端口查询列表、帧号字符串等短命托管分配，可能产生周期性 GC 停顿。`UpdateSelection(null)` 还保留最后一个 `currentInspector`，可能暂时保留旧节点和上下文，但该单一引用与全局订阅逐次累积不同。**表现：** 原生对象数跨切图不回落支持资源滞留；操作期间分配升高、随后回收则更符合临时分配。依据：`SpinePreviewRenderer.cs:61–126,294–329`；`NodeInspectorView.cs:70–128`。
15. **预览初始化失败另有孤立对象风险。** 调用 Spine 工厂时传入 `destroyInvalid:false`；工厂先创建 GameObject 再初始化。如果实例化中途抛异常，工厂不会在这个参数下销毁对象，调用方也还没有给 `_previewObject` 赋值，外层 `Cleanup` 无法通过该字段回收它。**表现：** 仅在对应失败分支、尤其是反复尝试异常资产时才可能出现额外对象。正常的材质警告不等于初始化抛异常，现有证据不能把两者混为一谈。依据：`SpinePreviewRenderer.cs:74–85,131–135`；`Third/Spine/Editor/spine-unity/Editor/Utility/AssetUtility.cs:1199–1218`。

## 六、跨模块开销与历史日志

16. **Spine 材质警告已在真实加载链上发生。** 本机 `Editor.log` 约第 22690–22712 行记录 `SP_Zhanshi` 的预乘 Alpha 图集与 Linear 色彩空间警告，调用栈从 `SkillEditorWindow.LoadGraphFromPath` 经动画节点加载一路到 Spine 实例化、`SkeletonRenderer.Initialize` 和 `ExtractStackTrace`。这能证明部分切图确实支付了警告格式化、栈提取和日志写入成本，不能证明色彩空间是持续卡顿的根因。图里若有坏连接，序列化模块也会逐条警告；后者是条件性风险，不是此次已证实的日志来源。
17. **Cue 时长查询连接到粒子预制体；标签选择连接到资产数据库。** Timeline 端口连接或断开后安排约 50 ms 的一次性回调。关联非循环粒子 Cue 时，时长辅助函数遍历预制体子层级全部粒子系统；音频路径则主要读取片段长度。标签选择器在缓存未命中时调用 `FindAssets`，不是每次 Inspector 重绘都搜索项目。**表现：** 恢复或修改大量 Cue 连线后稍晚出现尖峰；第一次打开标签选择器慢，不等于普通节点编辑一直慢。依据：`Timeline/TimelinePort.cs:35–68`、`TimeCueTrack.cs:300–327`、`CueDurationHelper.cs:39–77`；`Editor/Tags/GameplayTagFieldControls.cs:117–146,370–402`。
18. **运行测试场景的异常是独立干扰项。** 同一份日志约第 20441–20685 行可见重复的旧 Input API 异常，栈指向 `SkillFrameworkRuntimeHarness.Update:29`，而非技能窗口。**表现：** 若在该测试场景运行期间观察到所有编辑器窗口一起变慢，持续抛异常与 Console 写入可能叠加；它不能解释纯 Edit Mode 下、只在加载带骨骼图后出现的现象。未发现依据将 Luban 导表或运行时技能执行器列为窗口的固定逐帧调用者。

## 七、证据边界与无代码判别方式

| 待区分的问题 | 最有区分力的观察 |
|---|---|
| 暂停重绘还是播放渲染？ | 在相同图、视口和窗口尺寸下比对暂停/播放的 Profile Editor 主线程和渲染样本。暂停时预览回调可存在，但不应由其播放分支调用 `Camera.Render`。 |
| 历史图滞留还是当前图复杂？ | 从新的编辑器会话记录空窗基线，打开“三火球”再切到无骨骼引用的“急速”，重复后回到同一视图；对比 `SpinePreviewCamera`、RT 和 `AnimationNode` 数量及引用链。仅看进程总内存不足以证明泄漏。 |
| 资产刷新还是新图构建？ | 对同一对图分别观察未修改切换、已修改切换及单独保存；分开看 AssetDatabase、Spine 初始化、UI 布局以及下一次全览，不将其合成一个原因。 |
| 短命分配还是异常日志？ | 只做一种动作：重复点同一节点、滚动时间轴、拖播放头或运行测试场景。对齐 `GC.Alloc`、收集时刻、日志栈及输入事件，而非把发生在同一会话的警告都归给窗口。 |

**最终结论：** 已有最强证据指向动画预览的两个独立问题：暂停仍请求整窗重绘，以及移除节点没有解除全局更新订阅。前者解释“开着就慢”，后者解释“越用越慢”。加载、保存、Inspector 和时间轴各自能解释特定操作的尖峰。没有现场 Profiler 或内存快照，不能严谨给出各项毫秒数、占比，或断言所有卡顿只有一个根因。
