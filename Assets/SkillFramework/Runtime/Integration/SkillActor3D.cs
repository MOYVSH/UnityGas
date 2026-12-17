using System;
using SkillEditor.Data;
using UnityEngine;

namespace SkillEditor.Runtime
{
    [DisallowMultipleComponent]
    public sealed class SkillActor3D : MonoBehaviour, IAbilitySystemProvider
    {
        [Serializable] public struct InitialAttribute { public AttrType type; public float value; }
        public Animator model;
        public GameObject modelPrefab;
        public SkillGraphData[] skills = Array.Empty<SkillGraphData>();
        public InitialAttribute[] attributes = Array.Empty<InitialAttribute>();
        public AbilitySystemComponent AbilitySystem { get; private set; }
        public event Action<string> AnimationEvent;
        internal void Emit(string key) => AnimationEvent?.Invoke(key);
        internal SkillAnimation3DPlayer ActivePlayer;

        private void Awake()
        {
            if (!model && modelPrefab)
                model = Instantiate(modelPrefab, transform, false).GetComponentInChildren<Animator>();
            if (!model) model = GetComponentInChildren<Animator>();
            AbilitySystem = new AbilitySystemComponent(gameObject);
            foreach (var a in attributes) AbilitySystem.Attributes.AddAttribute(a.type, a.value);
            foreach (var skill in skills) if (skill) AbilitySystem.GrantAbility(skill);
        }

        private void OnDestroy()
        {
            ActivePlayer?.Dispose();
            AbilitySystem?.Destroy();
        }
    }
}
