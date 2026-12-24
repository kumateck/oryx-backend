namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for facilities, loans, trade credit, guarantees and promises to banks. Used by the AddFinanceLoansAndTradeCredit
/// migration: change a rule with a new migration, never by editing this text after release.
/// </summary>
public static class FinanceFundingSchema
{
    public const string Up = """
        -- The names given with the trigger are the only columns that may change.
        CREATE FUNCTION finance_ledger_funding_fixed() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF (to_jsonb(NEW) - coalesce(TG_ARGV[0:], ARRAY[]::text[])) IS DISTINCT FROM (to_jsonb(OLD) - coalesce(TG_ARGV[0:], ARRAY[]::text[])) THEN
                RAISE EXCEPTION 'A record of a loan or credit cannot change. Add new terms or reverse the entry.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- Some records belong to a company through a facility, a loan or a promise.
        CREATE FUNCTION finance_ledger_funding_keep() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE company uuid; old_row jsonb := to_jsonb(OLD);
        BEGIN
            SELECT coalesce((SELECT "CompanyId" FROM "FinanceFacilities" WHERE TG_TABLE_NAME = 'FinanceFacilityLimits' AND "Id" = (old_row ->> 'FacilityId')::uuid),
                (SELECT "CompanyId" FROM "FinanceFundings" WHERE "Id" = (old_row ->> 'FundingId')::uuid),
                (SELECT "CompanyId" FROM "FinanceCovenants" WHERE "Id" = (old_row ->> 'CovenantId')::uuid)) INTO company;
            IF company IS NULL OR current_setting('oryx.finance_reset', true) IS DISTINCT FROM company::text
                OR NOT EXISTS (SELECT 1 FROM "FinanceCompanies" WHERE "Id" = company AND "Kind" = 0) THEN
                RAISE EXCEPTION 'Finance ledger records are never deleted.' USING ERRCODE = 'FL001';
            END IF;
            RETURN OLD;
        END;
        $ledger$;

        -- Limits, terms, bank payments and settings: decided once. With the word "another" the same person can never approve.
        CREATE FUNCTION finance_ledger_funding_decision() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 THEN
                    RAISE EXCEPTION 'This must wait for approval first.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF NEW."Status" = OLD."Status" THEN
                IF (NEW."DecidedAt", NEW."DecidedById", NEW."DecisionReason") IS DISTINCT FROM (OLD."DecidedAt", OLD."DecidedById", OLD."DecisionReason") THEN
                    RAISE EXCEPTION 'A decision cannot change.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR NEW."DecidedAt" IS NULL OR NEW."DecidedById" IS NULL THEN
                RAISE EXCEPTION 'This can only be approved or rejected, once.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 2 AND coalesce(btrim(NEW."DecisionReason"), '') = '' THEN
                RAISE EXCEPTION 'Rejecting needs a reason.' USING ERRCODE = 'FL001';
            END IF;
            IF TG_ARGV[0] = 'another' AND NEW."Status" = 1 AND NEW."DecidedById" = NEW."CreatedById" THEN
                RAISE EXCEPTION 'Another person must approve this.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- 0 waiting, 1 approved, 2 applied, 3 issued, 4 closed, 5 rejected, 6 cancelled.
        CREATE FUNCTION finance_ledger_funding_status() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 THEN
                    RAISE EXCEPTION 'A loan or credit starts waiting for approval.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" IN (5, 6) OR NEW."Status" = 0 OR OLD."Status" = 0 AND NEW."Status" NOT IN (1, 5) OR NEW."Status" = 5 AND OLD."Status" <> 0
                OR NEW."Status" = 1 AND OLD."Status" NOT IN (0, 4) OR NEW."Status" = 2 AND OLD."Status" <> 1 OR NEW."Status" = 3 AND OLD."Status" NOT IN (2, 4) THEN
                RAISE EXCEPTION 'A loan or credit cannot go to that status from here.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" IN (4, 6) AND EXISTS (SELECT 1 FROM "FinanceFundingMoves" WHERE "FundingId" = NEW."Id" GROUP BY "Role" HAVING sum("Amount") <> 0 OR sum("Ledger") <> 0) THEN
                RAISE EXCEPTION 'Something is still owed or held. Settle it first.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- Runs when the transaction commits, once the entry, its steps and its moves are in.
        CREATE FUNCTION finance_ledger_funding_check() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE entry record; new_row jsonb := to_jsonb(NEW); kind integer; undone record;
        BEGIN
            SELECT * INTO entry FROM "FinanceEntries" WHERE "Id" = (CASE WHEN TG_TABLE_NAME = 'FinanceEntries' THEN new_row ->> 'Id' ELSE new_row ->> 'EntryId' END)::uuid;
            -- A reset in this transaction may have removed it again.
            IF entry."Id" IS NULL THEN RETURN NULL; END IF;
            IF TG_TABLE_NAME <> 'FinanceEntries' AND (entry."Status" <> 1 OR entry."CompanyId" <> (new_row ->> 'CompanyId')::uuid
                OR EXISTS (SELECT 1 FROM "FinanceFundings" WHERE "Id" = (new_row ->> 'FundingId')::uuid AND "CompanyId" <> entry."CompanyId")
                OR EXISTS (SELECT 1 FROM "FinanceFacilities" WHERE "Id" = (new_row ->> 'FacilityId')::uuid AND "CompanyId" <> entry."CompanyId")) THEN
                RAISE EXCEPTION 'What happens to a loan or credit belongs to a posted entry of the same company.' USING ERRCODE = 'FL001';
            END IF;
            IF TG_TABLE_NAME = 'FinanceFundingSteps' THEN
                IF NEW."UndoesStepId" IS NOT NULL THEN
                    SELECT * INTO undone FROM "FinanceFundingSteps" WHERE "Id" = NEW."UndoesStepId";
                    IF undone."EntryId" IS DISTINCT FROM entry."ReversesEntryId" OR undone."FundingId" IS DISTINCT FROM NEW."FundingId" OR undone."Kind" <> NEW."Kind"
                        OR undone."Amount" <> -NEW."Amount" OR undone."Principal" <> -NEW."Principal" THEN
                        RAISE EXCEPTION 'A reversal undoes a step exactly.' USING ERRCODE = 'FL001';
                    END IF;
                ELSIF entry."ReversesEntryId" IS NOT NULL THEN
                    RAISE EXCEPTION 'A reversal only undoes steps.' USING ERRCODE = 'FL001';
                ELSIF NEW."InterestTo" IS NOT NULL AND EXISTS (SELECT 1 FROM "FinanceFundingSteps" other WHERE other."FundingId" = NEW."FundingId" AND other."Id" <> NEW."Id"
                        AND other."InterestFrom" <= NEW."InterestTo" AND other."InterestTo" >= NEW."InterestFrom"
                        AND NOT EXISTS (SELECT 1 FROM "FinanceFundingSteps" undo WHERE undo."UndoesStepId" = other."Id")) THEN
                    RAISE EXCEPTION 'Interest of these days is already in the books.' USING ERRCODE = 'FL001';
                END IF;
            END IF;
            SELECT "Type" INTO kind FROM "FinanceEvents" WHERE "Id" = entry."EventId";
            IF kind BETWEEN 90 AND 99 AND NOT EXISTS (SELECT 1 FROM "FinanceFundingSteps" WHERE "EntryId" = entry."Id") THEN
                RAISE EXCEPTION 'An entry of a loan or credit needs its step.' USING ERRCODE = 'FL001';
            END IF;
            IF (kind BETWEEN 90 AND 99 OR EXISTS (SELECT 1 FROM "FinanceFundingMoves" WHERE "EntryId" = entry."Id")) AND EXISTS (
                SELECT 1 FROM (
                    SELECT "Role" AS used, "Ledger" AS amount FROM "FinanceFundingMoves" WHERE "EntryId" = entry."Id"
                    UNION ALL SELECT account."Funding", line."Credit" - line."Debit" FROM "FinanceEntryLines" line JOIN "FinanceAccounts" account ON account."Id" = line."AccountId"
                        WHERE line."EntryId" = entry."Id" AND account."Funding" IS NOT NULL) both_sides
                GROUP BY used HAVING sum(amount) <> 0) THEN
                RAISE EXCEPTION 'The loans and credits of an entry must add up to its lines.' USING ERRCODE = 'FL001';
            END IF;
            IF entry."ReversesEntryId" IS NOT NULL AND (EXISTS (
                (SELECT "FundingId", "Role", "Amount", "Ledger" FROM "FinanceFundingMoves" WHERE "EntryId" = entry."Id"
                 EXCEPT SELECT "FundingId", "Role", -"Amount", -"Ledger" FROM "FinanceFundingMoves" WHERE "EntryId" = entry."ReversesEntryId")
                UNION ALL
                (SELECT "FundingId", "Role", -"Amount", -"Ledger" FROM "FinanceFundingMoves" WHERE "EntryId" = entry."ReversesEntryId"
                 EXCEPT SELECT "FundingId", "Role", "Amount", "Ledger" FROM "FinanceFundingMoves" WHERE "EntryId" = entry."Id"))
                OR EXISTS (SELECT 1 FROM "FinanceFundingSteps" step WHERE step."EntryId" = entry."ReversesEntryId"
                    AND NOT EXISTS (SELECT 1 FROM "FinanceFundingSteps" undo WHERE undo."UndoesStepId" = step."Id" AND undo."EntryId" = entry."Id"))) THEN
                RAISE EXCEPTION 'A reversal gives every loan and credit back exactly what the entry changed.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NULL;
        END;
        $ledger$;

        CREATE TRIGGER finance_facility_fixed BEFORE UPDATE ON "FinanceFacilities" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_fixed('ClosedOn', 'ClosedById');
        CREATE TRIGGER finance_facility_limit_fixed BEFORE UPDATE ON "FinanceFacilityLimits" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_fixed('Status', 'DecidedAt', 'DecidedById', 'DecisionReason');
        CREATE TRIGGER finance_facility_limit_decision BEFORE INSERT OR UPDATE ON "FinanceFacilityLimits" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_decision();
        CREATE TRIGGER finance_funding_fixed BEFORE UPDATE ON "FinanceFundings" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_fixed('BankReference', 'Status', 'AppliedOn', 'IssuedOn', 'ClosedOn', 'ClosingEvidence', 'DecidedAt', 'DecidedById', 'DecisionReason');
        CREATE TRIGGER finance_funding_new BEFORE INSERT ON "FinanceFundings" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_status();
        CREATE TRIGGER finance_funding_status BEFORE UPDATE ON "FinanceFundings" FOR EACH ROW WHEN (NEW."Status" IS DISTINCT FROM OLD."Status") EXECUTE FUNCTION finance_ledger_funding_status();
        CREATE TRIGGER finance_funding_terms_fixed BEFORE UPDATE ON "FinanceFundingTerms" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_fixed('Status', 'DecidedAt', 'DecidedById', 'DecisionReason', 'ConfirmedOn', 'ConfirmationReference');
        CREATE TRIGGER finance_funding_terms_decision BEFORE INSERT OR UPDATE ON "FinanceFundingTerms" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_decision();
        CREATE TRIGGER finance_funding_step_fixed BEFORE UPDATE ON "FinanceFundingSteps" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_fixed();
        CREATE TRIGGER finance_funding_move_fixed BEFORE UPDATE ON "FinanceFundingMoves" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_fixed();
        CREATE CONSTRAINT TRIGGER finance_funding_step_check AFTER INSERT ON "FinanceFundingSteps" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_check();
        CREATE CONSTRAINT TRIGGER finance_funding_move_check AFTER INSERT ON "FinanceFundingMoves" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_check();
        CREATE CONSTRAINT TRIGGER finance_entry_funding_check AFTER UPDATE ON "FinanceEntries" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
            WHEN (NEW."Status" = 1 AND (NEW."ReversesEntryId" IS NOT NULL OR NEW."EventId" IS NOT NULL)) EXECUTE FUNCTION finance_ledger_funding_check();
        CREATE TRIGGER finance_funding_documents_fixed BEFORE UPDATE ON "FinanceFundingDocuments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_fixed('Status', 'AnsweredOn', 'AnsweredAt', 'AnsweredById', 'AnswerReason', 'DueOn');
        CREATE TRIGGER finance_funding_order_fixed BEFORE UPDATE ON "FinanceFundingOrders" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_fixed('Code', 'Total', 'CurrencyId', 'Quantity', 'DeliverBy', 'TakenAt');
        CREATE TRIGGER finance_funding_payment_fixed BEFORE UPDATE ON "FinanceFundingPayments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_fixed('Status', 'DecidedAt', 'DecidedById', 'DecisionReason');
        CREATE TRIGGER finance_funding_payment_decision BEFORE INSERT OR UPDATE ON "FinanceFundingPayments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_decision('another');
        CREATE TRIGGER finance_funding_setting_fixed BEFORE UPDATE ON "FinanceFundingSettings" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_fixed('Status', 'DecidedAt', 'DecidedById', 'DecisionReason');
        CREATE TRIGGER finance_funding_setting_decision BEFORE INSERT OR UPDATE ON "FinanceFundingSettings" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_decision('another');
        CREATE TRIGGER finance_covenant_fixed BEFORE UPDATE ON "FinanceCovenants" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_fixed('EndedOn', 'EndedById');
        CREATE TRIGGER finance_covenant_test_fixed BEFORE UPDATE ON "FinanceCovenantTests" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_fixed();

        CREATE TRIGGER finance_facility_delete BEFORE DELETE ON "FinanceFacilities" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_funding_delete BEFORE DELETE ON "FinanceFundings" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_funding_step_delete BEFORE DELETE ON "FinanceFundingSteps" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_funding_move_delete BEFORE DELETE ON "FinanceFundingMoves" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_funding_payment_delete BEFORE DELETE ON "FinanceFundingPayments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_funding_setting_delete BEFORE DELETE ON "FinanceFundingSettings" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_covenant_delete BEFORE DELETE ON "FinanceCovenants" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_facility_limit_delete BEFORE DELETE ON "FinanceFacilityLimits" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_keep();
        CREATE TRIGGER finance_funding_terms_delete BEFORE DELETE ON "FinanceFundingTerms" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_keep();
        CREATE TRIGGER finance_funding_documents_delete BEFORE DELETE ON "FinanceFundingDocuments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_keep();
        CREATE TRIGGER finance_funding_order_delete BEFORE DELETE ON "FinanceFundingOrders" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_keep();
        CREATE TRIGGER finance_covenant_test_delete BEFORE DELETE ON "FinanceCovenantTests" FOR EACH ROW EXECUTE FUNCTION finance_ledger_funding_keep();

        CREATE TRIGGER finance_facility_keep BEFORE TRUNCATE ON "FinanceFacilities" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_facility_limit_keep BEFORE TRUNCATE ON "FinanceFacilityLimits" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_funding_keep BEFORE TRUNCATE ON "FinanceFundings" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_funding_terms_keep BEFORE TRUNCATE ON "FinanceFundingTerms" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_funding_step_keep BEFORE TRUNCATE ON "FinanceFundingSteps" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_funding_move_keep BEFORE TRUNCATE ON "FinanceFundingMoves" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_funding_documents_keep BEFORE TRUNCATE ON "FinanceFundingDocuments" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_funding_order_keep BEFORE TRUNCATE ON "FinanceFundingOrders" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_funding_payment_keep BEFORE TRUNCATE ON "FinanceFundingPayments" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_funding_setting_keep BEFORE TRUNCATE ON "FinanceFundingSettings" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_covenant_keep BEFORE TRUNCATE ON "FinanceCovenants" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_covenant_test_keep BEFORE TRUNCATE ON "FinanceCovenantTests" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        """;

    /// <summary>Run before the new tables and columns are dropped. The triggers of a table go with the table.</summary>
    public const string Down = """
        DROP TRIGGER finance_entry_funding_check ON "FinanceEntries";
        DROP FUNCTION finance_ledger_funding_check() CASCADE;
        DROP FUNCTION finance_ledger_funding_status() CASCADE;
        DROP FUNCTION finance_ledger_funding_decision() CASCADE;
        DROP FUNCTION finance_ledger_funding_keep() CASCADE;
        DROP FUNCTION finance_ledger_funding_fixed() CASCADE;
        """;
}
