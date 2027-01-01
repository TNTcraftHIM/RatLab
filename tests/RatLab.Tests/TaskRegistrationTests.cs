using System;
using BepInEx;
using RatLab.API;
using Xunit;

namespace RatLab.Tests;

[Collection("Network transport")]
public sealed class TaskRegistrationTests
{
    private static readonly TextTable Words = new(typeof(TaskRegistrationTests), "tasks");
    internal static TaskInfo Valid => new("teatime", Words) { Logic = () => new Tea() };

    private sealed class Tea : TaskLogic
    {
        public override bool TryComplete(GameManager game, out PlayerController completedBy)
        {
            completedBy = null;
            return false;
        }
    }

    [Fact]
    public void RegistrationCopiesMetadataAndLeavesOptionalCallbacksUnset()
    {
        var plugin = RoleRegistrationTests.Plugin("example.tea");
        var info = Valid;
        Assert.Empty(info.ExclusiveGroups);
        using var registration = Tasks.Register(plugin, info);
        info.Location = Location.Kitchen;
        info.CanOffer = _ => false;
        info.Nearest = _ => null;
        info.Logic = null;

        var entry = Assert.Single(Tasks.All);
        Assert.Same(plugin, entry.Plugin);
        Assert.Equal("example.tea.teatime", entry.Id);
        Assert.Equal(Location.None, entry.Location);
        Assert.Empty(entry.ExclusiveGroups);
        Assert.Null(entry.CanOffer);
        Assert.Null(entry.Nearest);
        using var logic = entry.Logic();
        Assert.IsType<Tea>(logic);
        Assert.False(logic.TryComplete(null, out var actor));
        Assert.Null(actor);
    }

    [Fact]
    public void ExclusiveGroupsKeepTheFirstExactKeyAndIgnoreLaterAuthorEdits()
    {
        var groups = new[] { "example.cups", "Tea-Service_1", "example.cups", "example.Cups" };
        var info = Valid;
        info.ExclusiveGroups = groups;
        using var registration = Tasks.Register(RoleRegistrationTests.Plugin("example.tea"), info);
        groups[0] = "edited";
        info.ExclusiveGroups = Array.Empty<string>();
        Assert.Equal(new[] { "example.cups", "Tea-Service_1", "example.Cups" }, Assert.Single(Tasks.All).ExclusiveGroups);
    }

    [Fact]
    public void InvalidExclusiveGroupsAreRejectedBeforeBindingTheSwitch()
    {
        var plugin = RoleRegistrationTests.Plugin("example.tea");
        var info = Valid;
        info.ExclusiveGroups = null;
        Assert.Throws<ArgumentException>(() => Tasks.Register(plugin, info));
        foreach (string key in new[] { null, "", "bad key", "a|b", "a=b", "ratlab.", new string('a', 65) })
        {
            info.ExclusiveGroups = new[] { "example.cups", key };
            Assert.Throws<ArgumentException>(() => Tasks.Register(plugin, info));
        }
        Assert.Empty(plugin.Config.Items);
        Assert.Empty(Tasks.All);
    }

    [Fact]
    public void RegistrationKeepsTheSuppliedSceneQueriesWithoutRunningThem()
    {
        var info = Valid;
        info.Location = Location.Kitchen;
        info.CanOffer = _ => throw new InvalidOperationException();
        info.Nearest = _ => throw new InvalidOperationException();
        info.Logic = () => throw new InvalidOperationException();
        using var registration = Tasks.Register(RoleRegistrationTests.Plugin("example.tea"), info);
        var entry = Assert.Single(Tasks.All);
        Assert.Equal(Location.Kitchen, entry.Location);
        Assert.Same(info.CanOffer, entry.CanOffer);
        Assert.Same(info.Nearest, entry.Nearest);
        Assert.Same(info.Logic, entry.Logic);
    }

    [Fact]
    public void TheSameNameInTwoPluginsKeepsBothGoalNumbersAcrossLoadOrders()
    {
        var tea = RoleRegistrationTests.Plugin("example.tea");
        var biscuits = RoleRegistrationTests.Plugin("example.biscuits");
        // Fixed network IDs for these two GUID/name pairs, independent of the API's hash implementation.
        void CheckIds()
        {
            Assert.Equal(2, Tasks.All.Count);
            Assert.Same(tea, Tasks.Find((GameGoal)0x4aadaef8).Plugin);
            Assert.Same(biscuits, Tasks.Find((GameGoal)0x71d629e8).Plugin);
            Assert.Null(Tasks.Find((GameGoal)1003));
        }
        using (Tasks.Register(tea, Valid))
        using (Tasks.Register(biscuits, Valid))
            CheckIds();
        Assert.Empty(Tasks.All);
        using (Tasks.Register(biscuits, Valid))
        using (Tasks.Register(tea, Valid))
            CheckIds();
    }

    [Theory]
    [InlineData("example.task375854349f", "example.taskf6974004b8")]
    [InlineData("example.taskf6974004b8", "example.task375854349f")]
    public void ASharedNumberHidesBothOwnersUntilOneUnloads(string first, string second)
    {
        var plugin = RoleRegistrationTests.Plugin(first);
        using var registration = Tasks.Register(plugin, Valid);
        var entry = Assert.Single(Tasks.All);
        Assert.Equal(0x6c4664bf, (int)entry.Goal);
        var warnings = UnityEngine.Debug.Warnings;
        int before = warnings.Count;
        try
        {
            using (Tasks.Register(RoleRegistrationTests.Plugin(second), Valid))
            {
                Assert.Empty(Tasks.All);
                Assert.Null(Tasks.Find(entry.Goal));
                Assert.False(Tasks.Owns(first));
                Assert.False(Tasks.Owns(second));
                Assert.Contains(first, warnings[before]);
                Assert.Contains(second, warnings[before]);
            }
            Assert.Same(entry, Tasks.Find(entry.Goal));
            Assert.True(Tasks.Owns(first));
            Assert.False(Tasks.Owns(second));
        }
        finally { warnings.RemoveRange(before, warnings.Count - before); }
    }

    [Fact]
    public void UnregisteringTwiceKeepsTheNewHandleAndTheAuthorsSavedChoice()
    {
        var plugin = RoleRegistrationTests.Plugin("example.tea");
        using var role = Roles.Register(plugin, new RoleInfo("teatime", Words) { Passive = true });
        using var first = Tasks.Register(plugin, Valid);
        var entry = Assert.Single(Tasks.All);
        Assert.True(entry.Enabled.Value);
        Assert.Same(entry.Enabled, plugin.Config.Items[("Task.teatime", "Enabled")]);
        entry.Enabled.Value = false;
        Assert.True(Assert.Single(Roles.All).Enabled.Value);
        var duplicate = Assert.Throws<ArgumentException>(() => Tasks.Register(plugin, Valid));
        Assert.Contains(entry.Id, duplicate.Message);
        Assert.Same(entry, Assert.Single(Tasks.All));
        Assert.False(entry.Enabled.Value);
        first.Dispose();
        Assert.Null(Tasks.Find(entry.Goal));
        Assert.False(Tasks.Owns(entry.Guid));

        using var second = Tasks.Register(plugin, Valid);
        first.Dispose();
        var restored = Assert.Single(Tasks.All);
        Assert.NotSame(entry, restored);
        Assert.Same(entry.Enabled, restored.Enabled);
        Assert.False(restored.Enabled.Value);
        Assert.Equal(2, plugin.Config.Count);
    }

    [Theory]
    [InlineData("English", "Tea time", "Pat served tea")]
    [InlineData("French", "Goûter", "Pat served tea")]
    [InlineData("Chinese (Traditional)", "下午茶", "Pat 送来了茶")]
    public void TheSameTaskUsesLocalWordsWithEnglishFallback(string language, string name, string completed)
    {
        var previous = SokLoc.instance;
        try
        {
            SokLoc.instance = new SokLoc { CurrentLanguage = language };
            using var registration = Tasks.Register(RoleRegistrationTests.Plugin("example.tea"), Valid);
            var task = Assert.Single(Tasks.All);
            Assert.Equal(name, task.Words[task.Name]);
            Assert.Equal(completed, task.Words.Format(task.Name + ".complete", "Pat"));
        }
        finally { SokLoc.instance = previous; }
    }

    [Theory]
    [InlineData("missing", "missing")]
    [InlineData("missing-detail", "missing-detail.detail")]
    [InlineData("missing-complete", "missing-complete.complete")]
    [InlineData("unknown", "unknown.complete")]
    [InlineData("escaped", "escaped.complete")]
    [InlineData("unnamed", "unnamed.complete")]
    public void MissingRowsAndBadCompletionTranslationsDoNotBindSettings(string name, string badRow)
    {
        var plugin = RoleRegistrationTests.Plugin("example.tea");
        var info = new TaskInfo(name, Words) { Logic = Valid.Logic };
        var error = Assert.Throws<ArgumentException>(() => Tasks.Register(plugin, info));
        Assert.Contains(badRow, error.Message);
        Assert.Empty(Tasks.All);
        Assert.Empty(plugin.Config.Items);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("TeaTime")]
    [InlineData("tea.time")]
    [InlineData("tea time")]
    public void InvalidTaskNamesAreRejectedBeforeWordLookup(string name)
    {
        var plugin = RoleRegistrationTests.Plugin("example.tea");
        var info = new TaskInfo(name, Words) { Logic = Valid.Logic };
        var error = Assert.Throws<ArgumentException>(() => Tasks.Register(plugin, info));
        Assert.Contains("task name", error.Message);
        Assert.Empty(plugin.Config.Items);
        Assert.Empty(Tasks.All);
    }

    [Fact]
    public void InvalidMetadataCannotRegisterOrOccupyTheName()
    {
        var plugin = RoleRegistrationTests.Plugin("example.tea");
        Assert.Throws<ArgumentNullException>(() => Tasks.Register(null, Valid));
        Assert.Throws<ArgumentNullException>(() => Tasks.Register(plugin, null));
        Assert.Throws<ArgumentException>(() => Tasks.Register(RoleRegistrationTests.Plugin("bad|id"), Valid));
        Assert.Throws<ArgumentException>(() => Tasks.Register(plugin, new TaskInfo("teatime", Words)));
        Assert.Throws<ArgumentException>(() => Tasks.Register(plugin, new TaskInfo("teatime", null) { Logic = Valid.Logic }));
        var info = Valid;
        info.Location = (Location)999;
        Assert.Throws<ArgumentException>(() => Tasks.Register(plugin, info));
        Assert.Empty(plugin.Config.Items);
        Assert.Empty(Tasks.All);
        using var registration = Tasks.Register(plugin, Valid);
        Assert.Single(Tasks.All);
    }
}
