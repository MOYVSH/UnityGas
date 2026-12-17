using UnityEngine;

namespace SkillEditor.Runtime
{
    /// <summary>
    /// 框架与游戏侧实体的桥接契约。
    ///
    /// 原仓库的 Runtime 与 Demo 同处 Assembly-CSharp，Runtime 直接用 GetComponent&lt;Unit&gt;()
    /// 取 ASC，形成「框架反向依赖示例工程」的隐式耦合。拆分为独立程序集后该依赖无法成立，
    /// 因此这里把耦合点收敛成接口：游戏侧实体实现接口，框架只依赖接口。
    /// </summary>
    public interface IAbilitySystemProvider
    {
        /// <summary>该实体持有的能力系统组件</summary>
        AbilitySystemComponent AbilitySystem { get; }
    }

    /// <summary>
    /// 动画播放契约。框架在技能播放/停止动画时通过它调用游戏侧的动画组件，
    /// 避免依赖具体 Demo 类型（如 AnimationComponent / Spine SkeletonAnimation）。
    /// </summary>
    public interface IAbilityAnimationPlayer
    {
        void PlayAnimation(string animationName, bool loop);
    }

    /// <summary>
    /// 从碰撞体/GameObject 解析 ASC 的统一入口。
    /// 先查自身，再查父级；与原有 GetComponent&lt;Unit&gt;() 行为一致。
    /// </summary>
    public static class AbilitySystemProviderResolver
    {
        public static AbilitySystemComponent Resolve(Component component)
        {
            if (component == null) return null;

            var provider = component.GetComponent<IAbilitySystemProvider>();
            if (provider != null) return provider.AbilitySystem;

            provider = component.GetComponentInParent<IAbilitySystemProvider>();
            return provider?.AbilitySystem;
        }
    }
}
