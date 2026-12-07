using GovUK.Dfe.FlexForms.Application.FormEngine;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Task = System.Threading.Tasks.Task;
using TaskModel = GovUK.Dfe.FlexForms.Domain.Models.Task;
using TaskStatusModel = GovUK.Dfe.FlexForms.Domain.Models.TaskStatus;

namespace GovUK.Dfe.FlexForms.Application.Tests.FormEngine;

internal static class AutoCompletionTestData
{
    public static FormEngineWorkState State() => new()
    {
        ReferenceNumber = "REF-1",
        TaskId = "t1",
        ApplicationId = Guid.NewGuid(),
        ApplicationStatus = "InProgress",
        Template = new FormTemplate { TemplateId = "tpl", TemplateName = "tpl", Description = "tpl", TaskGroups = [] },
        CurrentTask = new TaskModel { TaskId = "t1", TaskName = "T", TaskOrder = 1, TaskStatusString = "NotStarted" }
    };

    public static TaskAutoCompletionRunner Runner(ITaskAutoCompletionService service, IApplicationResponseService? responses = null)
    {
        responses ??= Substitute.For<IApplicationResponseService>();
        if (responses.GetAccumulatedFormData() == null)
            responses.GetAccumulatedFormData().Returns(new Dictionary<string, object>());
        return new TaskAutoCompletionRunner(
            service, responses, Substitute.For<IConditionalLogicOrchestrator>(), NullLogger<TaskAutoCompletionRunner>.Instance);
    }
}

public class TaskAutoCompletionRunnerTests
{
    private readonly ITaskAutoCompletionService _service = Substitute.For<ITaskAutoCompletionService>();

    [Theory]
    [InlineData("app")]
    [InlineData("template")]
    [InlineData("task")]
    public async Task Returns_null_without_evaluating_when_context_missing(string missing)
    {
        var state = AutoCompletionTestData.State();
        if (missing == "app") state.ApplicationId = null;
        if (missing == "template") state.Template = null;
        if (missing == "task") state.CurrentTask = null;

        var result = await AutoCompletionTestData.Runner(_service).RunAsync(state, ["f1"], default);

        Assert.Null(result);
        await _service.DidNotReceiveWithAnyArgs().EvaluateAsync(default, default!, default!, default!, default, default!);
    }

    [Fact]
    public async Task Merges_data_with_saved_overriding_accumulated_overriding_form_data()
    {
        var state = AutoCompletionTestData.State();
        state.FormData = new() { ["a"] = "form", ["b"] = "form", ["c"] = "form" };
        state.Data = new() { ["c"] = "saved" };
        var responses = Substitute.For<IApplicationResponseService>();
        responses.GetAccumulatedFormData().Returns(new Dictionary<string, object> { ["b"] = "acc", ["c"] = "acc" });
        Dictionary<string, object>? captured = null;
        _service.EvaluateAsync(default, default!, default!, Arg.Do<Dictionary<string, object>>(d => captured = d), default, default!)
            .ReturnsForAnyArgs((TaskStatusModel?)null);

        await AutoCompletionTestData.Runner(_service, responses).RunAsync(state, [], default);

        Assert.NotNull(captured);
        Assert.Equal("form", captured!["a"]);
        Assert.Equal("acc", captured["b"]);
        Assert.Equal("saved", captured["c"]);
    }

    [Fact]
    public async Task Evaluates_current_and_linked_tasks_and_returns_status()
    {
        var state = AutoCompletionTestData.State();
        _service.EvaluateAsync(default, default!, default!, default!, default, default!)
            .ReturnsForAnyArgs(TaskStatusModel.Completed);

        var result = await AutoCompletionTestData.Runner(_service).RunAsync(state, ["f1"], default);

        Assert.Equal(TaskStatusModel.Completed, result);
        await _service.Received(1).EvaluateAsync(state.ApplicationId!.Value, state.CurrentTask!, state.Template!,
            Arg.Any<Dictionary<string, object>>(), "InProgress", Arg.Any<FormEngineVisibilityEvaluator>(), Arg.Any<CancellationToken>());
        await _service.Received(1).EvaluateLinkedTasksAsync(state.ApplicationId.Value, state.Template!,
            Arg.Any<Dictionary<string, object>>(), Arg.Is<IEnumerable<string>>(ids => ids.Single() == "f1"), "InProgress",
            Arg.Any<FormEngineVisibilityEvaluator>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Swallows_exceptions_and_returns_null()
    {
        _service.EvaluateAsync(default, default!, default!, default!, default, default!)
            .ThrowsAsyncForAnyArgs(new InvalidOperationException("boom"));

        var result = await AutoCompletionTestData.Runner(_service).RunAsync(AutoCompletionTestData.State(), [], default);

        Assert.Null(result);
    }
}

public class AutoCompletingDecoratorsTests
{
    private readonly ITaskAutoCompletionService _service = Substitute.For<ITaskAutoCompletionService>();
    private readonly FormEngineWorkState _state = AutoCompletionTestData.State();
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> NoFields = new Dictionary<string, IReadOnlyList<string>>();

    private static FormEngineOutcome Failed() =>
        FormEngineOutcome.Stay(errors: [new Validation.FormValidationError("f1", "bad")]);

    private Task AssertEvaluated(int times) =>
        _service.Received(times).EvaluateAsync(Arg.Any<Guid>(), Arg.Any<TaskModel>(), Arg.Any<FormTemplate>(),
            Arg.Any<Dictionary<string, object>>(), Arg.Any<string?>(), Arg.Any<FormEngineVisibilityEvaluator>(), Arg.Any<CancellationToken>());

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task Save_runs_only_on_success(bool success, int expected)
    {
        var inner = Substitute.For<ISaveFormPage>();
        inner.ExecuteAsync(default!, default!, default, default).ReturnsForAnyArgs(success ? FormEngineOutcome.Stay() : Failed());

        await new AutoCompletingSaveFormPage(inner, AutoCompletionTestData.Runner(_service)).ExecuteAsync(_state, NoFields, null);

        await AssertEvaluated(expected);
    }

    [Theory]
    [InlineData(true, true, 1)]
    [InlineData(false, true, 0)]
    [InlineData(true, false, 0)]
    public async Task Remove_runs_only_when_confirmed_and_successful(bool confirmed, bool success, int expected)
    {
        var inner = Substitute.For<IRemoveCollectionItem>();
        inner.ExecuteAsync(default!, default!, default!, default, default, default).ReturnsForAnyArgs(success ? FormEngineOutcome.Stay() : Failed());

        await new AutoCompletingRemoveCollectionItem(inner, AutoCompletionTestData.Runner(_service))
            .ExecuteAsync(_state, "people", "i1", null, confirmed);

        await AssertEvaluated(expected);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task Delete_runs_only_on_success(bool success, int expected)
    {
        var inner = Substitute.For<IDeleteFormFile>();
        inner.ExecuteAsync(default!, default!, default).ReturnsForAnyArgs(success ? FormEngineOutcome.Stay() : Failed());

        await new AutoCompletingDeleteFormFile(inner, AutoCompletionTestData.Runner(_service)).ExecuteAsync(_state, null!);

        await AssertEvaluated(expected);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Load_skips_preview_and_read_only(bool isPreview, bool isEditable)
    {
        var inner = Substitute.For<IPrepareFormEngineGet>();
        inner.ExecuteAsync(default!, default, default, default, default).ReturnsForAnyArgs(FormEngineOutcome.Stay());

        await new AutoCompletingPrepareFormEngineGet(inner, AutoCompletionTestData.Runner(_service))
            .ExecuteAsync(_state, isPreview, false, isEditable);

        await AssertEvaluated(0);
    }

    [Fact]
    public async Task Load_refreshes_is_task_completed_when_status_changes()
    {
        var inner = Substitute.For<IPrepareFormEngineGet>();
        inner.ExecuteAsync(default!, default, default, default, default)
            .ReturnsForAnyArgs(FormEngineOutcome.Stay(isTaskCompleted: false, clearModelState: true));
        _service.EvaluateAsync(default, default!, default!, default!, default, default!)
            .ReturnsForAnyArgs(TaskStatusModel.Completed);

        var outcome = await new AutoCompletingPrepareFormEngineGet(inner, AutoCompletionTestData.Runner(_service))
            .ExecuteAsync(_state, false, false, true);

        Assert.True(outcome.IsTaskCompleted);
        Assert.True(outcome.ClearModelState);
        Assert.True(_state.IsTaskCompleted);
    }

    [Fact]
    public async Task Load_keeps_outcome_when_status_unchanged()
    {
        var inner = Substitute.For<IPrepareFormEngineGet>();
        var original = FormEngineOutcome.Stay(isTaskCompleted: false);
        inner.ExecuteAsync(default!, default, default, default, default).ReturnsForAnyArgs(original);
        _service.EvaluateAsync(default, default!, default!, default!, default, default!)
            .ReturnsForAnyArgs((TaskStatusModel?)null);

        var outcome = await new AutoCompletingPrepareFormEngineGet(inner, AutoCompletionTestData.Runner(_service))
            .ExecuteAsync(_state, false, false, true);

        Assert.Same(original, outcome);
    }
}
