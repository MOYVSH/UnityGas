using NUnit.Framework;
using SkillFramework.Validation;

namespace SkillFramework.Tests.EditMode
{
    /// <summary>
    /// EditMode 测试：把验证核心的每个检查项拆成独立用例，
    /// 覆盖配置加载、初始化、效果触发、结束/移除、释放清理五大流程。
    /// 在 Unity Test Runner 的 EditMode 页签运行，或用
    /// Unity.exe -batchmode -runTests -testPlatform EditMode 执行。
    /// </summary>
    public class SkillFrameworkCoreFlowTests
    {
        [SetUp]
        public void SetUp() => SkillFrameworkValidationCore.ResetFrameworkState();

        [TearDown]
        public void TearDown() => SkillFrameworkValidationCore.ResetFrameworkState();

        [TestCaseSource(typeof(SkillFrameworkValidationCore), nameof(SkillFrameworkValidationCore.CheckNames))]
        public void CoreFlowCheckPasses(string checkName)
        {
            var report = SkillFrameworkValidationCore.RunByName(checkName);
            Assert.That(report.FailedCount, Is.Zero, report.ToText());
        }

        [Test]
        public void FullSuite_AllChecksPass()
        {
            var report = SkillFrameworkValidationCore.RunAll();
            Assert.That(report.Entries.Count, Is.GreaterThan(30), "验证项数量异常: " + report.Entries.Count);
            Assert.That(report.FailedCount, Is.Zero, report.ToText());
        }
    }
}
