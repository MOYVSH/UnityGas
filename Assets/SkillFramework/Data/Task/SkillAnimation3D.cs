using System;
using UnityEngine;

namespace SkillEditor.Data
{
    [Serializable]
    public sealed class Animation3DNodeData : NodeData
    {
        public SkillAnimation3D animation;
        public GameObject modelOverride;
        public AnimationClip clipOverride;
        public GameObject Model => modelOverride ? modelOverride : animation ? animation.previewModel : null;
        public AnimationClip Clip => clipOverride ? clipOverride : animation ? animation.clip : null;
        public int LastFrame => Clip ? Mathf.CeilToInt(Clip.length * SkillConstants.DEFAULT_FPS) : 0;
        public string ValidateFor(Animator animator) => SkillAnimation3D.Validate(animator, Clip,
            animation ? animation.leadIn : null, animation ? animation.markers : null, LastFrame);
        public System.Collections.Generic.List<TimeEffectData> timeEffects = new();
        public System.Collections.Generic.List<TimeCueData> timeCues = new();
    }

    [CreateAssetMenu(menuName = "SkillEditor/3D Animation", fileName = "SkillAnimation3D")]
    public sealed class SkillAnimation3D : ScriptableObject
    {
        public GameObject previewModel, previewTarget;
        public Vector3 targetOffset = Vector3.forward;
        public AnimationClip clip, leadIn;
        [Min(0)] public int blendFrames = 3;
        public Marker[] markers = Array.Empty<Marker>();
        public int LastFrame => clip ? Mathf.CeilToInt(clip.length * SkillConstants.DEFAULT_FPS) : 0;

        [Serializable]
        public sealed class Marker
        {
            [Min(0)] public int frame;
            [Tooltip("Optional AnimationEvent.functionName from the main clip; overrides Frame.")]
            public string clipEvent;
            public string eventName;
            [Tooltip("Path relative to Animator. Empty = Animator root.")]
            public string bonePath;
            public Vector3 localOffset, localEuler;
            public GameObject effect;
            public bool checkHit;
            [Min(0)] public float hitRadius = 0.25f;
            public GameObject hitEffect;
        }

        public string ValidateFor(Animator animator) => Validate(animator, clip, leadIn, markers, LastFrame);

        internal static string Validate(Animator animator, AnimationClip clip, AnimationClip leadIn, Marker[] markers, int lastFrame)
        {
            if (!animator || !animator.isActiveAndEnabled) return "需要启用的 Animator";
            if (!clip || clip.length <= 0 || clip.legacy || (leadIn && leadIn.legacy))
                return "需要非 Legacy 的有效 AnimationClip";
            if ((clip.humanMotion || (leadIn && leadIn.humanMotion)) &&
                (!animator.avatar || !animator.avatar.isValid || !animator.avatar.isHuman))
                return "Humanoid 动画需要匹配的有效 Avatar";
            foreach (var m in markers ?? Array.Empty<Marker>())
            {
                if (m == null) return "事件为空";
                if (string.IsNullOrEmpty(m.clipEvent))
                {
                    if (m.frame < 0 || m.frame > lastFrame) return "事件不在技能帧范围内";
                }
                else if (!Array.Exists(clip.events, e => e.functionName == m.clipEvent))
                    return "Clip 中没有动画事件: " + m.clipEvent;
                if (!string.IsNullOrEmpty(m.bonePath) && !animator.transform.Find(m.bonePath))
                    return "缺少骨骼挂点: " + m.bonePath;
            }
            return null;
        }
    }
}
