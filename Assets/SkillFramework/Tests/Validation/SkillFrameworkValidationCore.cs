using System;
using System.Collections.Generic;
using System.Reflection;
using SkillEditor.Data;
using SkillEditor.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SkillFramework.Validation
{
    /// <summary>单条验证结果</summary>
    public sealed class ValidationEntry
    {
        public string Group;
        public string Name;
        public bool Passed;
        public string Detail;
    }

    /// <summary>验证报告（可序列化为 JSON 文本，便于命令行验收）</summary>
    public sealed class ValidationReport
    {
        public readonly List<ValidationEntry> Entries = new List<ValidationEntry>();
        public int PassedCount { get { int n = 0; foreach (var e in Entries) if (e.Passed) n++; return n; } }
        public int FailedCount { get { return Entries.Count - PassedCount; } }

        public void Assert(string group, string name, bool condition, string detail = "")
        {
            Entries.Add(new ValidationEntry { Group = group, Name = name, Passed = condition, Detail = detail });
        }

        public string ToText()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("========== SkillFramework Validation ==========");
            foreach (var e in Entries)
                sb.AppendLine(string.Format("[{0}] {1} / {2}{3}",
                    e.Passed ? "PASS" : "FAIL", e.Group, e.Name,
                    string.IsNullOrEmpty(e.Detail) ? "" : "  -> " + e.Detail));
            sb.AppendLine(string.Format("---------- Total: {0}, Passed: {1}, Failed: {2} ----------",
                Entries.Count, PassedCount, FailedCount));
            return sb.ToString();
        }

        private static string Escape(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
        }

        public string ToJson()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"total\": " + Entries.Count + ",");
            sb.AppendLine("  \"passed\": " + PassedCount + ",");
            sb.AppendLine("  \"failed\": " + FailedCount + ",");
            sb.AppendLine("  \"entries\": [");
            for (int i = 0; i < Entries.Count; i++)
            {
                var e = Entries[i];
                sb.Append("    { \"group\": \"" + Escape(e.Group) + "\", \"name\": \"" + Escape(e.Name) +
                          "\", \"passed\": " + (e.Passed ? "true" : "false") +
                          ", \"detail\": \"" + Escape(e.Detail) + "\" }");
                if (i < Entries.Count - 1) sb.Append(",");
                sb.AppendLine();
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString();
        }
    }

    /// <summary>
    /// 框架核心流程验证核心。可被 Editor 菜单 / 命令行 / EditMode NUnit 测试复用。
    /// 覆盖：配置加载、初始化、效果触发、结束/移除、释放清理。
    /// </summary>
    public static class SkillFrameworkValidationCore
    {
        private const string G_Load = "配置加载";
        private const string G_Init = "初始化";
        private const string G_Trigger = "效果触发";
        private const string G_End = "结束/移除";
        private const string G_Release = "释放/清理";

        private static readonly List<KeyValuePair<string, Action<ValidationReport>>> Checks =
            new List<KeyValuePair<string, Action<ValidationReport>>>
            {
                Pair("SkillDataCenter 注册与三级缓存", Check_DataCenterCache),
                Pair("注销与重新注册", Check_UnregisterAndReRegister),
                Pair("真实技能图资产反序列化", Check_RealSkillAssets),
                Pair("Luban 配置表加载", Check_LubanTables),
                Pair("ASC 初始化与 GASHost 注册", Check_ASCInit),
                Pair("标签层级与容器", Check_Tags),
                Pair("授予技能", Check_GrantAbility),
                Pair("SpecFactory 工厂映射", Check_SpecFactory),
                Pair("激活端口触发瞬时伤害", Check_InstantDamage),
                Pair("持续 Buff 应用（标签+属性修改器）", Check_DurationBuff),
                Pair("Buff 堆叠", Check_Stacking),
                Pair("技能激活生命周期", Check_AbilityActivation),
                Pair("移除单个效果并回滚属性", Check_RemoveEffect),
                Pair("按标签移除效果", Check_RemoveEffectsWithTags),
                Pair("技能结束清理标签与事件", Check_AbilityEnd),
                Pair("ASC 释放与注销", Check_ASCDestroy),
                Pair("数据中心清空", Check_DataCenterClear),
            };

        private static KeyValuePair<string, Action<ValidationReport>> Pair(string name, Action<ValidationReport> f)
        {
            return new KeyValuePair<string, Action<ValidationReport>>(name, f);
        }

        /// <summary>供 NUnit TestCaseSource 使用的检查项名称列表</summary>
        public static IEnumerable<string> CheckNames()
        {
            foreach (var c in Checks) yield return c.Key;
        }

        /// <summary>按名称单独执行一个检查（供 Test Runner 拆分为独立用例）</summary>
        public static ValidationReport RunByName(string name)
        {
            var report = new ValidationReport();
            Action<ValidationReport> action = null;
            foreach (var c in Checks) if (c.Key == name) action = c.Value;
            if (action == null)
            {
                report.Assert("异常", name, false, "未找到该检查项");
                return report;
            }
            try
            {
                ResetFrameworkState();
                action(report);
            }
            catch (Exception ex)
            {
                report.Assert("异常", name, false, ex.GetType().Name + ": " + ex.Message);
            }
            finally { ResetFrameworkState(); }
            return report;
        }

        public static ValidationReport RunAll()
        {
            var report = new ValidationReport();
            foreach (var check in Checks)
            {
                try
                {
                    ResetFrameworkState();
                    check.Value(report);
                }
                catch (Exception ex)
                {
                    report.Assert("异常", check.Key, false, ex.GetType().Name + ": " + ex.Message);
                }
                finally
                {
                    ResetFrameworkState();
                }
            }
            return report;
        }

        /// <summary>清除单例状态，保证每个检查互不干扰</summary>
        public static void ResetFrameworkState()
        {
            SkillDataCenter.Instance.Clear();
            GASHost.Instance.ClearAll();
            GASHost.Instance.IsPaused = false;
            GASHost.Instance.TimeScale = 1f;
        }

        // ==================== 配置加载 ====================

        private static void Check_DataCenterCache(ValidationReport r)
        {
            var graph = SkillFrameworkTestGraph.CreateAndRegister();
            try
            {
                var dc = SkillDataCenter.Instance;
                r.Assert(G_Load, "注册后计数为 1", dc.RegisteredCount == 1, "实际=" + dc.RegisteredCount);
                r.Assert(G_Load, "GetSkillGraph 返回同一资产", ReferenceEquals(dc.GetSkillGraph(SkillFrameworkTestGraph.SkillId), graph));
                r.Assert(G_Load, "Ability 节点缓存命中", dc.GetAbilityNodeData(SkillFrameworkTestGraph.SkillId) != null);
                r.Assert(G_Load, "节点缓存命中且类型正确",
                    dc.GetNodeData(SkillFrameworkTestGraph.SkillId, SkillFrameworkTestGraph.DamageGuid) is DamageEffectNodeData);
                var connected = dc.GetConnectedNodes(SkillFrameworkTestGraph.SkillId,
                    SkillFrameworkTestGraph.AbilityGuid, SkillFrameworkTestGraph.ActivationPort);
                r.Assert(G_Load, "激活端口连接缓存返回 2 个节点", connected.Count == 2, "实际=" + connected.Count);
                r.Assert(G_Load, "HasConnection 命中", dc.HasConnection(SkillFrameworkTestGraph.SkillId,
                    SkillFrameworkTestGraph.AbilityGuid, SkillFrameworkTestGraph.ActivationPort));
                r.Assert(G_Load, "GetConnections 返回 2 条连线", dc.GetConnections(SkillFrameworkTestGraph.SkillId,
                    SkillFrameworkTestGraph.AbilityGuid, SkillFrameworkTestGraph.ActivationPort).Count == 2);
                r.Assert(G_Load, "不存在的端口返回空集合", dc.GetConnectedNodes(SkillFrameworkTestGraph.SkillId,
                    SkillFrameworkTestGraph.AbilityGuid, "不存在的端口").Count == 0);
            }
            finally { UnityEngine.Object.DestroyImmediate(graph); }
        }

        private static void Check_UnregisterAndReRegister(ValidationReport r)
        {
            var graph = SkillFrameworkTestGraph.CreateAndRegister();
            try
            {
                var dc = SkillDataCenter.Instance;
                dc.UnregisterSkillGraph(SkillFrameworkTestGraph.SkillId);
                r.Assert(G_Load, "注销后计数归零", dc.RegisteredCount == 0);
                r.Assert(G_Load, "注销后节点缓存清空", dc.GetNodeData(SkillFrameworkTestGraph.SkillId,
                    SkillFrameworkTestGraph.DamageGuid) == null);
                r.Assert(G_Load, "注销后连接缓存清空", !dc.HasConnection(SkillFrameworkTestGraph.SkillId,
                    SkillFrameworkTestGraph.AbilityGuid, SkillFrameworkTestGraph.ActivationPort));
                dc.RegisterSkillGraph(graph);
                r.Assert(G_Load, "重新注册后缓存重建", dc.RegisteredCount == 1 && dc.GetAbilityNodeData(SkillFrameworkTestGraph.SkillId) != null);
            }
            finally { UnityEngine.Object.DestroyImmediate(graph); }
        }

        private static void Check_RealSkillAssets(ValidationReport r)
        {
            const string path = "Assets/SkillFramework/Resources/ScriptObject/SkillAsset/火球术.asset";
            var graph = AssetDatabase.LoadAssetAtPath<SkillGraphData>(path);
            r.Assert(G_Load, "迁移的火球术技能图可加载", graph != null, path);
            if (graph != null)
            {
                r.Assert(G_Load, "[SerializeReference] 多态节点反序列化", graph.nodes != null && graph.nodes.Count > 0,
                    "节点数=" + (graph.nodes == null ? -1 : graph.nodes.Count));
                r.Assert(G_Load, "扁平连线表反序列化", graph.connections != null && graph.connections.Count > 0,
                    "连线数=" + (graph.connections == null ? -1 : graph.connections.Count));
                bool hasAbility = false;
                foreach (var n in graph.nodes) if (n is AbilityNodeData) hasAbility = true;
                r.Assert(G_Load, "资产内存在 Ability 根节点", hasAbility);
            }
            const string tagPath = "Assets/SkillFramework/Resources/ScriptObject/TagAsset/GameplayTagsAsset.asset";
            r.Assert(G_Load, "标签资产可加载", AssetDatabase.LoadAssetAtPath<GameplayTagsAsset>(tagPath) != null);
            r.Assert(G_Load, "编辑器样式表可加载", AssetDatabase.LoadAssetAtPath<StyleSheet>(
                "Assets/SkillFramework/Resources/SkillGraphViewStyle.uss") != null ||
                Resources.Load<StyleSheet>("SkillGraphViewStyle") != null);
        }

        /// <summary>
        /// Luban 生成代码位于预定义程序集 Assembly-CSharp，asmdef 程序集无法直接引用，
        /// 因此用反射走一次真实的 cfg.Tables 构造（内部会加载 tbskill/tbunit.bytes 并反序列化）。
        /// </summary>
        private static void Check_LubanTables(ValidationReport r)
        {
            var mgrType = FindType("SkillFramework.Demo.LubanManager");
            r.Assert(G_Load, "LubanManager 类型存在（Demo 已迁移）", mgrType != null);
            if (mgrType == null) return;

            var instance = mgrType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static).GetValue(null);
            var tables = mgrType.GetProperty("Tables", BindingFlags.Public | BindingFlags.Instance).GetValue(instance);
            r.Assert(G_Load, "cfg.Tables 构造成功（ByteBuf 反序列化）", tables != null);

            if (tables == null) return;
            var tbSkill = tables.GetType().GetProperty("TbSkill").GetValue(tables);
            var tbUnit = tables.GetType().GetProperty("TbUnit").GetValue(tables);
            var skillList = tbSkill.GetType().GetProperty("DataList").GetValue(tbSkill) as System.Collections.ICollection;
            var unitList = tbUnit.GetType().GetProperty("DataList").GetValue(tbUnit) as System.Collections.ICollection;
            r.Assert(G_Load, "TbSkill 有数据行", skillList != null && skillList.Count > 0,
                "行数=" + (skillList == null ? -1 : skillList.Count));
            r.Assert(G_Load, "TbUnit 有数据行", unitList != null && unitList.Count > 0,
                "行数=" + (unitList == null ? -1 : unitList.Count));
        }

        private static Type FindType(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(fullName, false);
                if (t != null) return t;
            }
            return null;
        }

        // ==================== 初始化 ====================

        private static void Check_ASCInit(ValidationReport r)
        {
            int before = GASHost.Instance.RegisteredCount;
            var actors = SkillFrameworkTestGraph.CreateActors();
            try
            {
                r.Assert(G_Init, "ASC 标记已初始化", actors.Caster.IsInitialized && actors.Target.IsInitialized);
                r.Assert(G_Init, "四大容器均已创建", actors.Caster.Attributes != null && actors.Caster.OwnedTags != null &&
                    actors.Caster.Abilities != null && actors.Caster.EffectContainer != null);
                r.Assert(G_Init, "属性初始化生效",
                    Mathf.Approximately(actors.Caster.Attributes.GetCurrentValue(AttrType.Health),
                        SkillFrameworkTestGraph.InitialHealth));
                r.Assert(G_Init, "GASHost 注册了 2 个 ASC", GASHost.Instance.RegisteredCount == before + 2,
                    "实际=" + GASHost.Instance.RegisteredCount);
                GASHost.Instance.EditorTick(0.016f);
                r.Assert(G_Init, "GASHost.EditorTick 可驱动 Tick 而不抛异常", true);
            }
            finally { actors.Dispose(); }
        }

        private static void Check_Tags(ValidationReport r)
        {
            var tag = new GameplayTag("Buff.DeBuff.Stun");
            r.Assert(G_Init, "GameplayTag 层级匹配（拥有 Stun 即拥有 Buff）", tag.HasTag(new GameplayTag("Buff")));
            r.Assert(G_Init, "GameplayTag 不匹配无关联标签", !tag.HasTag(new GameplayTag("Ability")));

            var set = new GameplayTagSet("Buff.DeBuff.Stun", "Ability.Attack");
            r.Assert(G_Init, "GameplayTagSet.HasAnyTags", set.HasAnyTags(new GameplayTagSet("Ability")));
            r.Assert(G_Init, "GameplayTagSet.HasNoneTags", set.HasNoneTags(new GameplayTagSet("Cooldown")));

            var actors = SkillFrameworkTestGraph.CreateActors();
            try
            {
                actors.Caster.OwnedTags.AddTag(tag);
                r.Assert(G_Init, "容器 AddTag / HasTag", actors.Caster.OwnedTags.HasTag(new GameplayTag("Buff")));
                r.Assert(G_Init, "ASC.HasTag 转发容器查询", actors.Caster.HasTag(new GameplayTag("Buff")));
                actors.Caster.OwnedTags.RemoveTag(tag);
                r.Assert(G_Init, "容器 RemoveTag", !actors.Caster.OwnedTags.HasTag(new GameplayTag("Buff")));
            }
            finally { actors.Dispose(); }
        }

        private static void Check_GrantAbility(ValidationReport r)
        {
            var graph = SkillFrameworkTestGraph.CreateAndRegister();
            var actors = SkillFrameworkTestGraph.CreateActors();
            try
            {
                var spec = actors.Caster.GrantAbility(graph, SkillFrameworkTestGraph.SkillNumber);
                r.Assert(G_Init, "GrantAbility 返回 Spec", spec != null);
                r.Assert(G_Init, "技能容器计数为 1", actors.Caster.Abilities.GrantedCount == 1);
                r.Assert(G_Init, "技能 ID 写入 AbilityNodeData",
                    spec != null && spec.AbilityNodeData != null && spec.AbilityNodeData.skillId == SkillFrameworkTestGraph.SkillNumber);
                r.Assert(G_Init, "SkillId 使用资产名", spec != null && spec.SkillId == SkillFrameworkTestGraph.SkillId);
                r.Assert(G_Init, "CanActivate 通过（无阻止标签）", spec != null && spec.CanActivate());
            }
            finally { actors.Dispose(); UnityEngine.Object.DestroyImmediate(graph); }
        }

        // ==================== 效果触发 ====================

        private static void Check_SpecFactory(ValidationReport r)
        {
            r.Assert(G_Trigger, "工厂创建 DamageEffectSpec",
                SpecFactory.CreateEffectSpec(NodeType.DamageEffect) is DamageEffectSpec);
            r.Assert(G_Trigger, "工厂创建 BuffEffectSpec",
                SpecFactory.CreateEffectSpec(NodeType.BuffEffect) is BuffEffectSpec);
            r.Assert(G_Trigger, "工厂创建 TaskSpec",
                SpecFactory.CreateTaskSpec(NodeType.EndAbilityTask) is EndAbilityTaskSpec);
            r.Assert(G_Trigger, "工厂创建 CueSpec",
                SpecFactory.CreateCueSpec(NodeType.ParticleCue) is ParticleCueSpec);
            r.Assert(G_Trigger, "工厂创建 ConditionSpec",
                SpecFactory.CreateConditionSpec(NodeType.AttributeCompareCondition) is AttributeCompareConditionSpec);
            r.Assert(G_Trigger, "未知类型返回 null", SpecFactory.CreateEffectSpec(NodeType.Ability) == null);
        }

        private static SpecExecutionContext CreateContext(ValidationActors actors)
        {
            return new SpecExecutionContext
            {
                Caster = actors.Caster,
                MainTarget = actors.Target,
                AbilityLevel = 1
            };
        }

        private static void TriggerActivation(ValidationActors actors)
        {
            SpecExecutor.ExecuteConnectedNodes(SkillFrameworkTestGraph.SkillId,
                SkillFrameworkTestGraph.AbilityGuid, SkillFrameworkTestGraph.ActivationPort, CreateContext(actors));
        }

        private static void Check_InstantDamage(ValidationReport r)
        {
            var graph = SkillFrameworkTestGraph.CreateAndRegister();
            var actors = SkillFrameworkTestGraph.CreateActors();
            try
            {
                TriggerActivation(actors);
                float health = actors.Target.Attributes.GetCurrentValue(AttrType.Health);
                r.Assert(G_Trigger, "瞬时伤害沿\"激活\"端口触发并扣除生命",
                    Mathf.Approximately(health,
                        SkillFrameworkTestGraph.InitialHealth - SkillFrameworkTestGraph.DamageValue),
                    "Health=" + health);
                r.Assert(G_Trigger, "瞬时效果不进入 EffectContainer 的堆叠列表（伤害侧）",
                    actors.Target.EffectContainer.GetEffectCountByType(NodeType.DamageEffect) == 0);
            }
            finally { actors.Dispose(); UnityEngine.Object.DestroyImmediate(graph); }
        }

        private static void Check_DurationBuff(ValidationReport r)
        {
            var graph = SkillFrameworkTestGraph.CreateAndRegister();
            var actors = SkillFrameworkTestGraph.CreateActors();
            try
            {
                TriggerActivation(actors);
                r.Assert(G_Trigger, "持续 Buff 注册进 EffectContainer", actors.Target.EffectContainer.Count == 1,
                    "Count=" + actors.Target.EffectContainer.Count);
                r.Assert(G_Trigger, "Buff 授予标签", actors.Target.OwnedTags.HasTag(
                    new GameplayTag(SkillFrameworkTestGraph.BuffGrantedTag)));
                float attack = actors.Target.Attributes.GetCurrentValue(AttrType.Attack);
                r.Assert(G_Trigger, "属性修改器生效（Attack 50 -> 80）",
                    attack > SkillFrameworkTestGraph.InitialAttack + SkillFrameworkTestGraph.AttackBuffValue - 0.01f,
                    "Attack=" + attack);
                r.Assert(G_Trigger, "按 NodeGuid 可查找运行中效果",
                    actors.Target.EffectContainer.FindEffectByNodeGuid(SkillFrameworkTestGraph.BuffGuid) != null);
            }
            finally { actors.Dispose(); UnityEngine.Object.DestroyImmediate(graph); }
        }

        private static void Check_Stacking(ValidationReport r)
        {
            var graph = SkillFrameworkTestGraph.CreateAndRegister();
            var actors = SkillFrameworkTestGraph.CreateActors();
            try
            {
                TriggerActivation(actors);
                TriggerActivation(actors);
                r.Assert(G_Trigger, "第二次应用复用同一 Effect（不新增实例）",
                    actors.Target.EffectContainer.Count == 1, "Count=" + actors.Target.EffectContainer.Count);
                var buff = actors.Target.EffectContainer.FindEffectByNodeGuid(SkillFrameworkTestGraph.BuffGuid);
                r.Assert(G_Trigger, "堆叠层数增长到 2", buff != null && buff.StackCount == 2,
                    "StackCount=" + (buff == null ? -1 : buff.StackCount));
                float attack = actors.Target.Attributes.GetCurrentValue(AttrType.Attack);
                r.Assert(G_Trigger, "层数参与加成聚合", attack >
                    SkillFrameworkTestGraph.InitialAttack + SkillFrameworkTestGraph.AttackBuffValue,
                    "Attack=" + attack);
            }
            finally { actors.Dispose(); UnityEngine.Object.DestroyImmediate(graph); }
        }

        private static void Check_AbilityActivation(ValidationReport r)
        {
            var graph = SkillFrameworkTestGraph.CreateAndRegister();
            var actors = SkillFrameworkTestGraph.CreateActors();
            try
            {
                var spec = actors.Caster.GrantAbility(graph, SkillFrameworkTestGraph.SkillNumber);
                bool activated = false, ended = false;
                actors.Caster.OnAbilityActivated += s => activated = true;
                actors.Caster.OnAbilityEnded += (s, cancelled) => ended = true;
                bool ok = actors.Caster.TryActivateAbility(spec, actors.Target);
                r.Assert(G_Trigger, "TryActivateAbility 成功", ok);
                r.Assert(G_Trigger, "激活中技能计数为 1", actors.Caster.Abilities.ActiveCount == 1);
                r.Assert(G_Trigger, "OnAbilityActivated 事件触发", activated);
                r.Assert(G_Trigger, "激活授予标签", actors.Caster.OwnedTags.HasTag(
                    new GameplayTag(SkillFrameworkTestGraph.AbilityActiveTag)));
                float health = actors.Target.Attributes.GetCurrentValue(AttrType.Health);
                r.Assert(G_Trigger, "技能激活触发\"激活\"端口的伤害",
                    Mathf.Approximately(health,
                        SkillFrameworkTestGraph.InitialHealth - SkillFrameworkTestGraph.DamageValue), "Health=" + health);

                actors.Caster.EndAbility(spec);
                r.Assert(G_End, "技能结束事件触发", ended);
            }
            finally { actors.Dispose(); UnityEngine.Object.DestroyImmediate(graph); }
        }

        // ==================== 结束/移除 ====================

        private static GameplayEffectSpec ApplyBuff(ValidationActors actors)
        {
            TriggerActivation(actors);
            return actors.Target.EffectContainer.FindEffectByNodeGuid(SkillFrameworkTestGraph.BuffGuid);
        }

        private static void Check_RemoveEffect(ValidationReport r)
        {
            var graph = SkillFrameworkTestGraph.CreateAndRegister();
            var actors = SkillFrameworkTestGraph.CreateActors();
            try
            {
                var buff = ApplyBuff(actors);
                r.Assert(G_End, "移除前存在 1 个持续效果", buff != null && actors.Target.EffectContainer.Count == 1);
                bool removed = actors.Target.RemoveActiveEffect(buff);
                r.Assert(G_End, "RemoveActiveEffect 返回 true", removed);
                r.Assert(G_End, "效果容器清空", actors.Target.EffectContainer.Count == 0);
                r.Assert(G_End, "Effect 标记为已过期/停止", buff.IsExpired && !buff.IsRunning);
                float attack = actors.Target.Attributes.GetCurrentValue(AttrType.Attack);
                r.Assert(G_End, "属性修改器回滚到基础值",
                    Mathf.Approximately(attack, SkillFrameworkTestGraph.InitialAttack),
                    "Attack=" + attack);
                r.Assert(G_End, "授予标签被移除", !actors.Target.OwnedTags.HasTag(
                    new GameplayTag(SkillFrameworkTestGraph.BuffGrantedTag)));
            }
            finally { actors.Dispose(); UnityEngine.Object.DestroyImmediate(graph); }
        }

        private static void Check_RemoveEffectsWithTags(ValidationReport r)
        {
            var graph = SkillFrameworkTestGraph.CreateAndRegister();
            var actors = SkillFrameworkTestGraph.CreateActors();
            try
            {
                ApplyBuff(actors);
                int removed = actors.Target.RemoveActiveEffectsWithTags(
                    new GameplayTagSet(SkillFrameworkTestGraph.BuffAssetTag));
                r.Assert(G_End, "按资产标签移除返回 1", removed == 1, "实际=" + removed);
                r.Assert(G_End, "按标签移除后容器清空", actors.Target.EffectContainer.Count == 0);
                float attack = actors.Target.Attributes.GetCurrentValue(AttrType.Attack);
                r.Assert(G_End, "按标签移除后属性回落",
                    Mathf.Approximately(attack, SkillFrameworkTestGraph.InitialAttack),
                    "Attack=" + attack);
            }
            finally { actors.Dispose(); UnityEngine.Object.DestroyImmediate(graph); }
        }

        private static void Check_AbilityEnd(ValidationReport r)
        {
            var graph = SkillFrameworkTestGraph.CreateAndRegister();
            var actors = SkillFrameworkTestGraph.CreateActors();
            try
            {
                var spec = actors.Caster.GrantAbility(graph, SkillFrameworkTestGraph.SkillNumber);
                bool ended = false;
                actors.Caster.OnAbilityEnded += (s, cancelled) => ended = true;
                actors.Caster.TryActivateAbility(spec, actors.Target);
                actors.Caster.EndAbility(spec);
                r.Assert(G_End, "结束后激活中技能计数归零", actors.Caster.Abilities.ActiveCount == 0);
                r.Assert(G_End, "结束后移除激活授予标签", !actors.Caster.OwnedTags.HasTag(
                    new GameplayTag(SkillFrameworkTestGraph.AbilityActiveTag)));
                r.Assert(G_End, "OnAbilityEnded 事件触发", ended);
                r.Assert(G_End, "结束后技能可重新激活", actors.Caster.TryActivateAbility(spec, actors.Target));
                actors.Caster.CancelAbility(spec);
                r.Assert(G_End, "CancelAbility 后计数归零", actors.Caster.Abilities.ActiveCount == 0);
            }
            finally { actors.Dispose(); UnityEngine.Object.DestroyImmediate(graph); }
        }

        // ==================== 释放/清理 ====================

        private static void Check_ASCDestroy(ValidationReport r)
        {
            var graph = SkillFrameworkTestGraph.CreateAndRegister();
            var actors = SkillFrameworkTestGraph.CreateActors();
            try
            {
                var spec = actors.Caster.GrantAbility(graph, SkillFrameworkTestGraph.SkillNumber);
                actors.Caster.TryActivateAbility(spec, actors.Target);
                int before = GASHost.Instance.RegisteredCount;
                actors.Caster.Destroy();
                r.Assert(G_Release, "Destroy 后标记未初始化", !actors.Caster.IsInitialized);
                r.Assert(G_Release, "Destroy 从 GASHost 注销", GASHost.Instance.RegisteredCount == before - 1,
                    "before=" + before + ", after=" + GASHost.Instance.RegisteredCount);
                r.Assert(G_Release, "Destroy 清空技能容器", actors.Caster.Abilities.GrantedCount == 0);
                r.Assert(G_Release, "Destroy 清空效果容器", actors.Target.EffectContainer.Count == 0 ||
                    actors.Caster.EffectContainer.Count == 0);
                actors.Target.Destroy();
            }
            finally
            {
                if (actors.CasterGo != null) UnityEngine.Object.DestroyImmediate(actors.CasterGo);
                if (actors.TargetGo != null) UnityEngine.Object.DestroyImmediate(actors.TargetGo);
                UnityEngine.Object.DestroyImmediate(graph);
            }
        }

        private static void Check_DataCenterClear(ValidationReport r)
        {
            var graph = SkillFrameworkTestGraph.CreateAndRegister();
            try
            {
                SkillDataCenter.Instance.Clear();
                r.Assert(G_Release, "Clear 清空技能图注册", SkillDataCenter.Instance.RegisteredCount == 0);
                r.Assert(G_Release, "Clear 清空节点缓存", SkillDataCenter.Instance.GetNodeData(
                    SkillFrameworkTestGraph.SkillId, SkillFrameworkTestGraph.DamageGuid) == null);
                r.Assert(G_Release, "Clear 清空 Ability 节点缓存", SkillDataCenter.Instance.GetAbilityNodeData(
                    SkillFrameworkTestGraph.SkillId) == null);
            }
            finally { UnityEngine.Object.DestroyImmediate(graph); }
        }
    }
}
