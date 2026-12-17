using System.Text.Json.Nodes;
using APP.Services.Formulas;
using Xunit;

namespace APP.Tests.Formulas;

public class UniformityFormulaInputsTests
{
    private static JsonObject Json(string text) => JsonNode.Parse(text)!.AsObject();

    [Fact]
    public void Capsules_give_the_lowest_and_highest_capsule_and_content_weights()
    {
        var inputs = UniformityFormulaInputs.Resolve(Json("""{"mode":"capsule","sampleCount":3}"""),
            Json("""{"inputs":{"bulkCapsules":"30","bulkShells":"6","capsWts":["10","14","9.5"],"shellWts":["2","2","1"]}}"""));

        Assert.Equal("30", inputs["capsulesWeight"]);
        Assert.Equal("6", inputs["shellsWeight"]);
        Assert.Equal("9.5", inputs["minimumCapsuleWeight"]);
        Assert.Equal("14", inputs["maximumCapsuleWeight"]);
        Assert.Equal("8", inputs["minimumContentWeight"]);
        Assert.Equal("12", inputs["maximumContentWeight"]);
    }

    [Fact]
    public void A_missing_capsule_reading_leaves_the_extremes_empty()
    {
        var inputs = UniformityFormulaInputs.Resolve(Json("""{"mode":"capsule","sampleCount":2}"""),
            Json("""{"inputs":{"bulkCapsules":"20","bulkShells":"4","capsWts":["10",""],"shellWts":["2","2"]}}"""));

        Assert.Null(inputs["minimumCapsuleWeight"]);
        Assert.Null(inputs["maximumCapsuleWeight"]);
        Assert.Null(inputs["minimumContentWeight"]);
    }
}
