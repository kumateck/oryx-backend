using System.Reflection;
using API.Controllers;
using APP.Utils;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace APP.Tests.Authorization;

public class SampleMeasurementTests
{
    [Fact]
    public void Sampling_requires_the_registered_sample_permission()
    {
        var method = typeof(AnalyticalTestRequestController).GetMethod(nameof(AnalyticalTestRequestController.RecordSample))!;
        Assert.Equal(PermissionKeys.CanTakeSamples, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == PermissionKeys.CanTakeSamples);
    }

    [Theory]
    [InlineData("kg", "g", 1500)]
    [InlineData("mg", "g", 1500)]
    [InlineData("ml", "L", 1500)]
    public void Preserves_the_chosen_unit_while_converting_stock(string configured, string entered, int normalized)
    {
        var result = SampleMeasurements.Normalize(new(1.5m, entered), configured);
        Assert.Equal(normalized, result.Value.Quantity);
        Assert.Equal($"1.5 {entered}", result.Value.AsTaken);
    }

    [Fact]
    public void Invalid_samples_do_not_become_stock_quantities()
    {
        Assert.True(SampleMeasurements.Normalize(new(0, "g"), "mg").IsFailure);
        Assert.True(SampleMeasurements.Normalize(new(10, "ml"), "mg").IsFailure);
        Assert.True(SampleMeasurements.Normalize(new(0.5m, "tubes"), "mg", "Tube").IsFailure);
        Assert.True(SampleMeasurements.Normalize(new(decimal.MaxValue, "kg"), "mg").IsFailure);
        Assert.True(SampleMeasurements.Normalize(new(1, "piece"), "piece").IsSuccess);
    }
}
