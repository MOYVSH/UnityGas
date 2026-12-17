using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SkillFramework.Validation
{
    /// <summary>
    /// 验证入口：
    ///  - 菜单 Tools/Skill Framework/Run Validation（编辑器内手动验证）
    ///  - 命令行 Unity.exe -batchmode -quit -executeMethod SkillFramework.Validation.SkillFrameworkValidator.RunFromCommandLine
    ///  - 菜单 Tools/Skill Framework/Create Validation Scene（生成可 Play 的验证场景）
    /// </summary>
    public static class SkillFrameworkValidator
    {
        public const string ScenePath = "Assets/SkillFramework/Tests/Scenes/SkillFrameworkValidation.unity";
        public const string HarnessTypeName = "SkillFramework.Tests.Runtime.SkillFrameworkRuntimeHarness";
        private const string ReportFileName = "SkillFramework-Validation-Report.json";

        [MenuItem("Tools/Skill Framework/Run Validation")]
        public static void RunValidationInEditor()
        {
            var report = RunValidation();
            Debug.Log(report.ToText());
            if (report.FailedCount > 0)
                Debug.LogError("[SkillFramework] 验证失败 " + report.FailedCount + " 项，详见 Console 与 " + ReportFileName);
            else
                Debug.Log("[SkillFramework] 全部 " + report.PassedCount + " 项验证通过。");
        }

        /// <summary>命令行验证入口；结果写入项目根目录的 JSON 报告，并以退出码反映成败。</summary>
        public static void RunFromCommandLine()
        {
            var report = RunValidation();
            Debug.Log(report.ToText());
            string reportPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, ReportFileName);
            File.WriteAllText(reportPath, report.ToJson(), new UTF8Encoding(false));
            Debug.Log("[SkillFramework] 报告已写入: " + reportPath);

            if (report.FailedCount > 0)
            {
                Debug.LogError("[SkillFramework] VALIDATION FAILED: " + report.FailedCount + " / " + report.Entries.Count);
                EditorApplication.Exit(1);
            }
            else
            {
                Debug.Log("[SkillFramework] VALIDATION PASSED: " + report.PassedCount + " / " + report.Entries.Count);
                EditorApplication.Exit(0);
            }
        }

        public static ValidationReport RunValidation()
        {
            return SkillFrameworkValidationCore.RunAll();
        }

        /// <summary>生成运行时验证场景（挂 SkillFrameworkRuntimeHarness），并追加到 Build Settings，保留原有场景。</summary>
        [MenuItem("Tools/Skill Framework/Create Validation Scene")]
        public static void CreateValidationScene()
        {
            string fullDir = Path.Combine(Application.dataPath, "SkillFramework/Tests/Scenes");
            Directory.CreateDirectory(fullDir);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("[SkillFramework Validation]");
            var harnessType = FindHarnessType();
            if (harnessType != null)
            {
                root.AddComponent(harnessType);
            }
            else
            {
                Debug.LogWarning("[SkillFramework] 未找到运行时 Harness 类型，场景已生成但不包含自动验证组件: " + HarnessTypeName);
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();

            // 追加到构建场景列表，不改动已有场景
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool exists = false;
            foreach (var s in scenes) if (s.path == ScenePath) exists = true;
            if (!exists)
            {
                scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
            }

            Debug.Log("[SkillFramework] 验证场景已生成: " + ScenePath);
        }

        private static Type FindHarnessType()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(HarnessTypeName, false);
                if (t != null) return t;
            }
            return null;
        }
    }
}
