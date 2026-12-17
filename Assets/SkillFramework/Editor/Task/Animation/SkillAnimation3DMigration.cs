using System;
using System.Linq;
using SkillEditor.Data;
using UnityEditor;
using UnityEngine;

namespace SkillEditor.Editor
{
    public static class SkillAnimation3DMigration
    {
        [MenuItem("Assets/Skill Editor/Create 3D Skill Copy", true)]
        static bool CanCopy() => Selection.objects.OfType<SkillGraphData>().Count() == 1 &&
            Selection.objects.OfType<SkillAnimation3D>().Count() == 1;

        [MenuItem("Assets/Skill Editor/Create 3D Skill Copy")]
        static void CreateCopy()
        {
            var src = Selection.objects.OfType<SkillGraphData>().Single();
            SkillGraphData copy = null;
            try
            {
                copy = ConvertCopy(src, Selection.objects.OfType<SkillAnimation3D>().Single());
                var path = AssetDatabase.GenerateUniqueAssetPath(System.IO.Path.ChangeExtension(
                    AssetDatabase.GetAssetPath(src), null) + "_3D.asset");
                AssetDatabase.CreateAsset(copy, path);
                AssetDatabase.SaveAssetIfDirty(copy);
                Selection.activeObject = copy;
            }
            catch (Exception e) { EditorUtility.DisplayDialog("无法迁移", e.Message, "确定"); }
            finally { if (copy && !EditorUtility.IsPersistent(copy)) UnityEngine.Object.DestroyImmediate(copy); }
        }

        public static SkillGraphData ConvertCopy(SkillGraphData graph, SkillAnimation3D profile)
        {
            if (!graph || !profile || !profile.clip) throw new ArgumentException("需要旧技能图和已绑定 Clip 的 3D 配置");
            var root = graph.nodes.OfType<AbilityNodeData>().Single();
            var edge = graph.connections.Single(c => c.outputNodeGuid == root.guid && c.outputPortName == "动画");
            int index = graph.nodes.FindIndex(n => n.guid == edge.inputNodeGuid && n is AnimationNodeData);
            if (index < 0) throw new ArgumentException("根节点没有连接 Spine 动画");
            var old = (AnimationNodeData)graph.nodes[index];
            if (old.isAnimationLooping || old.timeEffects.Any(e => e.triggerTime > profile.LastFrame) ||
                old.timeCues.Any(c => Mathf.Max(c.startTime, c.endTime) > profile.LastFrame))
                throw new ArgumentException("循环动画或超出新 Clip 的轨道不能无损迁移。请先调整副本或换用更长的 Clip。");
            var copy = UnityEngine.Object.Instantiate(graph);
            var source = (AnimationNodeData)copy.nodes[index];
            copy.nodes[index] = new Animation3DNodeData {
                guid = source.guid, position = source.position, nodeType = NodeType.Animation3D,
                targetType = source.targetType, animation = profile, timeEffects = source.timeEffects, timeCues = source.timeCues
            };
            return copy;
        }
    }
}
