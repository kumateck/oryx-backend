namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>Database rules for budgets and held money. Change a rule with a new migration, never by editing this text after release.</summary>
public static class FinanceBudgetSchema
{
    public const string Up = """
        CREATE FUNCTION finance_ledger_budget_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE fixed text[] := ARRAY['Status', 'Version', 'UpdatedAt', 'UpdatedById', 'SubmittedAt', 'SubmittedById', 'DecidedAt', 'DecidedById', 'DecisionReason', 'BasedOnId'];
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."DecidedById" IS NOT NULL OR NOT (NEW."Status" = 0 OR (NEW."Status" = 1 AND NEW."Kind" = 2)) THEN
                    RAISE EXCEPTION 'A new budget starts as a draft.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" > 1 THEN RAISE EXCEPTION 'A decided budget never changes. Start a new version.' USING ERRCODE = 'FL001'; END IF;
            IF (to_jsonb(NEW) - fixed) IS DISTINCT FROM (to_jsonb(OLD) - fixed) OR (NEW."BasedOnId" IS DISTINCT FROM OLD."BasedOnId" AND NOT (NEW."Kind" = 2 AND NEW."Status" = 2)) OR NEW."Status" < OLD."Status" THEN
                RAISE EXCEPTION 'What a budget is for is fixed when it is started.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" > 1 AND (NEW."DecidedById" IS NULL OR NEW."DecidedAt" IS NULL) THEN
                RAISE EXCEPTION 'A decision needs the person and the time.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 3 AND coalesce(btrim(NEW."DecisionReason"), '') = '' THEN
                RAISE EXCEPTION 'A rejected budget needs a reason.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 2 THEN
                IF OLD."Status" <> 1 THEN RAISE EXCEPTION 'A budget is submitted before it is approved.' USING ERRCODE = 'FL001'; END IF;
                IF (NEW."DecidedById" IN (NEW."CreatedById", NEW."SubmittedById", NEW."UpdatedById") OR EXISTS (SELECT 1 FROM "FinanceBudgetLines" WHERE "BudgetId" = NEW."Id" AND "ChangedById" = NEW."DecidedById"))
                    AND finance_ledger_second_person(NEW."CompanyId", CASE NEW."Kind" WHEN 2 THEN 'approval.budget-transfer' WHEN 3 THEN 'approval.forecast' ELSE 'approval.budget' END, NEW."CreatedAt") THEN
                    RAISE EXCEPTION 'Another person must approve a budget.' USING ERRCODE = 'FL001';
                END IF;
                IF NOT EXISTS (SELECT 1 FROM "FinanceBudgetLines" WHERE "BudgetId" = NEW."Id") THEN
                    RAISE EXCEPTION 'A budget needs lines before it is approved.' USING ERRCODE = 'FL001';
                END IF;
                IF NEW."Kind" IN (1, 2) AND NOT EXISTS (SELECT 1 FROM "FinanceBudgets" WHERE "Id" = NEW."BasedOnId" AND "CompanyId" = NEW."CompanyId" AND "Year" = NEW."Year" AND "Status" = 2 AND "Kind" <> 3) THEN
                    RAISE EXCEPTION 'A change follows an approved budget of the same year.' USING ERRCODE = 'FL001';
                END IF;
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_budget_line_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE budget record; line record;
        BEGIN
            line := CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
            -- Waits for a decision in progress, then sees its result.
            SELECT * INTO budget FROM "FinanceBudgets" WHERE "Id" = line."BudgetId" FOR SHARE;
            IF TG_OP = 'UPDATE' AND (NEW."Id", NEW."BudgetId", NEW."AccountId") IS DISTINCT FROM (OLD."Id", OLD."BudgetId", OLD."AccountId") OR TG_OP = 'UPDATE' AND NEW."CostCentreId" IS DISTINCT FROM OLD."CostCentreId" THEN
                RAISE EXCEPTION 'Only the amounts of a budget line can change.' USING ERRCODE = 'FL001';
            END IF;
            -- The lines of a transfer are written once, while it is approved.
            IF budget."Status" <> 0 AND NOT (TG_OP = 'INSERT' AND budget."Status" = 1 AND budget."Kind" = 2)
                AND NOT (TG_OP = 'DELETE' AND coalesce(current_setting('oryx.finance_reset', true), '') = budget."CompanyId"::text AND EXISTS (SELECT 1 FROM "FinanceCompanies" WHERE "Id" = budget."CompanyId" AND "Kind" = 0)) THEN
                RAISE EXCEPTION 'The lines of a submitted or decided budget cannot change.' USING ERRCODE = 'FL001';
            END IF;
            IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
            IF NOT EXISTS (SELECT 1 FROM "FinanceAccounts" WHERE "Id" = NEW."AccountId" AND "CompanyId" = budget."CompanyId" AND "Type" IN (3, 4))
                OR (NEW."CostCentreId" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceCostCentres" WHERE "Id" = NEW."CostCentreId" AND "CompanyId" = budget."CompanyId")) THEN
                RAISE EXCEPTION 'A budget line uses income or cost accounts and cost centres of its own company.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_budget_fixed() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            RAISE EXCEPTION 'Held money is only added, never changed.' USING ERRCODE = 'FL001';
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_budget_rule_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE decision text[] := ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason'];
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 OR btrim(NEW."Reason") = '' THEN RAISE EXCEPTION 'A budget rule has a reason and waits for a decision.' USING ERRCODE = 'FL001'; END IF;
                IF NEW."AccountId" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceAccounts" WHERE "Id" = NEW."AccountId" AND "CompanyId" = NEW."CompanyId" AND "Type" = 4) THEN
                    RAISE EXCEPTION 'A budget rule is for a cost account of its own company.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR NEW."Status" NOT IN (1, 2) OR NEW."DecidedAt" IS NULL OR NEW."DecidedById" IS NULL OR (to_jsonb(NEW) - decision) IS DISTINCT FROM (to_jsonb(OLD) - decision) THEN
                RAISE EXCEPTION 'A budget rule can only be approved or rejected, once.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."Status" = 1 AND NEW."DecidedById" = NEW."CreatedById" AND finance_ledger_second_person(NEW."CompanyId", 'approval.budget-rule', NEW."CreatedAt") THEN
                RAISE EXCEPTION 'Another person must approve a budget rule.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_commitment_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        BEGIN
            IF (NEW."AccountId" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceAccounts" WHERE "Id" = NEW."AccountId" AND "CompanyId" = NEW."CompanyId"))
                OR (NEW."CostCentreId" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM "FinanceCostCentres" WHERE "Id" = NEW."CostCentreId" AND "CompanyId" = NEW."CompanyId")) THEN
                RAISE EXCEPTION 'Held money uses accounts and cost centres of its own company.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."ApprovedOverById" = NEW."CreatedById" OR (NEW."Outcome" = 4 AND NEW."ApprovedOverById" IS NULL) OR (NEW."Outcome" > 2 AND coalesce(btrim(NEW."Reason"), '') = '') THEN
                RAISE EXCEPTION 'Going over a budget needs a reason, and over a stop another person.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        CREATE TRIGGER finance_budget_guard BEFORE INSERT OR UPDATE ON "FinanceBudgets" FOR EACH ROW EXECUTE FUNCTION finance_ledger_budget_guard();
        CREATE TRIGGER finance_budget_delete BEFORE DELETE ON "FinanceBudgets" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_budget_keep BEFORE TRUNCATE ON "FinanceBudgets" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_budget_line_guard BEFORE INSERT OR UPDATE OR DELETE ON "FinanceBudgetLines" FOR EACH ROW EXECUTE FUNCTION finance_ledger_budget_line_guard();
        CREATE TRIGGER finance_budget_line_keep BEFORE TRUNCATE ON "FinanceBudgetLines" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_budget_rule_guard BEFORE INSERT OR UPDATE ON "FinanceBudgetRules" FOR EACH ROW EXECUTE FUNCTION finance_ledger_budget_rule_guard();
        CREATE TRIGGER finance_budget_rule_keep BEFORE DELETE OR TRUNCATE ON "FinanceBudgetRules" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_commitment_guard BEFORE INSERT ON "FinanceCommitments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_commitment_guard();
        CREATE TRIGGER finance_commitment_fixed BEFORE UPDATE ON "FinanceCommitments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_budget_fixed();
        CREATE TRIGGER finance_commitment_delete BEFORE DELETE ON "FinanceCommitments" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_commitment_keep BEFORE TRUNCATE ON "FinanceCommitments" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        """;

    /// <summary>Run after the tables are dropped, which drops their triggers.</summary>
    public const string Down = """
        DROP FUNCTION finance_ledger_budget_guard();
        DROP FUNCTION finance_ledger_budget_line_guard();
        DROP FUNCTION finance_ledger_budget_rule_guard();
        DROP FUNCTION finance_ledger_budget_fixed();
        DROP FUNCTION finance_ledger_commitment_guard();
        """;
}
