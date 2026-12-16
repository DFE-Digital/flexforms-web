using System.Text.Json;
using GovUK.Dfe.FlexForms.Application.Dashboard;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GovUK.Dfe.FlexForms.Application.Tests.Dashboard;

public class DashboardDerivedItemsTests
{
    private readonly IDerivedCollectionFlowService _service = Substitute.For<IDerivedCollectionFlowService>();

    private static DerivedCollectionFlowConfiguration Flow(string fieldId = "decl", string sourceFieldId = "items") =>
        new() { FlowId = "f", FieldId = fieldId, SourceFieldId = sourceFieldId };

    [Fact]
    public void FlowsOf_ShouldReturnEmpty_WhenTemplateIsNull() =>
        Assert.Empty(DashboardDerivedItems.FlowsOf(null));

    [Fact]
    public void CurrentItemIds_ShouldMapFlowFieldIdToSourceOrderedIds_KeepingRepeatedPositions()
    {
        _service.GenerateItemsFromSourceField("items", Arg.Any<Dictionary<string, object>>(), Arg.Any<DerivedCollectionFlowConfiguration>())
            .Returns([new DerivedCollectionItem { Id = "b" }, new DerivedCollectionItem { Id = "a" }, new DerivedCollectionItem { Id = "B" }]);

        var ids = DashboardDerivedItems.CurrentItemIds(
            [Flow()],
            new Dictionary<string, object> { ["items"] = "[]" },
            _service,
            NullLogger.Instance);

        Assert.Equal(["b", "a", "B"], ids["DECL"]);
    }

    [Fact]
    public void CurrentItemIds_ShouldLeaveFlowOut_WhenServiceThrows()
    {
        _service.GenerateItemsFromSourceField(default!, default!, default!)
            .ReturnsForAnyArgs(_ => throw new InvalidOperationException("boom"));

        var ids = DashboardDerivedItems.CurrentItemIds([Flow()], new Dictionary<string, object>(), _service, NullLogger.Instance);

        Assert.Empty(ids);
    }

    [Fact]
    public void ToSourceText_ShouldRebuildJsonArray_FromParsedFormData()
    {
        var formData = DashboardAnswerReader.ParseFormData(
            """{"items":[{"id":"a","name":"One"},"plain",["x"],3,true]}""");

        var text = DashboardDerivedItems.ToSourceText(formData["items"]).ToString()!;

        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        Assert.Equal(JsonValueKind.Array, root.ValueKind);
        Assert.Equal("One", root[0].GetProperty("name").GetString());
        Assert.Equal("plain", root[1].GetString());
        Assert.Equal("x", root[2][0].GetString());
        Assert.Equal(3, root[3].GetInt32());
        Assert.True(root[4].GetBoolean());
    }

    [Fact]
    public void ToSourceText_ShouldKeepStrings() =>
        Assert.Equal("""[{"id":"a"}]""", DashboardDerivedItems.ToSourceText("""[{"id":"a"}]"""));
}
