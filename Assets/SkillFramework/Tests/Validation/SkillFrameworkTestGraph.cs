using System.Collections.Generic;
using SkillEditor.Data;
using UnityEngine;

namespace SkillFramework.Validation
{
    /// <summary>
    /// 内存构造的技能图测试数据（不落盘、不污染项目资产）。
    /// 覆盖框架真实能力：Ability 根节点 → "激活" 端口 → 瞬时伤害 + 持续 Buff（属性修改器/授予标签/堆叠）。
    /// </summary>
    public static class SkillFrameworkTestGraph
    {
        public const string SkillId = "FrameworkValidationSkill";
        public const int SkillNumber = 99001;
        public const string ActivationPort = "激活";

        public const string AbilityGuid = "00000000-0000-0000-0000-000000000001";
        public const string DamageGuid = "00000000-0000-0000-0000-000000000002";
        public const string BuffGuid = "00000000-0000-0000-0000-000000000003";

        public const string AbilityActiveTag = "Validation.Ability.Active";
        public const string BuffAssetTag = "Validation.Buff.Asset";
        public const string BuffGrantedTag = "Validation.Buff.Active";

        public const float DamageValue = 25f;
        public const float AttackBuffValue = 30f;
        public const float InitialHealth = 100f;
        public const float InitialAttack = 50f;

        /// <summary>创建一张完整的测试技能图，并注册到 SkillDataCenter。</summary>
        public static SkillGraphData CreateAndRegister()
        {
            var graph = ScriptableObject.CreateInstance<SkillGraphData>();
            graph.name = SkillId;

            var ability = new AbilityNodeData
            {
                guid = AbilityGuid,
                nodeType = NodeType.Ability,
                skillId = SkillNumber,
                activationOwnedTags = new GameplayTagSet(AbilityActiveTag)
            };

            var damage = new DamageEffectNodeData
            {
                guid = DamageGuid,
                nodeType = NodeType.DamageEffect,
                targetType = TargetType.MainTarget,
                durationType = EffectDurationType.Instant,
                damageType = DamageType.True,       // 忽略防御减免，结果可确定性断言
                damageSourceType = ModifierMagnitudeSourceType.FixedValue,
                damageFixedValue = DamageValue
            };

            var buff = new BuffEffectNodeData
            {
                guid = BuffGuid,
                nodeType = NodeType.BuffEffect,
                targetType = TargetType.MainTarget,
                durationType = EffectDurationType.Duration,
                duration = "10",
                assetTags = new GameplayTagSet(BuffAssetTag),
                grantedTags = new GameplayTagSet(BuffGrantedTag),
                stackType = StackType.AggregateBySource,
                stackLimit = 5,
                cancelOnAbilityEnd = false,
                attributeModifiers = new List<AttributeModifierData>
                {
                    new AttributeModifierData
                    {
                        attrType = AttrType.Attack,
                        operation = ModifierOperation.Add,
                        magnitudeSourceType = ModifierMagnitudeSourceType.FixedValue,
                        fixedValue = AttackBuffValue
                    }
                }
            };

            graph.nodes = new List<NodeData> { ability, damage, buff };
            graph.connections = new List<ConnectionData>
            {
                Connect(AbilityGuid, ActivationPort, DamageGuid),
                Connect(AbilityGuid, ActivationPort, BuffGuid)
            };

            SkillEditor.Runtime.SkillDataCenter.Instance.RegisterSkillGraph(graph);
            return graph;
        }

        private static ConnectionData Connect(string from, string port, string to)
        {
            return new ConnectionData
            {
                outputNodeGuid = from,
                outputPortName = port,
                inputNodeGuid = to,
                inputPortName = "输入"
            };
        }

        /// <summary>创建一套最小战斗环境（施法者 + 目标），属性已初始化。</summary>
        public static ValidationActors CreateActors()
        {
            var casterGo = new GameObject("[Validation] Caster");
            var targetGo = new GameObject("[Validation] Target");

            var caster = new SkillEditor.Runtime.AbilitySystemComponent(casterGo);
            var target = new SkillEditor.Runtime.AbilitySystemComponent(targetGo);

            caster.Attributes.AddAttribute(AttrType.Health, InitialHealth);
            caster.Attributes.AddAttribute(AttrType.Attack, InitialAttack);
            target.Attributes.AddAttribute(AttrType.Health, InitialHealth);
            target.Attributes.AddAttribute(AttrType.Attack, InitialAttack);
            target.Attributes.AddAttribute(AttrType.Defense, 0f);

            return new ValidationActors(caster, target, casterGo, targetGo);
        }
    }

    /// <summary>测试用战斗单位集合，负责统一释放。</summary>
    public sealed class ValidationActors
    {
        public SkillEditor.Runtime.AbilitySystemComponent Caster { get; }
        public SkillEditor.Runtime.AbilitySystemComponent Target { get; }
        public GameObject CasterGo { get; }
        public GameObject TargetGo { get; }

        public ValidationActors(SkillEditor.Runtime.AbilitySystemComponent caster,
            SkillEditor.Runtime.AbilitySystemComponent target, GameObject casterGo, GameObject targetGo)
        {
            Caster = caster;
            Target = target;
            CasterGo = casterGo;
            TargetGo = targetGo;
        }

        public void Dispose()
        {
            Caster?.Destroy();
            Target?.Destroy();
            if (CasterGo != null) Object.DestroyImmediate(CasterGo);
            if (TargetGo != null) Object.DestroyImmediate(TargetGo);
        }
    }
}
