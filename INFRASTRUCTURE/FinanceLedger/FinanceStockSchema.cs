namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for batches, stock moves and production rates. Used by the AddFinanceStockValue migration: change a rule
/// with a new migration, never by editing this text after release.
/// </summary>
public static class FinanceStockSchema
{
    public const string Up = """
        -- 6 quarantine, 7 materials, 8 in progress, 9 finished.
        UPDATE "FinanceAccounts" SET "Stock" = "Role" WHERE "Role" IN (6, 7, 8, 9);

        CREATE FUNCTION finance_ledger_stock_fixed() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            RAISE EXCEPTION 'Stock records cannot change. Reverse the entry instead.' USING ERRCODE = 'FL001';
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_cost_method_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF EXISTS (SELECT 1 FROM "FinanceStockMoves" WHERE "CompanyId" = NEW."Id") THEN
                RAISE EXCEPTION 'The stock cost method cannot change once goods have moved.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_production_rate_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 AND NOT (NEW."IsSample" AND NEW."Status" = 1 AND EXISTS (SELECT 1 FROM "FinanceCompanies" WHERE "Id" = NEW."CompanyId" AND "Kind" = 0)) THEN
                    RAISE EXCEPTION 'A new production rate must wait for approval.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR (to_jsonb(NEW) - ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason']) THEN
                RAISE EXCEPTION 'A production rate cannot change. Reject it or enter a new one.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 1 AND (NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById") THEN
                RAISE EXCEPTION 'Another person must approve a production rate.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- Runs when the transaction commits, once the entry and all its moves are in.
        CREATE FUNCTION finance_ledger_stock_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE entry record; lot uuid;
        BEGIN
            IF TG_TABLE_NAME = 'FinanceEntries' THEN
                SELECT * INTO entry FROM "FinanceEntries" WHERE "Id" = (to_jsonb(NEW) ->> 'Id')::uuid;
            ELSE
                SELECT * INTO entry FROM "FinanceEntries" WHERE "Id" = (to_jsonb(NEW) ->> 'EntryId')::uuid;
                lot := (to_jsonb(NEW) ->> 'LotId')::uuid;
            END IF;
            -- A reset in this transaction may have removed it again.
            IF entry."Id" IS NULL THEN RETURN NULL; END IF;
            IF lot IS NOT NULL THEN
                IF entry."Status" <> 1 OR entry."CompanyId" <> (to_jsonb(NEW) ->> 'CompanyId')::uuid
                    OR EXISTS (SELECT 1 FROM "FinanceLots" item WHERE item."Id" IN (lot, (to_jsonb(NEW) ->> 'FromLotId')::uuid) AND item."CompanyId" <> entry."CompanyId") THEN
                    RAISE EXCEPTION 'Stock moves belong to a posted entry and to batches of the same company.' USING ERRCODE = 'FL001';
                END IF;
                IF EXISTS (
                    SELECT 1 FROM (SELECT sum(sum(move."Quantity")) OVER (PARTITION BY move."Place" ORDER BY made."Date") AS held FROM "FinanceStockMoves" move
                        JOIN "FinanceEntries" made ON made."Id" = move."EntryId" WHERE move."LotId" = lot AND move."Place" IN (6, 7, 9) GROUP BY move."Place", made."Date") history
                    WHERE held < 0) THEN
                    RAISE EXCEPTION 'More would leave a batch than it holds.' USING ERRCODE = 'FL001';
                END IF;
            END IF;
            IF EXISTS (SELECT 1 FROM "FinanceStockMoves" WHERE "EntryId" = entry."Id") AND EXISTS (
                SELECT 1 FROM (
                    SELECT "Place" AS place, "Value" AS amount FROM "FinanceStockMoves" WHERE "EntryId" = entry."Id" AND "Place" IN (6, 7, 8, 9)
                    UNION ALL SELECT account."Stock", line."Credit" - line."Debit" FROM "FinanceEntryLines" line JOIN "FinanceAccounts" account ON account."Id" = line."AccountId"
                        WHERE line."EntryId" = entry."Id" AND account."Stock" IS NOT NULL) both_sides
                GROUP BY place HAVING sum(amount) <> 0) THEN
                RAISE EXCEPTION 'The batches of an entry must add up to its stock lines.' USING ERRCODE = 'FL001';
            END IF;
            IF entry."ReversesEntryId" IS NOT NULL AND EXISTS (
                (SELECT "Order", "LotId", "Place", "Quantity", "Value", "ActualCost", "FromLotId", "FromQuantity" FROM "FinanceStockMoves" WHERE "EntryId" = entry."Id"
                 EXCEPT SELECT "Order", "LotId", "Place", -"Quantity", -"Value", -"ActualCost", "FromLotId", -"FromQuantity" FROM "FinanceStockMoves" WHERE "EntryId" = entry."ReversesEntryId")
                UNION ALL
                (SELECT "Order", "LotId", "Place", -"Quantity", -"Value", -"ActualCost", "FromLotId", -"FromQuantity" FROM "FinanceStockMoves" WHERE "EntryId" = entry."ReversesEntryId"
                 EXCEPT SELECT "Order", "LotId", "Place", "Quantity", "Value", "ActualCost", "FromLotId", "FromQuantity" FROM "FinanceStockMoves" WHERE "EntryId" = entry."Id")) THEN
                RAISE EXCEPTION 'A reversal gives every batch back exactly what the entry changed.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NULL;
        END;
        $ledger$;

        CREATE TRIGGER finance_lot_fixed BEFORE UPDATE ON "FinanceLots" FOR EACH ROW EXECUTE FUNCTION finance_ledger_stock_fixed();
        CREATE TRIGGER finance_lot_delete BEFORE DELETE ON "FinanceLots" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_lot_keep BEFORE TRUNCATE ON "FinanceLots" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_move_fixed BEFORE UPDATE ON "FinanceStockMoves" FOR EACH ROW EXECUTE FUNCTION finance_ledger_stock_fixed();
        CREATE TRIGGER finance_move_delete BEFORE DELETE ON "FinanceStockMoves" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_move_keep BEFORE TRUNCATE ON "FinanceStockMoves" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE CONSTRAINT TRIGGER finance_move_check AFTER INSERT ON "FinanceStockMoves" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_stock_check();
        CREATE CONSTRAINT TRIGGER finance_entry_stock_check AFTER UPDATE ON "FinanceEntries" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
            WHEN (NEW."Status" = 1 AND NEW."ReversesEntryId" IS NOT NULL) EXECUTE FUNCTION finance_ledger_stock_check();
        CREATE TRIGGER finance_production_rate_guard BEFORE INSERT OR UPDATE ON "FinanceProductionRates" FOR EACH ROW EXECUTE FUNCTION finance_ledger_production_rate_guard();
        CREATE TRIGGER finance_production_rate_delete BEFORE DELETE ON "FinanceProductionRates" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_production_rate_keep BEFORE TRUNCATE ON "FinanceProductionRates" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_company_cost_method_guard BEFORE UPDATE ON "FinanceCompanies" FOR EACH ROW
            WHEN (NEW."StockCostMethod" IS DISTINCT FROM OLD."StockCostMethod") EXECUTE FUNCTION finance_ledger_cost_method_guard();
        CREATE TRIGGER finance_event_stock_guard BEFORE UPDATE ON "FinanceEvents" FOR EACH ROW
            WHEN (NEW."Stock" IS DISTINCT FROM OLD."Stock") EXECUTE FUNCTION finance_ledger_event_party_guard();
        """;

    /// <summary>Run before the new tables and columns are dropped.</summary>
    public const string Down = """
        DROP TRIGGER finance_event_stock_guard ON "FinanceEvents";
        DROP TRIGGER finance_company_cost_method_guard ON "FinanceCompanies";
        DROP TRIGGER finance_entry_stock_check ON "FinanceEntries";
        DROP TRIGGER finance_move_check ON "FinanceStockMoves";
        DROP TRIGGER finance_move_fixed ON "FinanceStockMoves";
        DROP TRIGGER finance_lot_fixed ON "FinanceLots";
        DROP TRIGGER finance_production_rate_guard ON "FinanceProductionRates";
        DROP FUNCTION finance_ledger_stock_check();
        DROP FUNCTION finance_ledger_stock_fixed();
        DROP FUNCTION finance_ledger_cost_method_guard();
        DROP FUNCTION finance_ledger_production_rate_guard();
        """;
}
