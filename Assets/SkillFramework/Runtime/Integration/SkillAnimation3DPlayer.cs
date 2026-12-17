using System;
using System.Collections.Generic;
using System.Linq;
using SkillEditor.Data;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace SkillEditor.Runtime
{
    // One owner advances the graph. The editor replays the same steps when seeking backwards.
    public sealed class SkillAnimation3DPlayer : IDisposable
    {
        readonly Animation3DNodeData node;
        readonly SkillAnimation3D data;
        readonly Animator animator;
        readonly Collider[] targets;
        readonly (int frame, SkillAnimation3D.Marker marker)[] markers;
        readonly List<GameObject> effects = new();
        readonly List<ParticleSystem> particles = new();
        readonly bool oldEvents, oldRootMotion;
        readonly AnimatorCullingMode oldCulling;
        PlayableGraph graph;
        AnimationClipPlayable main, lead;
        AnimationMixerPlayable mixer;
        int next;
        bool disposed;
        public int Frame { get; private set; } = -1;
        public bool IsValid => graph.IsValid() && animator;
        public event Action<SkillAnimation3D.Marker, bool> MarkerReached;
        internal event Action<float> Sampled;

        public SkillAnimation3DPlayer(SkillAnimation3D data, Animator animator, Collider[] targets)
            : this(new Animation3DNodeData { animation = data }, animator, targets) {}

        public SkillAnimation3DPlayer(Animation3DNodeData node, Animator animator, Collider[] targets)
        {
            string issue = node.ValidateFor(animator);
            if (issue != null) throw new ArgumentException(issue);
            this.node = node;
            data = node.animation;
            this.animator = animator;
            this.targets = targets ?? Array.Empty<Collider>();
            var scheduled = new List<(int frame, SkillAnimation3D.Marker marker)>();
            foreach (var m in data?.markers ?? Array.Empty<SkillAnimation3D.Marker>())
            {
                if (string.IsNullOrEmpty(m.clipEvent)) scheduled.Add((m.frame, m));
                else foreach (var e in node.Clip.events)
                    if (e.functionName == m.clipEvent) scheduled.Add((SkillConstants.SecondsToFrames(e.time), m));
            }
            markers = scheduled.OrderBy(m => m.frame).ToArray();
            oldEvents = animator.fireEvents;
            oldRootMotion = animator.applyRootMotion;
            oldCulling = animator.cullingMode;
            try
            {
                animator.fireEvents = false;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                graph = PlayableGraph.Create("Skill Animation 3D");
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                mixer = AnimationMixerPlayable.Create(graph, 2);
                main = AnimationClipPlayable.Create(graph, node.Clip);
                graph.Connect(main, 0, mixer, 0);
                if (data && data.leadIn)
                {
                    lead = AnimationClipPlayable.Create(graph, data.leadIn);
                    graph.Connect(lead, 0, mixer, 1);
                }
                AnimationPlayableOutput.Create(graph, "Model", animator).SetSourcePlayable(mixer);
                graph.Play();
            }
            catch { Dispose(); throw; }
        }

        public void AdvanceTo(int frame)
        {
            int end = Mathf.Clamp(frame, 0, node.LastFrame);
            while (Frame < end && IsValid)
            {
                Frame++;
                float time = SkillConstants.FramesToSeconds(Frame);
                float weight = lead.IsValid() && data.blendFrames > 0
                    ? Mathf.Clamp01((float)Frame / data.blendFrames) : 1;
                main.SetTime(Math.Min(time, node.Clip.length));
                if (lead.IsValid()) lead.SetTime(Math.Min(time, data.leadIn.length));
                mixer.SetInputWeight(0, weight);
                mixer.SetInputWeight(1, 1 - weight);
                graph.Evaluate(0);
                if (Frame > 0)
                    foreach (var ps in particles)
                        if (ps) ps.Simulate(1f / SkillConstants.DEFAULT_FPS, false, false, false);
                while (IsValid && next < markers.Length && markers[next].frame == Frame)
                    Fire(markers[next++].marker);
                if (IsValid) Sampled?.Invoke(time);
            }
        }

        void Fire(SkillAnimation3D.Marker marker)
        {
            var bone = string.IsNullOrEmpty(marker.bonePath) ? animator.transform : animator.transform.Find(marker.bonePath);
            if (!bone) return;
            Vector3 center = bone.TransformPoint(marker.localOffset);
            Quaternion rotation = bone.rotation * Quaternion.Euler(marker.localEuler);
            Spawn(marker.effect, bone, center, rotation);
            bool hit = false;
            if (marker.checkHit)
                foreach (var col in targets)
                {
                    if (!col || !col.enabled || !col.gameObject.activeInHierarchy ||
                        !(col is BoxCollider || col is SphereCollider || col is CapsuleCollider ||
                          col is MeshCollider mesh && mesh.convex)) continue;
                    var point = Physics.ClosestPoint(center, col, col.transform.position, col.transform.rotation);
                    if ((point - center).sqrMagnitude > marker.hitRadius * marker.hitRadius) continue;
                    Spawn(marker.hitEffect, col.transform, point, rotation);
                    hit = true;
                    break;
                }
            MarkerReached?.Invoke(marker, hit);
        }

        void Spawn(GameObject prefab, Transform parent, Vector3 point, Quaternion rotation)
        {
            if (!prefab) return;
            var fx = UnityEngine.Object.Instantiate(prefab, point, rotation, parent);
            effects.Add(fx);
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>())
            {
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.useAutoRandomSeed = false;
                ps.randomSeed = (uint)(1 + particles.Count);
                ps.Simulate(0, false, true, false);
                particles.Add(ps);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (graph.IsValid()) graph.Destroy();
            if (animator)
            {
                animator.fireEvents = oldEvents;
                animator.applyRootMotion = oldRootMotion;
                animator.cullingMode = oldCulling;
            }
            foreach (var fx in effects)
                if (fx)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(fx);
                    else UnityEngine.Object.DestroyImmediate(fx);
                }
            effects.Clear();
            particles.Clear();
        }
    }
}
