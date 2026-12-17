using System.Collections.Generic;
using SkillEditor.Data;
using SkillEditor.Runtime;
using UnityEngine;

namespace SkillFramework.Tests.Runtime
{
    /// <summary>
    /// 运行时验证场景入口（挂在 SkillFrameworkValidation.unity 的 [SkillFramework Validation] 物体上）。
    /// 进入 Play 即按「配置加载 → 初始化 → 效果触发 → 结束/移除 → 释放」跑一遍并输出结果，
    /// 不依赖 Editor 程序集，因此在 Player 构建中同样可运行。
    /// </summary>
    public class SkillFrameworkRuntimeHarness : MonoBehaviour
    {
        [SerializeField] private bool runOnStart = true;

        private int _passed;
        private int _failed;
        private string _summary = "尚未运行";
        private readonly List<string> _lines = new List<string>();

        private void Start()
        {
            if (runOnStart) Run();
        }

        private void OnGUI()
        {
            // 走 IMGUI 事件而非 UnityEngine.Input：不受 Player Settings 的
            // Active Input Handling（旧 Input Manager / 新 Input System / Both）影响。
            var e = Event.current;
            if (e != null && e.type == EventType.KeyDown && e.keyCode == KeyCode.Space)
            {
                e.Use();
                Run();
            }

            GUILayout.BeginArea(new Rect(20, 20, 620, 420), GUI.skin.box);
            GUILayout.Label("SkillFramework 运行时验证  (Space 或点击下方按钮重新运行)");
            GUILayout.Label(_summary);
            if (GUILayout.Button("重新运行", GUILayout.Width(120))) Run();
            foreach (var line in _lines) GUILayout.Label(line);
            GUILayout.EndArea();
        }

        private void Check(string name, bool ok, string detail = "")
        {
            if (ok) _passed++; else _failed++;
            string line = (ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : "  -> " + detail);
            _lines.Add(line);
            if (ok) Debug.Log("[SkillFramework Demo] " + line);
            else Debug.LogError("[SkillFramework Demo] " + line);
        }

        public void Run()
        {
            _passed = 0;
            _failed = 0;
            _lines.Clear();
            SkillDataCenter.Instance.Clear();

            var graph = ScriptableObject.CreateInstance<SkillGraphData>();
            var casterGo = new GameObject("[Demo] Caster");
            var targetGo = new GameObject("[Demo] Target");
            AbilitySystemComponent caster = null, target = null;

            try
            {
                // ---------- 配置加载 ----------
                var realGraphs = Resources.LoadAll<SkillGraphData>("ScriptObject/SkillAsset");
                Check("Resources 加载已迁移技能图资产", realGraphs != null && realGraphs.Length > 0,
                    "数量=" + (realGraphs == null ? 0 : realGraphs.Length));
                var tables = SkillFramework.Demo.LubanManager.Instance.Tables;
                Check("Luban 配置表加载", tables != null && tables.TbSkill.DataList.Count > 0,
                    "技能行数=" + (tables == null ? -1 : tables.TbSkill.DataList.Count));

                // ---------- 初始化 ----------
                caster = new AbilitySystemComponent(casterGo);
                target = new AbilitySystemComponent(targetGo);
                caster.Attributes.AddAttribute(AttrType.Health, 100f);
                target.Attributes.AddAttribute(AttrType.Health, 100f);
                target.Attributes.AddAttribute(AttrType.Attack, 50f);
                Check("ASC 初始化并注册 GASHost", caster.IsInitialized && GASHost.Instance.RegisteredCount >= 2);

                // 构造内存测试图：Ability -> "激活" -> 伤害 + Buff
                graph.name = "RuntimeValidationSkill";
                const string a = "a", d = "d", b = "b";
                graph.nodes = new List<NodeData>
                {
                    new AbilityNodeData { guid = a, nodeType = NodeType.Ability, skillId = 99002 },
                    new DamageEffectNodeData
                    {
                        guid = d, nodeType = NodeType.DamageEffect, targetType = TargetType.MainTarget,
                        durationType = EffectDurationType.Instant, damageType = DamageType.True,
                        damageSourceType = ModifierMagnitudeSourceType.FixedValue, damageFixedValue = 25f
                    },
                    new BuffEffectNodeData
                    {
                        guid = b, nodeType = NodeType.BuffEffect, targetType = TargetType.MainTarget,
                        durationType = EffectDurationType.Duration, duration = "10",
                        grantedTags = new GameplayTagSet("Validation.Runtime.Buff"),
                        attributeModifiers = new List<AttributeModifierData>
                        {
                            new AttributeModifierData
                            {
                                attrType = AttrType.Attack, operation = ModifierOperation.Add,
                                magnitudeSourceType = ModifierMagnitudeSourceType.FixedValue, fixedValue = 30f
                            }
                        }
                    }
                };
                graph.connections = new List<ConnectionData>
                {
                    new ConnectionData { outputNodeGuid = a, outputPortName = "激活", inputNodeGuid = d },
                    new ConnectionData { outputNodeGuid = a, outputPortName = "激活", inputNodeGuid = b }
                };
                var spec = caster.GrantAbility(graph, 99002);
                Check("技能配置注册与授予", spec != null && caster.Abilities.GrantedCount == 1);

                // ---------- 效果触发 ----------
                bool activated = caster.TryActivateAbility(spec, target);
                float health = target.Attributes.GetCurrentValue(AttrType.Health);
                float attack = target.Attributes.GetCurrentValue(AttrType.Attack);
                Check("技能激活", activated);
                Check("激活端口触发瞬时伤害", Mathf.Approximately(health, 75f), "Health=" + health);
                Check("持续效果写入 EffectContainer", target.EffectContainer.Count == 1);
                Check("属性修改器生效", attack > 80f - 0.01f, "Attack=" + attack);
                Check("效果授予标签", target.OwnedTags.HasTag(new GameplayTag("Validation.Runtime.Buff")));

                // ---------- 结束/移除 ----------
                var buff = target.EffectContainer.FindEffectByNodeGuid(b);
                caster.EndAbility(spec);
                Check("技能结束", caster.Abilities.ActiveCount == 0);
                if (buff != null)
                {
                    target.RemoveActiveEffect(buff);
                    Check("移除效果后属性回落",
                        Mathf.Approximately(target.Attributes.GetCurrentValue(AttrType.Attack), 50f));
                    Check("移除效果后容器清空", target.EffectContainer.Count == 0);
                }
                else Check("按 NodeGuid 找到持续效果", false);

                // ---------- 释放 ----------
                caster.Destroy();
                target.Destroy();
                Check("ASC 释放", !caster.IsInitialized && !target.IsInitialized);
            }
            catch (System.Exception ex)
            {
                Check("运行期无异常", false, ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (caster != null && caster.IsInitialized) caster.Destroy();
                if (target != null && target.IsInitialized) target.Destroy();
                if (casterGo != null) Destroy(casterGo);
                if (targetGo != null) Destroy(targetGo);
                Destroy(graph);
                SkillDataCenter.Instance.Clear();
            }

            _summary = string.Format("结果: {0} 通过 / {1} 失败", _passed, _failed);
            Debug.Log("[SkillFramework Demo] ===== " + _summary + " =====");
        }
    }
}
