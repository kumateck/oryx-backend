using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Requisitions;
using SHARED;

namespace APP.Repository;

internal static class StockIssueQuantityValidator
{
    public static Result Validate(
        Requisition requisition,
        IReadOnlyCollection<MaterialBatchReservedQuantity> reservations
    )
    {
        if (requisition.Items.GroupBy(item => item.MaterialId).Any(group => group.Count() > 1))
            return Error.Validation(
                "Stock.DuplicateMaterial",
                "A stock requisition cannot issue the same material more than once."
            );

        var convertedMaterials = new HashSet<Guid>();
        var quantitiesByMaterial = new Dictionary<Guid, decimal>();
        foreach (var group in reservations.GroupBy(reservation => reservation.MaterialBatch.MaterialId))
        {
            var line = requisition.Items.FirstOrDefault(item => item.MaterialId == group.Key);
            if (group.Any(reservation => reservation.UoMId != line?.UoMId)) convertedMaterials.Add(group.Key);
            var values = group.Select(reservation => reservation.UoMId == line?.UoMId ? reservation.Quantity
                : MaterialDensity.Convert(reservation.Quantity, reservation.UoM?.Symbol, line?.UoM?.Symbol, reservation.DensityGramsPerMilliliter)).ToList();
            if (values.Any(value => !value.HasValue))
                return Error.Validation("Stock.Units", "Reservation and requisition units cannot be reconciled.");
            quantitiesByMaterial[group.Key] = values.Sum(value => value.GetValueOrDefault());
        }

        foreach (var item in requisition.Items)
        {
            if (!quantitiesByMaterial.TryGetValue(item.MaterialId, out var reservedQuantity))
                return Error.Validation(
                    "Stock.Requisition",
                    $"No reserved quantities to issue for {item.Material?.Name ?? "item"}"
                );

            var matches = convertedMaterials.Contains(item.MaterialId)
                ? MaterialDensity.ConvertedQuantitiesMatch(item.Quantity, reservedQuantity)
                : reservedQuantity == item.Quantity;
            if (item.Quantity <= 0 || !matches)
                return Error.Validation(
                    "Stock.ReservationMismatch",
                    $"Reserved quantity does not match the approved requisition quantity for {item.Material?.Name ?? "item"}."
                );
        }

        if (quantitiesByMaterial.Keys.Except(requisition.Items.Select(item => item.MaterialId)).Any())
            return Error.Validation(
                "Stock.UnrequestedReservation",
                "The production reservation contains a material not requested by this requisition."
            );

        return Result.Success();
    }
}
