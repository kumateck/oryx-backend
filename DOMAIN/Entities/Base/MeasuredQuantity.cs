namespace DOMAIN.Entities.Base;

/// <summary>The amount and unit chosen together by the person taking the measurement.</summary>
public sealed record MeasuredQuantity(decimal Value, string Unit);
