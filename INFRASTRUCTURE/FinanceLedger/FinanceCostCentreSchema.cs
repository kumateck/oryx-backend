namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>Database rules for cost centres. Change a rule with a new migration, never by editing this text after release.</summary>
public static class FinanceCostCentreSchema
{
    public const string Up = """
        CREATE FUNCTION finance_ledger_cost_centre_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF (NEW."Id", NEW."CompanyId", NEW."Code") IS DISTINCT FROM (OLD."Id", OLD."CompanyId", OLD."Code") THEN
                RAISE EXCEPTION 'The code of a cost centre is fixed when it is created.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_line_cost_centre_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM "FinanceCostCentres" centre JOIN "FinanceEntries" entry ON entry."CompanyId" = centre."CompanyId"
                           WHERE centre."Id" = NEW."CostCentreId" AND entry."Id" = NEW."EntryId") THEN
                RAISE EXCEPTION 'An entry names cost centres of its own company only.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_reversal_cost_centre_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF EXISTS (SELECT 1 FROM "FinanceEntryLines" made JOIN "FinanceEntryLines" original ON original."EntryId" = NEW."ReversesEntryId" AND original."Order" = made."Order"
                       WHERE made."EntryId" = NEW."Id" AND made."CostCentreId" IS DISTINCT FROM original."CostCentreId") THEN
                RAISE EXCEPTION 'A reversal keeps the cost centres of the entry it reverses.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE TRIGGER finance_cost_centre_guard BEFORE UPDATE ON "FinanceCostCentres" FOR EACH ROW EXECUTE FUNCTION finance_ledger_cost_centre_guard();
        CREATE TRIGGER finance_cost_centre_keep BEFORE DELETE OR TRUNCATE ON "FinanceCostCentres" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_line_cost_centre_guard BEFORE INSERT ON "FinanceEntryLines" FOR EACH ROW WHEN (NEW."CostCentreId" IS NOT NULL) EXECUTE FUNCTION finance_ledger_line_cost_centre_guard();
        CREATE TRIGGER finance_reversal_cost_centre_guard BEFORE UPDATE ON "FinanceEntries" FOR EACH ROW
            WHEN (NEW."Status" = 1 AND NEW."ReversesEntryId" IS NOT NULL) EXECUTE FUNCTION finance_ledger_reversal_cost_centre_guard();
        """;

    /// <summary>Run before the new table and columns are dropped.</summary>
    public const string Down = """
        DROP TRIGGER finance_reversal_cost_centre_guard ON "FinanceEntries";
        DROP TRIGGER finance_line_cost_centre_guard ON "FinanceEntryLines";
        DROP TRIGGER finance_cost_centre_keep ON "FinanceCostCentres";
        DROP TRIGGER finance_cost_centre_guard ON "FinanceCostCentres";
        DROP FUNCTION finance_ledger_reversal_cost_centre_guard();
        DROP FUNCTION finance_ledger_line_cost_centre_guard();
        DROP FUNCTION finance_ledger_cost_centre_guard();
        """;
}
