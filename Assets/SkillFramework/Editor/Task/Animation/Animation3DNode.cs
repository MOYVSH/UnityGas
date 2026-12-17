using SkillEditor.Data;
using System.Linq;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace SkillEditor.Editor
{
    public sealed class Animation3DNode : SkillNodeBase<Animation3DNodeData>
    {
        ObjectField model, clip;
        TimelineView timeline;
        AnimationNodeData tracks;
        SpatialPreviewPlayback preview;
        Foldout previewFold;
        IMGUIContainer canvas;
        Label info;
        Button play;
        Toggle repeat;
        public Animation3DNode(Vector2 position) : base(NodeType.Animation3D, position) {}
        protected override string GetNodeTitle() => "动画 (3D)";
        protected override float GetNodeWidth() => 1020;

        protected override void CreateContent()
        {
            preview = new SpatialPreviewPlayback();
            model = Field("角色模型", typeof(GameObject));
            model.RegisterValueChangedCallback(e => { TypedData.modelOverride = e.newValue as GameObject; Changed(); });
            clip = Field("动画 Clip", typeof(AnimationClip));
            clip.RegisterValueChangedCallback(e => { TypedData.clipOverride = e.newValue as AnimationClip; Changed(); });
            extensionContainer.Add(new Button(ChooseClip) { text = "从模型选择动画" });

            previewFold = new Foldout { text = "节点内预览", value = false };
            extensionContainer.Add(previewFold);
            play = new Button(() =>
            {
                if (preview.Playing) preview.Pause(); else preview.Play(preview.Speed);
                UpdatePlaybackUI();
            }) { text = "播放" };
            previewFold.Add(play);
            repeat = new Toggle("循环预览");
            repeat.RegisterValueChangedCallback(e => preview.Loop = e.newValue);
            previewFold.Add(repeat);
            var speed = new Slider("预览倍速", 0.1f, 4f) { value = 1 };
            speed.RegisterValueChangedCallback(e => preview.Speed = e.newValue);
            previewFold.Add(speed);
            info = new Label();
            previewFold.Add(info);
            canvas = new IMGUIContainer(() => preview.Draw(new Rect(0, 0, canvas.contentRect.width, canvas.contentRect.height)));
            canvas.style.height = 200;
            previewFold.Add(canvas);
            extensionContainer.Add(new Button(() => SkillAnimation3DPreview.OpenNode(TypedData)) { text = "独立预览窗口" });
            timeline = new TimelineView();
            mainContainer.Add(timeline);
            timeline.OnAddButtonClicked += () =>
            {
                var menu = new GenericMenu();
                menu.AddItem(new GUIContent("时间效果"), false, () => AddTrack(false));
                menu.AddItem(new GUIContent("时间Cue"), false, () => AddTrack(true));
                menu.ShowAsContext();
            };
            timeline.OnDataChanged += NotifyDataChanged;
            timeline.GetPlaybackIndicator().OnSeekToFrame += frame =>
            {
                if (!previewFold.value) previewFold.value = true;
                preview.Seek(frame);
                UpdatePlaybackUI();
            };
            preview.Changed += UpdatePlaybackUI;
            previewFold.RegisterValueChangedCallback(e => { if (e.target == previewFold) RefreshPreview(); });
            RegisterCallback<DetachFromPanelEvent>(e => { if (e.target == this) preview.Dispose(); });
            RegisterCallback<AttachToPanelEvent>(e => { if (e.target == this) RefreshPreview(); });
            BindTracks();
        }

        ObjectField Field(string label, System.Type type)
        {
            var field = new ObjectField(label) { objectType = type, allowSceneObjects = false };
            extensionContainer.Add(field);
            return field;
        }

        void ChooseClip()
        {
            var menu = new GenericMenu();
            var source = TypedData.Model;
            var controller = source ? source.GetComponentInChildren<Animator>(true)?.runtimeAnimatorController : null;
            var embedded = source ? AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(source)).OfType<AnimationClip>()
                : Enumerable.Empty<AnimationClip>();
            var choices = embedded.Concat(controller ? controller.animationClips : System.Array.Empty<AnimationClip>())
                .Where(c => c && !c.legacy && !c.name.StartsWith("__preview__")).Distinct().ToArray();
            foreach (var c in choices) menu.AddItem(new GUIContent(c.name), c == TypedData.Clip, () => clip.value = c);
            if (choices.Length == 0) menu.AddDisabledItem(new GUIContent("未找到内置动画，可直接拖入 Clip"));
            menu.ShowAsContext();
        }

        void AddTrack(bool cue)
        {
            if (cue) TypedData.timeCues.Add(new TimeCueData());
            else TypedData.timeEffects.Add(new TimeEffectData());
            timeline.AddNewTrack(cue);
            RefreshPorts();
            NotifyDataChanged();
        }

        void BindTracks()
        {
            // The existing track controls edit these list entries directly; no copied keys or port IDs.
            tracks = new AnimationNodeData { timeEffects = TypedData.timeEffects ??= new(),
                timeCues = TypedData.timeCues ??= new(), animationDuration = DurationText() };
            timeline.Initialize(tracks, () => TimelinePort.Create<Edge>(Orientation.Horizontal, Direction.Output, Port.Capacity.Multi, typeof(float)));
            RefreshPorts();
        }

        string DurationText() => Mathf.Max(1, TypedData.LastFrame).ToString();

        void Changed()
        {
            SyncFields();
            tracks.animationDuration = DurationText();
            timeline.UpdateDuration();
            RefreshPreview();
            NotifyDataChanged();
        }

        void SyncFields()
        {
            model.SetValueWithoutNotify(TypedData.Model);
            clip.SetValueWithoutNotify(TypedData.Clip);
            timeline.SetPlaybackIndicatorVisible(TypedData.Model && TypedData.Clip);
        }

        void RefreshPreview()
        {
            if (panel != null && previewFold.value) preview.Load(TypedData);
            else preview.Dispose();
            UpdatePlaybackUI();
        }

        void UpdatePlaybackUI()
        {
            timeline.SetPlaybackFrame(preview.Frame);
            play.text = preview.Playing ? "暂停" : "播放";
            play.SetEnabled(preview.Ready);
            info.text = $"帧 {preview.Frame} / {TypedData.LastFrame}   {preview.Status}";
            canvas.MarkDirtyRepaint();
        }

        public override Port FindOutputPortByIdentifier(string id) =>
            timeline.FindPortByIdentifier(id) ?? base.FindOutputPortByIdentifier(id);

        public override void LoadData(NodeData data)
        {
            base.LoadData(data);
            BindTracks();
            SyncFields();
            RefreshPreview();
        }
    }
}
