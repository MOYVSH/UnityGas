using System;
using System.Linq;
using SkillEditor.Data;
using SkillEditor.Runtime;
using UnityEditor;
using UnityEngine;

namespace SkillEditor.Editor
{
    public sealed class SkillAnimation3DPreview : EditorWindow
    {
        Animation3DNodeData node;
        SkillGraphData skill;
        readonly SpatialPreviewPlayback preview = new();
        float speed = 1;
        string status;
        SkillActor3D liveCaster, liveTarget;

        [MenuItem("Window/Skill Editor/3D Animation Preview")]
        public static void ShowPreview() => Open(null);

        public static void Open(SkillAnimation3D animation)
            => OpenNode(new Animation3DNodeData { animation = animation });

        internal static void OpenNode(Animation3DNodeData node)
        {
            var w = GetWindow<SkillAnimation3DPreview>("3D 技能预览");
            w.skill = null;
            w.node = node;
            w.ResetPreview();
        }

        public void LoadSkill(SkillGraphData graph)
        {
            skill = graph;
            var root = graph?.nodes.OfType<AbilityNodeData>().FirstOrDefault();
            var link = root == null ? null : graph.connections.FirstOrDefault(c =>
                c.outputNodeGuid == root.guid && c.outputPortName == "动画");
            node = graph?.nodes.OfType<Animation3DNodeData>()
                .FirstOrDefault(n => n.guid == link?.inputNodeGuid);
            ResetPreview();
        }

        void OnEnable() => preview.Changed += Repaint;
        void OnDisable() { preview.Changed -= Repaint; preview.Dispose(); }
        void ResetPreview() { status = null; preview.Load(node); Repaint(); }
        public void Seek(int frame) => preview.Seek(frame);
        public void Play(float multiplier) => preview.Play(multiplier);
        public void Pause() => preview.Pause();

        void OnGUI()
        {
            EditorGUI.BeginChangeCheck();
            var graph = (SkillGraphData)EditorGUILayout.ObjectField("技能图", skill, typeof(SkillGraphData), false);
            if (EditorGUI.EndChangeCheck()) LoadSkill(graph);
            EditorGUI.BeginChangeCheck();
            var config = (SkillAnimation3D)EditorGUILayout.ObjectField("动画配置", node?.animation, typeof(SkillAnimation3D), false);
            if (EditorGUI.EndChangeCheck()) { skill = null; node = new Animation3DNodeData {animation = config}; ResetPreview(); }
            if (GUILayout.Button("重新加载配置")) ResetPreview();
            if (EditorApplication.isPlaying && skill)
            {
                liveCaster = (SkillActor3D)EditorGUILayout.ObjectField("场景施法者", liveCaster, typeof(SkillActor3D), true);
                liveTarget = (SkillActor3D)EditorGUILayout.ObjectField("场景主目标", liveTarget, typeof(SkillActor3D), true);
                if (liveCaster && GUILayout.Button("在 Game 视图施放完整技能"))
                {
                    var asc = liveCaster.AbilitySystem;
                    var spec = asc?.Abilities.FindAbilityByGraphData(skill);
                    status = spec != null && asc.TryActivateAbility(spec, liveTarget?.AbilitySystem)
                        ? "已在场景施放" : "未施放：检查技能授予、模型绑定、消耗、冷却及标签";
                }
            }
            EditorGUILayout.HelpBox(status ?? preview.Status ?? "请选择技能", MessageType.Info);
            if (!preview.Ready) return;
            speed = EditorGUILayout.Slider("倍速", speed, 0.1f, 4);
            preview.Speed = speed;
            if (GUILayout.Button(preview.Playing ? "暂停" : "播放"))
            {
                if (preview.Playing) Pause(); else Play(speed);
            }
            EditorGUI.BeginChangeCheck();
            int frame = EditorGUILayout.IntSlider("帧", preview.Frame, 0, node.LastFrame);
            if (EditorGUI.EndChangeCheck()) Seek(frame);
            preview.Draw(GUILayoutUtility.GetRect(32, 32, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)));
        }
    }

    internal sealed class SpatialPreviewPlayback : IDisposable
    {
        Animation3DNodeData node;
        PreviewRenderUtility scene;
        SkillAnimation3DPlayer player;
        double clock, previous;
        Texture image;
        int drawnFrame = -1;
        Vector2 drawnSize;
        public event Action Changed;
        public string Status { get; private set; }
        public bool Playing { get; private set; }
        public bool Ready => player != null;
        public int Frame => player?.Frame ?? 0;
        public float Speed { get; set; } = 1;
        public bool Loop { get; set; }

        public void Dispose()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
            Pause();
            player?.Dispose();
            player = null;
            scene?.Cleanup();
            scene = null;
            node = null;
            image = null;
            drawnFrame = -1;
        }

        public void Load(Animation3DNodeData source)
        {
            Dispose();
            node = source;
            clock = 0;
            Status = "请选择模型和动画 Clip";
            if (node == null || !node.Model || !node.Clip) return;
            var profile = node.animation;
            try
            {
                scene = new PreviewRenderUtility();
                AssemblyReloadEvents.beforeAssemblyReload += Dispose;
                var model = scene.InstantiatePrefabInScene(node.Model);
                model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var animator = model.GetComponentInChildren<Animator>();
                GameObject target = null;
                if (profile && profile.previewTarget)
                {
                    target = scene.InstantiatePrefabInScene(profile.previewTarget);
                    target.transform.position = profile.targetOffset;
                }
                player = new SkillAnimation3DPlayer(node, animator, target ? target.GetComponentsInChildren<Collider>() : null);
                Status = "技能触发";
                player.MarkerReached += (m, hit) => Status = $"帧 {player.Frame}  {m.eventName}" +
                    (m.checkHit ? (hit ? "  命中" : "  未命中") : "");
                player.AdvanceTo(0);
                var bounds = new Bounds(model.transform.position, Vector3.one * 0.1f);
                foreach (var r in model.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
                if (target)
                {
                    bounds.Encapsulate(target.transform.position);
                    foreach (var r in target.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
                }
                float distance = Mathf.Max(bounds.extents.magnitude, 0.1f) * 3.5f;
                var camera = scene.camera;
                camera.transform.position = bounds.center + new Vector3(1, 0.5f, 1).normalized * distance;
                camera.transform.LookAt(bounds.center);
                camera.nearClipPlane = distance * 0.01f;
                camera.farClipPlane = distance * 10;
                camera.fieldOfView = 40;
                scene.lights[0].intensity = 1.2f;
                scene.lights[0].transform.rotation = Quaternion.Euler(35, 45, 0);
                scene.ambientColor = Color.gray;
            }
            catch (Exception e) { Dispose(); Status = e.Message; }
            Changed?.Invoke();
        }

        public void Seek(int frame)
        {
            Pause();
            if (player == null) return;
            frame = Mathf.Clamp(frame, 0, node.LastFrame);
            if (frame < player.Frame) Load(node);
            player?.AdvanceTo(frame);
            clock = SkillConstants.FramesToSeconds(frame);
            Changed?.Invoke();
        }

        public void Play(float multiplier)
        {
            if (player == null) return;
            if (player.Frame == node.LastFrame) Seek(0);
            if (!Ready) return;
            Speed = Mathf.Clamp(multiplier, 0.1f, 4);
            previous = EditorApplication.timeSinceStartup;
            if (!Playing) EditorApplication.update += Tick;
            Playing = true;
            Changed?.Invoke();
        }

        public void Pause()
        {
            EditorApplication.update -= Tick;
            Playing = false;
        }

        void Tick()
        {
            if (Loop && Frame == node.LastFrame)
            {
                Seek(0);
                Play(Speed);
                return;
            }
            double now = EditorApplication.timeSinceStartup;
            clock += (now - previous) * Speed;
            previous = now;
            int before = Frame;
            player.AdvanceTo((int)(clock * SkillConstants.DEFAULT_FPS + 0.0001));
            if (player.Frame >= node.LastFrame && !Loop) Pause();
            if (Frame != before || !Playing) Changed?.Invoke();
        }

        public void Draw(Rect rect)
        {
            if (!Ready || Event.current.type != EventType.Repaint || rect.width < 1 || rect.height < 1) return;
            if (!image || Frame != drawnFrame || rect.size != drawnSize)
            {
                scene.BeginPreview(rect, GUIStyle.none);
                try { scene.Render(true); } finally { image = scene.EndPreview(); }
                drawnFrame = Frame;
                drawnSize = rect.size;
            }
            if (image) GUI.DrawTexture(rect, image, ScaleMode.StretchToFill, false);
        }
    }
}
