namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// Database rules for payrolls and staff provisions. Used by the AddFinancePayroll migration: change a rule with a new
/// migration, never by editing this text after release.
/// </summary>
public static class FinancePayrollSchema
{
    public const string Up = """
        -- One function for both tables. Their first three states have the same numbers: 0 waits, 1 approved, 2 rejected.
        CREATE FUNCTION finance_ledger_payroll_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE decided text[] := ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason', 'EventId'];
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 OR NEW."EventId" IS NOT NULL THEN
                    RAISE EXCEPTION 'A new payroll or staff amount must wait for approval.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            IF (to_jsonb(NEW) - decided) IS DISTINCT FROM (to_jsonb(OLD) - decided) THEN
                RAISE EXCEPTION 'A payroll or staff amount cannot change. Reject it and bring in the right one.' USING ERRCODE = 'FL001';
            END IF;
            IF OLD."Status" = 0 AND NEW."Status" IN (1, 2) THEN
                IF NEW."Status" = 1 AND (NEW."DecidedById" IS NULL OR NEW."DecidedById" = NEW."CreatedById" OR NOT EXISTS (
                    SELECT 1 FROM "FinanceEvents" WHERE "Id" = NEW."EventId" AND "CompanyId" = NEW."CompanyId")) THEN
                    RAISE EXCEPTION 'Another person must approve it, and the approval must record its fact.' USING ERRCODE = 'FL001';
                END IF;
                IF NEW."Status" = 2 AND NEW."EventId" IS NOT NULL THEN
                    RAISE EXCEPTION 'A rejected payroll or staff amount has no fact.' USING ERRCODE = 'FL001';
                END IF;
                RETURN NEW;
            END IF;
            -- Reversed, which only a payroll can be, and only after its entry was.
            IF TG_TABLE_NAME = 'FinancePayrolls' AND OLD."Status" = 1 AND NEW."Status" = 3
                AND (to_jsonb(NEW) - 'Status') = (to_jsonb(OLD) - 'Status') AND EXISTS (
                    SELECT 1 FROM "FinanceEntries" entry JOIN "FinanceEntries" undo ON undo."ReversesEntryId" = entry."Id" AND undo."Status" = 1 WHERE entry."EventId" = NEW."EventId") THEN
                RETURN NEW;
            END IF;
            RAISE EXCEPTION 'This is already decided.' USING ERRCODE = 'FL001';
        END;
        $ledger$;

        CREATE FUNCTION finance_ledger_payroll_group_guard() RETURNS trigger LANGUAGE plpgsql AS $ledger$
        DECLARE decided text[] := ARRAY['Status', 'DecidedAt', 'DecidedById', 'DecisionReason'];
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."Status" <> 0 THEN RAISE EXCEPTION 'A change of the smallest group must wait for approval.' USING ERRCODE = 'FL001'; END IF;
                RETURN NEW;
            END IF;
            IF OLD."Status" <> 0 OR NEW."Status" NOT IN (1, 2) OR (to_jsonb(NEW) - decided) IS DISTINCT FROM (to_jsonb(OLD) - decided) THEN
                RAISE EXCEPTION 'A change of the smallest group stays as it was made and decided.' USING ERRCODE = 'FL001';
            END IF;
            IF NEW."DecidedById" IS NULL OR NEW."DecidedAt" IS NULL OR (NEW."Status" = 1 AND NEW."DecidedById" = NEW."CreatedById") THEN
                RAISE EXCEPTION 'Another person must approve a change of the smallest group.' USING ERRCODE = 'FL001';
            END IF;
            RETURN NEW;
        END;
        $ledger$;

        -- It protects people, so not even a reset of a practice company removes it.
        CREATE TRIGGER finance_payroll_group_guard BEFORE INSERT OR UPDATE ON "FinancePayrollGroupChanges" FOR EACH ROW EXECUTE FUNCTION finance_ledger_payroll_group_guard();
        CREATE TRIGGER finance_payroll_group_keep BEFORE DELETE OR TRUNCATE ON "FinancePayrollGroupChanges" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_payroll_guard BEFORE INSERT OR UPDATE ON "FinancePayrolls" FOR EACH ROW EXECUTE FUNCTION finance_ledger_payroll_guard();
        CREATE TRIGGER finance_payroll_delete BEFORE DELETE ON "FinancePayrolls" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_payroll_keep BEFORE TRUNCATE ON "FinancePayrolls" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        CREATE TRIGGER finance_staff_provision_guard BEFORE INSERT OR UPDATE ON "FinanceStaffProvisions" FOR EACH ROW EXECUTE FUNCTION finance_ledger_payroll_guard();
        CREATE TRIGGER finance_staff_provision_delete BEFORE DELETE ON "FinanceStaffProvisions" FOR EACH ROW EXECUTE FUNCTION finance_ledger_keep();
        CREATE TRIGGER finance_staff_provision_keep BEFORE TRUNCATE ON "FinanceStaffProvisions" FOR EACH STATEMENT EXECUTE FUNCTION finance_ledger_refuse();
        """;

    /// <summary>Run after the new tables are dropped, which takes their triggers along.</summary>
    public const string Down = "DROP FUNCTION finance_ledger_payroll_guard(); DROP FUNCTION finance_ledger_payroll_group_guard();";
}
