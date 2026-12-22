using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.TestTools;
using UPandaGF.Gameplay.InteractiveScoring;
using Object = UnityEngine.Object;

public sealed class ScoringProbeEntity : TaskEntityBase
{
    public int EnabledCount { get; private set; }
    public int GuideCount { get; private set; }
    public override void EnableInteractive() => EnabledCount++;
    public override void Execute(UnityAction callback) => callback?.Invoke();
    public override void DisableInteractive() { }
    public override void EnableGuide() => GuideCount++;
    public override void OnEnter() { }
    public override void OnExit() { }
    public override void OnStay() { }
    public override void OnSelectExit() { }
    public override void Skip() { }
}

public sealed class ScoringHostTests
{
    private GameObject root;
    private TaskConfig config;

    [SetUp]
    public void CreateScene()
    {
        root = new GameObject("ScoringTest");
        config = ScriptableObject.CreateInstance<TaskConfig>();
        config.stepsConfig = new[] { new TaskStepData { stepID = "first" } };
    }

    [TearDown]
    public void Cleanup()
    {
        Object.DestroyImmediate(root);
        Object.DestroyImmediate(config);
    }

    private static GameObject Child(Transform parent, string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child;
    }

    private TaskDataManager CreateHost(string id, out ScoringProbeEntity entity, bool external = false)
    {
        GameObject host = Child(root.transform, "Host");
        host.SetActive(false);
        var manager = host.AddComponent<TaskDataManager>();
        manager.taskSteps = config;
        var step = Child(host.transform, "Step").AddComponent<TaskStepBase>();
        step.taskStepData = config.stepsConfig[0];
        step.EnableEntity = new[] { id };
        var group = Child(step.transform, "Group").AddComponent<SeriesOperationGroup>();
        var check = Child(group.transform, "Check").AddComponent<OperationCheckBase>();
        check.OperatingStepID = id;
        GameObject target = Child(external ? root.transform : host.transform, "Entity");
        target.SetActive(false);
        entity = target.AddComponent<ScoringProbeEntity>();
        entity.StepIDGroup = new[] { id };
        host.SetActive(true);
        target.SetActive(true);
        check.Start();
        manager.InitializeTask();
        return manager;
    }

    [Test]
    public void SelectRoutesToOwningHostEvenWhenAnotherWasCreatedLast()
    {
        TaskDataManager first = CreateHost("first", out var entity);
        TaskDataManager second = CreateHost("second", out _);
        entity.OnSelect();
        Assert.IsTrue(first.isTaskFinished);
        Assert.IsFalse(second.isTaskFinished);
        Assert.AreEqual(0, second.GetRuntime(0).errors);
    }

    [Test]
    public void SameIdResolvesIndependentlyInTwoHosts()
    {
        TaskDataManager first = CreateHost("shared", out var firstEntity);
        int firstCount = firstEntity.EnabledCount;
        TaskDataManager second = CreateHost("shared", out var secondEntity);
        Assert.Positive(firstCount);
        Assert.AreEqual(firstCount, firstEntity.EnabledCount);
        Assert.AreEqual(firstCount, secondEntity.EnabledCount);
        secondEntity.OnSelect();
        Assert.IsTrue(second.isTaskFinished);
        Assert.IsFalse(first.isTaskFinished);
    }

    [Test]
    public void RemovingSecondHostKeepsFirstRegistryAndCompatibilityAccess()
    {
        TaskDataManager first = CreateHost("one", out var entity);
        int firstCount = entity.EnabledCount;
        TaskDataManager second = CreateHost("two", out _);
        Object.DestroyImmediate(second.gameObject);
        Assert.AreSame(first, TaskDataManager.Instance);
        Assert.AreSame(entity, TaskEntityManager.Instance.FindEntity("one"));
        first.RestartTask();
        Assert.AreEqual(firstCount * 2, entity.EnabledCount);
    }

    [Test]
    public void LegacySceneRootEntityKeepsItsHostAndDoesNotMoveWhenOwnerIsDestroyed()
    {
        TaskDataManager first = CreateHost("legacy", out var entity, true);
        Assert.AreSame(first, entity.Host);
        TaskDataManager second = CreateHost("legacy", out _);
        Assert.IsNull(TaskDataManager.Instance);
        second.OperationCheck(entity);
        second.CompleteStep(first.taskStates[0]);
        Assert.IsFalse(second.isTaskFinished);
        Assert.AreEqual(0, second.GetRuntime(0).errors);
        entity.OnSelect();
        Assert.IsTrue(first.isTaskFinished);
        Object.DestroyImmediate(first.gameObject);
        Assert.IsTrue(entity.Host == null);
        Assert.AreSame(second, TaskDataManager.Instance);
    }

    [Test]
    public void NestedHostStepsAndRegistrationsRemainSeparate()
    {
        TaskDataManager outer = CreateHost("shared", out var outerEntity);
        TaskDataManager inner = CreateHost("shared", out var innerEntity);
        inner.transform.SetParent(outer.transform);
        outer.taskStates = null;
        outer.RestartTask();
        Assert.AreEqual(1, outer.taskStates.Length);
        Assert.AreSame(innerEntity, TaskEntityManager.Instance.FindEntity(inner, "shared"));
        Assert.AreSame(outerEntity, TaskEntityManager.Instance.FindEntity(outer, "shared"));
        innerEntity.OnSelect();
        Assert.IsTrue(inner.isTaskFinished);
        Assert.IsFalse(outer.isTaskFinished);
    }

    [Test]
    public void ExplicitBindingSupportsDetachedEntitiesAndUnregistersOnDestroy()
    {
        TaskDataManager first = CreateHost("one", out var previous);
        TaskDataManager second = CreateHost("two", out _);
        first.OperationInstructions();
        Assert.AreEqual(1, previous.GuideCount);
        previous.BindHost(second);
        first.OperationInstructions();
        Assert.AreEqual(1, previous.GuideCount);
        Assert.AreSame(previous, TaskEntityManager.Instance.FindEntity(second, "one"));
        GameObject target = Child(root.transform, "External");
        target.SetActive(false);
        var entity = target.AddComponent<ScoringProbeEntity>();
        entity.StepIDGroup = new[] { "extra" };
        entity.BindHost(second);
        target.SetActive(true);
        Assert.AreSame(entity, TaskEntityManager.Instance.FindEntity(second, "extra"));
        entity.BindHost(first);
        Assert.AreSame(entity, TaskEntityManager.Instance.FindEntity(first, "extra"));
        Object.DestroyImmediate(target);
        Object.DestroyImmediate(first.gameObject);
        Object.DestroyImmediate(second.gameObject);
        Assert.IsFalse(TaskEntityManager.HasRegistered);
    }

    [Test]
    public void ReplayLogWritesToPersistentStorageAndReadsBack()
    {
        TaskDataManager manager = CreateHost("one", out _);
        string fileName = Guid.NewGuid().ToString("N") + ".json";
        string path = manager.SaveReplayLog(fileName);
        try
        {
            Assert.IsNotNull(path);
            Assert.AreEqual(Path.GetFullPath(Path.Combine(Application.persistentDataPath, "ScoringLogs", fileName)),
                Path.GetFullPath(path));
            Assert.AreEqual(manager.Replay.Count, TaskDataManager.LoadReplayLog(path).Count);
            manager.RecordStepAction("one", "next", true, "继续");
            Assert.AreEqual(path, manager.SaveReplayLog(fileName));
            Assert.AreEqual(manager.Replay.Count, TaskDataManager.LoadReplayLog(path).Count);
        }
        finally
        {
            if (!string.IsNullOrEmpty(path)) File.Delete(path);
        }
    }

    [Test]
    public void ReplayLogRejectsPathComponentsAndReservedDeviceNames()
    {
        TaskDataManager manager = CreateHost("one", out _);
        foreach (string name in new[] { "..", "../log.json", @"..\log.json", "a/b", @"c:\log.json",
                     "CON.json", "com1.txt", "log:fork", "log. ", "invalid\0name" })
            Assert.IsNull(manager.SaveReplayLog(name), name);
    }

    [UnityTest]
    public IEnumerator AsyncReplayUsesDistinctNamesEvenWithInvalidTaskName()
    {
        config.name = "../invalid:config";
        TaskDataManager manager = CreateHost("one", out _);
        var first = manager.SaveReplayLogAsync();
        while (!first.IsCompleted) yield return null;
        string firstPath = first.GetAwaiter().GetResult();
        string secondPath = manager.SaveReplayLog();
        try
        {
            Assert.IsNotNull(firstPath);
            Assert.IsNotNull(secondPath);
            Assert.AreNotEqual(firstPath, secondPath);
            Assert.AreEqual(Path.GetFullPath(TaskDataManager.ReplayDirectory), Path.GetDirectoryName(Path.GetFullPath(firstPath)));
            Assert.IsNotNull(TaskDataManager.LoadReplayLog(firstPath));
        }
        finally
        {
            if (firstPath != null) File.Delete(firstPath);
            if (secondPath != null) File.Delete(secondPath);
        }
    }

    [Test]
    public void ReplayLogRejectsAnAbsoluteFileName()
    {
        TaskDataManager manager = CreateHost("one", out _);
        string outside = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N") + ".json");
        try
        {
            Assert.IsNull(manager.SaveReplayLog(outside));
            Assert.IsFalse(File.Exists(outside));
        }
        finally { File.Delete(outside); }
    }
}
