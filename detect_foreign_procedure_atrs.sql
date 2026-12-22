-- Procedures and running batches whose ATR points to another product, or to nothing usable
-- Database: PostgreSQL. READ ONLY: this script changes nothing. See docs/product-procedure-copy.md for the correction.
--
-- An ATR instruction ("Action" = 7) must use its own product's analytical raw data (ARD).
-- Stage: 0 = Intermediate, 1 = Bulk, 2 = Finished. AnalysisType: 0 = Chemical, 1 = Microbial.
-- own_matches: 1 = one own document fits, so the link can be corrected; 0 = QC must create it; more = QC must choose.

-- === 1. Saved procedures ===
WITH parties AS (
    SELECT "RouteId", 'user' AS party, "ProductAnalyticalRawDataId" AS ard_id FROM "RouteResponsibleUsers" WHERE "Action" = 7 AND "DeletedAt" IS NULL
    UNION ALL
    SELECT "RouteId", 'role', "ProductAnalyticalRawDataId" FROM "RouteResponsibleRoles" WHERE "Action" = 7 AND "DeletedAt" IS NULL
)
SELECT p."Code" AS product_code, p."Name" AS product, r."Order" AS step, o."Name" AS operation, parties.party,
    CASE WHEN ard."Id" IS NULL THEN 'no ATR selected'
         WHEN stp."ProductId" <> r."ProductId" THEN 'another product''s ATR'
         ELSE 'ATR removed' END AS problem,
    owner."Code" AS linked_product_code, owner."Name" AS linked_product, ard."Stage" AS stage, ard."AnalysisType" AS analysis_type,
    (SELECT count(*) FROM "ProductAnalyticalRawData" own JOIN "ProductStandardTestProcedures" own_stp ON own_stp."Id" = own."StpId"
      WHERE own_stp."ProductId" = r."ProductId" AND own."Stage" = ard."Stage" AND own."AnalysisType" = ard."AnalysisType"
        AND own."DeletedAt" IS NULL AND own_stp."DeletedAt" IS NULL) AS own_matches,
    r."CreatedAt" AS procedure_saved_at
FROM parties
JOIN "Routes" r ON r."Id" = parties."RouteId" AND r."DeletedAt" IS NULL
JOIN "Products" p ON p."Id" = r."ProductId" AND p."DeletedAt" IS NULL
LEFT JOIN "Operations" o ON o."Id" = r."OperationId"
LEFT JOIN "ProductAnalyticalRawData" ard ON ard."Id" = parties.ard_id
LEFT JOIN "ProductStandardTestProcedures" stp ON stp."Id" = ard."StpId"
LEFT JOIN "Products" owner ON owner."Id" = stp."ProductId"
WHERE ard."Id" IS NULL OR stp."ProductId" <> r."ProductId" OR ard."DeletedAt" IS NOT NULL OR stp."DeletedAt" IS NOT NULL
ORDER BY p."Name", r."Order", parties.party;

-- === 2. Batches already started from such a procedure ===
-- A batch keeps the links its procedure had when production started. ActivityStatus and step status are the backend's numbers.
SELECT p."Code" AS product_code, p."Name" AS product, psp."BatchNumber" AS batch, a."Status" AS activity_status,
    s."Order" AS step, s."Status" AS step_status, owner."Code" AS linked_product_code, owner."Name" AS linked_product,
    ard."Stage" AS stage, ard."AnalysisType" AS analysis_type, count(*) AS people
FROM "ProductionActivityStepUsers" su
JOIN "ProductionActivitySteps" s ON s."Id" = su."ProductionActivityStepId" AND s."DeletedAt" IS NULL
JOIN "ProductionActivities" a ON a."Id" = s."ProductionActivityId" AND a."DeletedAt" IS NULL
JOIN "ProductionScheduleProducts" psp ON psp."Id" = a."ProductionScheduleProductId"
JOIN "Products" p ON p."Id" = psp."ProductId"
JOIN "ProductAnalyticalRawData" ard ON ard."Id" = su."ProductAnalyticalRawDataId"
JOIN "ProductStandardTestProcedures" stp ON stp."Id" = ard."StpId"
JOIN "Products" owner ON owner."Id" = stp."ProductId"
WHERE su."Action" = 7 AND su."DeletedAt" IS NULL AND stp."ProductId" <> psp."ProductId"
GROUP BY p."Code", p."Name", psp."BatchNumber", a."Status", s."Order", s."Status", owner."Code", owner."Name", ard."Stage", ard."AnalysisType"
ORDER BY p."Name", psp."BatchNumber", s."Order";
