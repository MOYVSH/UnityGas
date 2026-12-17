using System.Collections.Generic;
using SkillEditor.Data;
using SkillEditor.Runtime;
using UnityEngine;

namespace SkillFramework.Demo
{

public class Unit : MonoBehaviour, IAbilitySystemProvider
{
    public AbilitySystemComponent ownerASC;

    /// <summary>框架桥接接口：供投射物/放置物/目标搜索解析 ASC</summary>
    public AbilitySystemComponent AbilitySystem => ownerASC;

    [Header("单位配置")]
    public int id;

    protected virtual void Awake()
    {
        ownerASC = new AbilitySystemComponent(this.gameObject);

        UnitManager.Instance.Register(this);

        InitFromTable();
    }

    protected virtual void OnDestroy()
    {
        UnitManager.Instance.Unregister(this);
    }

    private void InitFromTable()
    {
        var data = LubanManager.Instance.Tables.TbUnit.GetOrDefault(id);
        if (data == null)
        {
            Debug.LogWarning($"[Unit] TbUnit中找不到ID: {id}");
            return;
        }

        InitAttributes(data.InitialAttribute);
        GrantSkills(data.ActiveSkill);
        GrantSkills(data.PassiveSkill);
    }

    private void InitAttributes((int, int)[] attributes)
    {
        if (attributes == null) return;

        foreach (var (typeId, value) in attributes)
        {
            var attrType = (AttrType)typeId;
            if (!ownerASC.Attributes.HasAttribute(attrType))
                ownerASC.Attributes.AddAttribute(attrType, value);
        }
    }

    private void GrantSkills(int[] skillIds)
    {
        if (skillIds == null) return;

        var tbSkill = LubanManager.Instance.Tables.TbSkill;
        foreach (var skillId in skillIds)
        {
            var skillData = tbSkill.GetOrDefault(skillId);
            if (skillData == null)
            {
                Debug.LogWarning($"[Unit] 技能表中找不到ID: {skillId}");
                continue;
            }

            var graphData = Resources.Load<SkillGraphData>(skillData.SkillGraphDataPath);
            if (graphData == null)
            {
                Debug.LogWarning($"[Unit] 无法加载SkillGraphData: {skillData.SkillGraphDataPath}");
                continue;
            }

            ownerASC.GrantAbility(graphData, skillId);
        }
    }
}
}
