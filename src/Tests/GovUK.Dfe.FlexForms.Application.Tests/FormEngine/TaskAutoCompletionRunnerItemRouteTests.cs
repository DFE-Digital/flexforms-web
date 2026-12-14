using GovUK.Dfe.FlexForms.Application.Interfaces;
using NSubstitute;
using Task = System.Threading.Tasks.Task;
using TaskStatusModel = GovUK.Dfe.FlexForms.Domain.Models.TaskStatus;

namespace GovUK.Dfe.FlexForms.Application.Tests.FormEngine;

public class TaskAutoCompletionRunnerItemRouteTests
{
    private readonly ITaskAutoCompletionService _service = Substitute.For<ITaskAutoCompletionService>();

    [Theory]
    [InlineData("flow/trusts/item-1/details")]
    [InlineData("decl/derived/item-1/sign")]
    public async Task Item_routes_do_not_merge_item_local_data_over_root_data(string pageId)
    {
        var state = AutoCompletionTestData.State();
        state.CurrentPageId = pageId;
        state.FormData = new() { ["name"] = "root" };
        state.Data = new() { ["name"] = "item" };
        Dictionary<string, object>? captured = null;
        _service.EvaluateAsync(default, default!, default!, Arg.Do<Dictionary<string, object>>(d => captured = d), default, default!)
            .ReturnsForAnyArgs((TaskStatusModel?)null);

        await AutoCompletionTestData.Runner(_service).RunAsync(state, [], default);

        Assert.NotNull(captured);
        Assert.Equal("root", captured!["name"]);
    }
}
